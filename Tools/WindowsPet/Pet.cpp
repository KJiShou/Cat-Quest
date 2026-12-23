#define PET_IMPLEMENTATION
#include "Pet.h"
#include "Painter.h"
#include "Placement.h"
#include "Menu.h"
#include <shellscalingapi.h>
#include <windowsx.h>
#include <chrono>
#include <condition_variable>
#include <mutex>
#include <thread>

namespace pet {
HINSTANCE module;
using Clock = std::chrono::steady_clock;
static double now() { return std::chrono::duration<double>(Clock::now().time_since_epoch()).count(); }

struct Snapshot {
    Action action = Busy;
    int revision = -1, rank = 0;
    bool reduced = false, completed = false, greet = false;
    double remaining = INFINITY;
    wchar_t time[40]{}, label[40]{};
};

// The Unity thread owns the bridge lifetime. Native callbacks only exchange
// copies and never call the managed runtime or hold this lock while drawing.
struct Bridge {
    std::mutex gate;
    std::condition_variable ready;
    bool opened = false, failed = false, stop = false, touched = false;
    Action pending = Busy;
    int pendingRevision = -1;
    Placement position{};
    Snapshot input;
    std::thread worker;
};
static Bridge *active = nullptr;
constexpr wchar_t PetClass[] = L"CatQuest.FloatingPet";
constexpr wchar_t PopupClass[] = L"CatQuest.PetControls";

static MONITORINFOEXW info(HMONITOR monitor) {
    MONITORINFOEXW m{};
    m.cbSize = sizeof m;
    check(GetMonitorInfoW(monitor, &m) != 0);
    return m;
}
static uint32_t screenId(const MONITORINFOEXW &m) {
    uint32_t h = 2166136261u;
    for (auto ch : m.szDevice) {
        if (!ch)
            break;
        h = (h ^ ch) * 16777619u;
    }
    return h;
}
static bool covered(HMONITOR display) {
    HWND w = GetForegroundWindow();
    if (!w || IsIconic(w) || w == GetShellWindow() || w == GetDesktopWindow())
        return false;
    wchar_t name[64]{};
    GetClassNameW(w, name, 64);
    if (!wcscmp(name, L"Progman") || !wcscmp(name, L"WorkerW") || !wcscmp(name, L"Shell_TrayWnd"))
        return false;
    RECT r{}, m = info(display).rcMonitor;
    if (!GetClientRect(w, &r))
        return false;
    MapWindowPoints(w, nullptr, (POINT *)&r, 2);
    return coversDisplay(r, m);
}

struct Window {
    Bridge &bridge;
    Placement pref;
    HWND pet = nullptr, popup = nullptr;
    Art art;
    Rig rig{};
    Menu menu;
    PetSurface scene;
    Canvas panel;
    Snapshot state;
    Transform stage{};
    HitMap hits;
    HMONITOR screen = nullptr;
    RECT work{};
    POINT pos{}, feet{}, down{}, anchor{}, lastHit{}, popupPos{};
    double scale = 0, nextCheck = 0, hitTime = -1, menuOpened = 0;
    HWND previousForeground = nullptr;
    bool dismissMenu = false;
    int pressedZone = 0;
    bool tracking = false, hidden = false, dirty = true, reposition = false, failed = false;

    explicit Window(Bridge &b) : bridge(b), pref(b.position) {}
    ~Window() {
        if (popup)
            DestroyWindow(popup);
        if (pet)
            DestroyWindow(pet);
        UnregisterClassW(PopupClass, module);
        UnregisterClassW(PetClass, module);
    }
    HWND create(const wchar_t *name, bool overlay) {
        WNDCLASSW wc{};
        wc.hInstance = module;
        wc.hCursor = LoadCursorW(nullptr, IDC_HAND);
        wc.lpszClassName = name;
        wc.lpfnWndProc = route;
        check(RegisterClassW(&wc) != 0);
        DWORD style = WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE;
        HWND w = CreateWindowExW(style, name, overlay ? L"Cat Quest pet" : L"Pet Widget", WS_POPUP, 0, 0, 1, 1,
                                 nullptr, nullptr, module, this);
        check(w != nullptr);
        return w;
    }
    void setup() {
        rig.initialize(now());
        pet = create(PetClass, true);
        popup = create(PopupClass, false);
        if (pref.size < 0 || pref.size > 2)
            pref.size = 1;
        pref.alwaysShowTimer = pref.alwaysShowTimer == 1;
        restore();
    }
    void restore() {
        screen = nullptr;
        EnumDisplayMonitors(
            nullptr, nullptr,
            [](HMONITOR monitor, HDC, LPRECT, LPARAM arg) -> BOOL {
                auto &self = *reinterpret_cast<Window *>(arg);
                MONITORINFOEXW m{};
                m.cbSize = sizeof m;
                if (GetMonitorInfoW(monitor, &m) && screenId(m) == self.pref.screen) {
                    self.screen = monitor;
                    return FALSE;
                }
                return TRUE;
            },
            (LPARAM)this);
        if (!screen)
            screen = MonitorFromPoint({0, 0}, MONITOR_DEFAULTTOPRIMARY);
        auto r = info(screen).rcWork;
        POINT p{};
        bool saved = savedPoint(pref, r, p);
        place(p, screen, !saved);
        reposition = false;
    }
    void place(POINT p, HMONITOR monitor, bool first = false) {
        screen = monitor;
        auto m = info(screen);
        work = m.rcWork;
        UINT dx = 96, dy = 96;
        if (FAILED(GetDpiForMonitor(screen, MDT_EFFECTIVE_DPI, &dx, &dy)))
            dx = 96;
        auto frame = layout(work, dx, p, pref.size, first);
        menu.scale = frame.menuScale;
        scale = frame.scale;
        pos = frame.pos;
        feet = frame.feet;
        stage = frame.stage;
        scene.resize(frame.width, frame.height);
        pref.screen = screenId(m);
        pref.x = (feet.x - work.left) / (float)(work.right - work.left);
        pref.y = (feet.y - work.top) / (float)(work.bottom - work.top);
        if (!tracking)
            save();
        dirty = true;
    }
    void save() {
        std::lock_guard lock(bridge.gate);
        bridge.position = pref;
    }
    void show(Page page) {
        if (page == menu.page)
            return;
        if (!menu.active() && page >= Page::Actions) {
            menuOpened = now();
            previousForeground = GetForegroundWindow();
        }
        dismissMenu = false;
        menu.open(page, state.action, pref);
        dirty = true;
        if (page == Page::Closed) {
            ShowWindow(popup, SW_HIDE);
            return;
        }
        bool interactive = menu.active();
        LONG_PTR styles = GetWindowLongPtrW(popup, GWL_EXSTYLE);
        SetWindowLongPtrW(popup, GWL_EXSTYLE,
                          interactive ? styles & ~(WS_EX_NOACTIVATE | WS_EX_TRANSPARENT)
                                      : styles | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT);
        paintPopup();
        ShowWindow(popup, interactive ? SW_SHOW : SW_SHOWNOACTIVATE);
        if (interactive) {
            SetForegroundWindow(popup);
            SetFocus(popup);
        }
    }
    void paintPopup() {
        int w = roundPx(menu.width * menu.scale), h = roundPx(menu.height * menu.scale);
        panel.resize(w, h);
        XY center = stage.at(432, 842);
        LONG y = pos.y + roundPx(center.y) - h - 9;
        if (y < work.top)
            y = pos.y + scene.height + 8;
        popupPos = {std::clamp(feet.x - w / 2, work.left, std::max(work.left, work.right - w)),
                    std::clamp(y, work.top, std::max(work.top, work.bottom - h))};
        {
            Graphics g(panel.bitmap.get());
            menu.paint(g, art, state.rank, state.label, state.time);
        }
        panel.present(popup, popupPos);
        dirty = false;
    }
    void choose(Action choice) {
        if (!menu.active() || choice == Busy)
            return;
        if (choice == Profile)
            return show(Page::Profile);
        if (choice == Back)
            return show(Page::Actions);
        if (choice == Confirm)
            return show(Page::Confirm);
        show(Page::Closed);
        if (choice >= Small && choice <= Large) {
            pref.size = choice - Small;
            place(feet, screen);
        } else if (choice == Hover || choice == Always) {
            pref.alwaysShowTimer = choice == Always;
            save();
        } else if (choice == Hide || choice == state.action) {
            std::lock_guard lock(bridge.gate);
            bridge.pending = choice;
            bridge.pendingRevision = state.revision;
        }
    }
    void finish(bool click) {
        if (!tracking)
            return;
        tracking = false;
        if (GetCapture() == pet)
            ReleaseCapture();
        if (rig._dragging) {
            rig._dragging = false;
            rig.land();
            save();
        } else if (click && rig.touch(pressedZone)) {
            std::lock_guard lock(bridge.gate);
            bridge.touched = true;
        }
    }
    static LRESULT CALLBACK route(HWND w, UINT msg, WPARAM key, LPARAM raw) noexcept {
        if (msg == WM_NCCREATE)
            SetWindowLongPtrW(w, GWLP_USERDATA, (LONG_PTR)((CREATESTRUCTW *)raw)->lpCreateParams);
        auto self = (Window *)GetWindowLongPtrW(w, GWLP_USERDATA);
        if (self) {
            try {
                return self->message(w, msg, key, raw);
            } catch (...) {
                self->failed = true;
            }
        }
        return DefWindowProcW(w, msg, key, raw);
    }
    LRESULT message(HWND w, UINT msg, WPARAM key, LPARAM raw) {
        POINT point{GET_X_LPARAM(raw), GET_Y_LPARAM(raw)};
        if (w == popup) {
            switch (msg) {
            // Unity can reclaim focus immediately after a training-window switch.
            // Defer dismissal until the message pump is clear of focus callbacks.
            case WM_KILLFOCUS:
                if (menu.active() && now() - menuOpened > .2)
                    dismissMenu = true;
                return 0;
            case WM_SETFOCUS:
                dismissMenu = false;
                return 0;
            case WM_MOUSEMOVE: {
                int i = menu.hit(point);
                if (i != menu.hover) {
                    menu.hover = i;
                    dirty = true;
                }
                TRACKMOUSEEVENT e{sizeof(e), TME_LEAVE, w, 0};
                TrackMouseEvent(&e);
                return 0;
            }
            case WM_MOUSELEAVE:
                menu.hover = -1;
                dirty = true;
                return 0;
            case WM_LBUTTONDOWN:
                menu.pressed = menu.hit(point);
                dirty = true;
                SetCapture(w);
                return 0;
            case WM_LBUTTONUP: {
                int i = menu.pressed;
                menu.pressed = -1;
                if (GetCapture() == w)
                    ReleaseCapture();
                dirty = true;
                if (i >= 0 && i == menu.hit(point))
                    choose(menu.buttons[i].action);
                return 0;
            }
            case WM_CAPTURECHANGED:
                menu.pressed = -1;
                dirty = true;
                return 0;
            case WM_CLOSE:
                show(Page::Closed);
                return 0;
            case WM_KEYDOWN:
                if (!menu.active())
                    return 0;
                if (key == VK_ESCAPE)
                    show(Page::Closed);
                else if (key == VK_RETURN || key == VK_SPACE) {
                    if (!(raw & (1 << 30)))
                        choose(menu.buttons[std::max(0, menu.cursor)].action);
                } else if (key == VK_TAB || (key >= VK_LEFT && key <= VK_DOWN)) {
                    menu.advance(key == VK_UP || key == VK_LEFT || (key == VK_TAB && GetKeyState(VK_SHIFT) < 0));
                    dirty = true;
                }
                return 0;
            }
        }
        if (w == pet) {
            switch (msg) {
            case WM_NCHITTEST:
                ScreenToClient(pet, &point);
                return tracking || hits.at(point) >= 0 ? HTCLIENT : HTTRANSPARENT;
            case WM_MOUSEACTIVATE:
                return MA_NOACTIVATE;
            case WM_DISPLAYCHANGE:
            case WM_SETTINGCHANGE:
            case WM_DPICHANGED:
                reposition = true;
                return 0;
            case WM_CLOSE:
                return 0;
            case WM_RBUTTONUP:
                if (!tracking)
                    show(menu.active() ? Page::Closed : Page::Actions);
                return 0;
            case WM_LBUTTONDOWN:
                show(Page::Closed);
                pressedZone = hits.at(point);
                if (pressedZone < 0)
                    return 0;
                down = point;
                ClientToScreen(w, &down);
                anchor = feet;
                tracking = true;
                SetCapture(w);
                return 0;
            case WM_MOUSEMOVE:
            case WM_LBUTTONUP:
                if (tracking) {
                    ClientToScreen(w, &point);
                    LONG dx = point.x - down.x, dy = point.y - down.y;
                    if (rig._dragging || abs(dx) > 3 || abs(dy) > 3) {
                        rig._dragging = true;
                        POINT target{anchor.x + dx, anchor.y + dy};
                        rig._travel += (target.x - feet.x) / stage.a;
                        place(target, MonitorFromPoint(point, MONITOR_DEFAULTTONEAREST));
                    }
                    if (msg == WM_LBUTTONUP)
                        finish(true);
                }
                return 0;
            case WM_CAPTURECHANGED:
            case WM_CANCELMODE:
                finish(false);
                return 0;
            }
        }
        return DefWindowProcW(w, msg, key, raw);
    }
    bool tick() {
        Snapshot input;
        {
            std::lock_guard lock(bridge.gate);
            if (bridge.stop)
                return false;
            input = bridge.input;
            bridge.input.completed = bridge.input.greet = false;
        }
        if (failed)
            return false;
        if (input.revision < 0)
            return true;
        if (reposition && !tracking) {
            show(Page::Closed);
            restore();
            nextCheck = 0;
        }
        double t = now();
        if (input.revision != state.revision && menu.active())
            show(Page::Closed);
        if (input.rank != state.rank ||
            (menu.page == Page::Timer && (wcscmp(input.time, state.time) || wcscmp(input.label, state.label))))
            dirty = true;
        if (state.revision < 0 || (input.action == End) != (state.action == End) || input.reduced != state.reduced)
            rig.training(input.action == End, input.reduced);
        state = input;
        rig._rank = input.rank;
        rig._remaining = input.remaining;
        rig._resting = input.action == Rest;
        rig._greet = input.greet;
        if (input.completed)
            rig.celebrate();
        if (t >= nextCheck) {
            nextCheck = t + .25;
            hidden = covered(screen);
            if (hidden) {
                finish(false);
                show(Page::Closed);
                ShowWindow(pet, SW_HIDE);
            }
        }
        if (hidden)
            return true;
        POINT p{};
        GetCursorPos(&p);
        if (menu.active()) {
            HWND front = GetForegroundWindow();
            RECT bounds{popupPos.x, popupPos.y, popupPos.x + panel.width, popupPos.y + panel.height};
            bool outside = !PtInRect(&bounds, p) && GetCapture() != popup &&
                           ((GetAsyncKeyState(VK_LBUTTON) | GetAsyncKeyState(VK_RBUTTON)) & 0x8000);
            if (dismissMenu || outside ||
                (front && front != popup && front != previousForeground && t - menuOpened > .2))
                show(Page::Closed);
        }
        POINT local{p.x - pos.x, p.y - pos.y};
        bool over = scene.hit(local.x, local.y) && hits.at(local) >= 0;
        rig._pointer = {tanh(((p.x - feet.x) / stage.a - 52) / 115), tanh(((feet.y - p.y) / scale - 296) / 118)};
        rig.step(t, over && !menu.active());
        scene.draw(art, hits, rig, stage);
        scene.present(pet, pos);
        if (!IsWindowVisible(pet))
            ShowWindow(pet, SW_SHOWNOACTIVATE);
        if (!menu.active()) {
            if (over) {
                lastHit = p;
                hitTime = t;
            }
            bool lunge = input.action == End && p.x == lastHit.x && p.y == lastHit.y && t - hitTime < .5;
            bool display = pref.alwaysShowTimer || (!tracking && (over || lunge));
            show(display && input.time[0] ? Page::Timer : Page::Closed);
        }
        if (dirty && menu.page != Page::Closed)
            paintPopup();
        return true;
    }
};

static void run(Bridge *b) noexcept {
    ULONG_PTR gdip = 0;
    GdiplusStartupInput options;
    bool com = SUCCEEDED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED));
    try {
        SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        check(GdiplusStartup(&gdip, &options, nullptr) == Ok);
        Window w(*b);
        w.setup();
        {
            std::lock_guard lock(b->gate);
            b->opened = true;
            b->ready.notify_one();
        }
        double next = 0;
        for (;;) {
            MSG m{};
            for (int i = 0; i < 64 && PeekMessageW(&m, nullptr, 0, 0, PM_REMOVE); i++) {
                TranslateMessage(&m);
                DispatchMessageW(&m);
            }
            double start = now();
            if (start >= next || w.rig._dragging || w.dirty) {
                if (!w.tick())
                    break;
                next = start + (w.hidden          ? .15
                                : w.rig._dragging ? .016
                                : w.state.reduced ? .08
                                : w.rig._training ? .016
                                                  : .033);
                w.dirty = false;
            }
            DWORD wait = (DWORD)std::clamp((next - now()) * 1000, 1., 50.);
            MsgWaitForMultipleObjectsEx(0, nullptr, wait, QS_ALLINPUT, MWMO_INPUTAVAILABLE);
        }
        if (w.failed)
            throw std::runtime_error("Pet window message failed");
    } catch (...) {
        std::lock_guard lock(b->gate);
        b->failed = true;
        b->ready.notify_one();
    }
    if (gdip)
        GdiplusShutdown(gdip);
    if (com)
        CoUninitialize();
}
} // namespace pet

BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID) {
    if (reason == DLL_PROCESS_ATTACH)
        pet::module = instance;
    return TRUE;
}
API int CQPetOpenV4(Placement *position) {
    using namespace pet;
    if (active || !position)
        return 0;
    try {
        active = new Bridge();
        active->position = *position;
        active->worker = std::thread(run, active);
        std::unique_lock lock(active->gate);
        active->ready.wait(lock, [] { return active->opened || active->failed; });
        if (!active->failed) {
            *position = active->position;
            return 1;
        }
    } catch (...) {
    }
    CQPetClose(position);
    return 0;
}
API void CQPetClose(Placement *position) {
    using namespace pet;
    if (!active)
        return;
    {
        std::lock_guard lock(active->gate);
        active->stop = true;
    }
    if (active->worker.joinable())
        active->worker.join();
    if (position)
        *position = active->position;
    delete active;
    active = nullptr;
}
API int CQPetTickV4(int action, int revision, int reduced, const char *time, const char *label, Placement *position,
                    int rank, int completed, double elapsed, int goal, int greet, int *touch) {
    using namespace pet;
    if (!active || action < Busy || action > Retry)
        return Hide;
    std::lock_guard lock(active->gate);
    if (active->failed)
        return -1;
    auto &in = active->input;
    in.action = (Action)action;
    in.revision = revision;
    in.reduced = reduced != 0;
    in.rank = std::clamp(rank, 0, 4);
    in.completed |= completed != 0;
    in.greet |= greet != 0;
    in.remaining = goal > 0 ? goal - elapsed : INFINITY;
    if (time)
        MultiByteToWideChar(CP_UTF8, 0, time, -1, in.time, 40);
    if (label)
        MultiByteToWideChar(CP_UTF8, 0, label, -1, in.label, 40);
    *position = active->position;
    *touch = active->touched;
    active->touched = false;
    Action result = active->pending;
    active->pending = Busy;
    return result == Hide || active->pendingRevision == revision ? result : Busy;
}
