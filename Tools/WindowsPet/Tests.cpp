#include "Painter.h"
#include "Placement.h"
#include "Menu.h"
#include <cstdio>
namespace pet {
HINSTANCE module = GetModuleHandleW(nullptr);
}
using namespace pet;

// Test the actual layered-window hit mask on a private desktop. The interactive
// desktop, pointer and other applications are never switched or captured.
void checkLayeredHit(Canvas &surface) {
    WNDCLASSW wc{};
    wc.hInstance = module;
    wc.lpszClassName = L"CatQuest.TestLayer";
    wc.lpfnWndProc = DefWindowProcW;
    check(RegisterClassW(&wc) != 0);
    POINT at{20, 20};
    HWND below = CreateWindowExW(WS_EX_TOOLWINDOW, wc.lpszClassName, L"Below", WS_POPUP, at.x, at.y, surface.width,
                                 surface.height, nullptr, nullptr, module, nullptr);
    HWND above =
        CreateWindowExW(WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, wc.lpszClassName,
                        L"Pet", WS_POPUP, at.x, at.y, 1, 1, nullptr, nullptr, module, nullptr);
    if (!below || !above)
        fprintf(stderr, "Window creation error %lu\n", GetLastError());
    check(below && above);
    ShowWindow(below, SW_SHOWNOACTIVATE);
    surface.present(above, at);
    ShowWindow(above, SW_SHOWNOACTIVATE);
    auto c = WindowFromPoint({at.x + 1, at.y + 1});
    auto s = WindowFromPoint({at.x + 216, at.y + 380});
    bool corner = c == below;
    bool island = s == above;
    if (!corner || !island)
        fprintf(stderr, "Expected below %p, above %p. Got corner %p, island %p\n", below, above, c, s);
    DestroyWindow(above);
    DestroyWindow(below);
    UnregisterClassW(wc.lpszClassName, module);
    check(corner && island);
    puts("PASS Win32 transparent margin and opaque island on an isolated desktop");
}

void checkTraining() {
    // Sample the exact authored contact frame after varying numbers of intermediate draws.
    Stance reference{};
    for (int fps : {30, 60, 120}) {
        Rig rig{};
        rig.initialize(1000);
        rig.training(true, false);
        for (int i = 0; i * 1.0 / fps < Frames::hitTime; i++)
            rig.step(1000 + i * 1.0 / fps, false);
        rig.step(1000 + Frames::hitTime, false);
        auto pose = rig._currentPose;
        if (fps == 30)
            reference = pose;
        else {
            check(std::abs(reference.blade - pose.blade) < .001);
            check(std::abs(reference.band.x - pose.band.x) < .001);
        }
        rig.training(false, false);
        rig._dragging = true;
        rig.celebrate();
        check(rig._pendingBow);
        rig.step(1001, false);
        rig._dragging = false;
        rig.land();
        rig.step(1001.1, false);
        check(!rig._pendingBow && rig._move && strcmp(rig._move, "bow") == 0);
        rig.training(true, true);
        rig.step(1002, false);
        check(!rig._spark.opacity && rig._acorn.hidden && !rig._heart.opacity);
    }
}
void checkLayout() {
    RECT primary{0, 0, 1920, 1040}, left{-2560, -320, 0, 1080}, narrow{0, -300, 300, 0};
    POINT at{};
    check(!savedPoint({}, primary, at));
    auto initial = layout(primary, 96, at, 1, true);
    check(initial.stage.a < 0 && initial.pos.x + initial.width == primary.right - 12);
    Placement saved{42, .65f, .5f, 1, 0};
    check(savedPoint(saved, left, at) && at.x == -896 && at.y == 380);
    auto highDpi = layout(left, 144, at, saved.size, false);
    check(highDpi.width == roundPx(initial.width * 1.5) && highDpi.feet.x == at.x);
    check(savedPoint(saved, primary, at) && at.x == 1248 && at.y == 520);
    auto restored = layout(primary, 96, at, saved.size, false);
    check(restored.feet.x == at.x && restored.feet.y == at.y);
    for (RECT work : {primary, left, narrow})
        for (UINT dpi : {96, 120, 144, 192, 288})
            for (int size : {0, 1, 2})
                for (POINT p : {POINT{work.left - 99, work.top - 50}, POINT{work.right + 100, work.bottom + 10}}) {
                    auto frame = layout(work, dpi, p, size, false);
                    check(frame.pos.x >= work.left && frame.pos.y >= work.top);
                    check(frame.pos.x + frame.width <= work.right && frame.pos.y + frame.height <= work.bottom);
                    check((frame.stage.a < 0) == (p.x > work.right));
                    auto anchor = frame.stage.at(CQFeet.x, CQFeet.y);
                    check(roundPx(anchor.x) + frame.pos.x == frame.feet.x &&
                          roundPx(anchor.y) + frame.pos.y == frame.feet.y);
                }
    RECT monitor{0, 0, 1920, 1080};
    check(coversDisplay(monitor, monitor) && !coversDisplay(primary, monitor));
    check(!coversDisplay(left, monitor) && coversDisplay({-2560, -320, 1920, 1080}, monitor));
    puts("PASS scaled placement, edge turns, monitor fallback and full-screen bounds");
}

const CLSID png = {0x557cf406, 0x1a04, 0x11d3, {0x9a, 0x73, 0, 0, 0xf8, 0x1e, 0xf3, 0x2e}};

// Match VerifyPet.m's six sleep scenarios. Skip only the initial wait, then
// measure contact points and breathing in the original island coordinates.
void checkSleep(Art &art, bool render) {
    for (int run = 0; run < 6; ++run) {
        Rig r{};
        bool resting = run % 2, reduced = run == 5;
        r.initialize(1000);
        r.training(false, reduced);
        r._resting = resting;
        r.step(1000, false);
        double start = 1000 + (resting ? 45 : 300);
        double bottom = INFINITY, top = -INFINITY, low = INFINITY, high = -INFINITY;
        XY previous{};
        int last = run == 2 ? 51 : 366;
        auto covered = [&] {
            check(!r._mask.hidden && r._mask.opacity == 1 && r._mask.x == 3 && r._mask.y == -54);
            check(r._mouth.opacity == 0 && r._tongue.opacity == 0);
        };
        PetSurface surface;
        HitMap hits;
        auto sample = [&](const wchar_t *name) {
            double scale = run < 2 ? .36 : run < 4 ? .5 : .68;
            surface.resize(roundPx(1060 * scale), roundPx(906 * scale));
            Transform stage{resting ? -scale : scale, 0, 0, -scale, resting ? (double)surface.width : 0.,
                            (double)surface.height};
            surface.draw(art, hits, r, stage);
            XY cheek = stage.child(r._root).child(r._torso).child(r._head).at(0, 20);
            check(hits.at({roundPx(cheek.x), roundPx(cheek.y)}) == 2);
            if (render && name)
                check(surface.bitmap->Save(name, &png, nullptr) == Ok);
        };
        for (int frame = -204; frame <= last; ++frame) {
            r.step(start + frame / 60., false);
            covered();
            if (frame < 0)
                check(r._nap == 0);
            if (!reduced && frame == -15)
                check(r._sword.hidden);
            XY face = r.onIsland(r._head, {});
            if (!reduced && frame > 0)
                check(hypot(face.x - previous.x, face.y - previous.y) < 8);
            previous = face;
            if (frame == -135 && run == 2)
                sample(L"drowsy.png");
            if (frame == 48 && run == 2)
                sample(L"settling.png");
            if (frame < 120)
                continue;
            XY p = r.onIsland(r._arms[0], Rig::nearPaw), q = r.onIsland(r._arms[1], Rig::farPaw);
            check(fabs(p.y - 40) < 1 && fabs(q.y - 32) < 1 && p.x < q.x);
            check(face.y > 145 && face.y < 154 && face.x > 10 && face.x < 30);
            check(r._sword.hidden && r._pawsTucked && r._eyes[0].opacity == 0 && r._lids[0].opacity == 1);
            double back = r._torso.toParent({0, 144}).y;
            bottom = fmin(bottom, back);
            top = fmax(top, back);
            low = fmin(low, face.y);
            high = fmax(high, face.y);
        }
        if (reduced)
            check(top == bottom && high == low);
        else if (run != 2)
            check(top - bottom > 6 && top - bottom < 9 && high - low < 3);
        sample(run == 3 ? L"sleep-left.png" : run == 4 ? L"sleep.png" : nullptr);
        if (run == 3)
            r._dragging = true;
        else if (run == 4)
            r.training(true, false);
        else
            check(r.touch(2) && r._move && strcmp(r._move, "wake") == 0);
        for (int frame = 1; frame <= 100; ++frame) {
            if (run == 3 && frame == 40) {
                r._dragging = false;
                r.land();
            }
            r.step(start + (last + frame) / 60., false);
            covered();
            if (frame == 1 && !reduced) {
                XY face = r.onIsland(r._head, {});
                check(hypot(face.x - previous.x, face.y - previous.y) < 9);
            }
            if (run == 4 && frame == 45)
                check(r._nap == 0 && r._sword.opacity > .99);
            if (run == 0 && frame == 28)
                sample(L"wake.png");
        }
        check(!r._pawsTucked && r._nap == 0);
    }
    puts("PASS masked sleep, grounded paws, breathing, interrupted nap, drag, training and reduced motion");
}

void verify(bool hitTest) {
    check(PetSurface::average(0xffffffff, 0xffffffff, 0xffffffff, 0xffffffff) == 0xffffffff);
    check(PetSurface::average(0xff0080ff, 0, 0, 0) == 0x40002040);
    check(PetSurface::average(0xff002244, 0xff446688, 0xff88aacc, 0xffccee00) == 0xff668866);
    checkLayout();
    checkTraining();
    Art art;
    Rig rig{};
    rig.initialize(1000);
    rig.training(false, false);
    rig.step(1000, false);
    check(rig.touch(2));
    check(!rig.touch(2));
    rig.step(1000.3, false);
    check(rig._heart.opacity > 0);
    rig.step(1301, false);
    check(rig._wasSleeping && rig.touch(1));
    rig.training(true, false);
    rig.step(1302, false);
    check(rig._kind == 0 && rig._next >= 1314 && rig._next <= 1324);
    rig.step(rig._next, false);
    check(rig._kind == 1);
    rig.step(rig._start + .45, false);
    check(rig._spark.opacity > .9);
    auto strike = rig._currentPose;
    rig.touch(2);
    rig.step(rig._start + .45, false);
    check(strike.blade == rig._currentPose.blade);
    PetSurface surface;
    surface.resize(530, 453);
    HitMap hits;
    surface.draw(art, hits, rig, {.5, 0, 0, -.5, 0, 453});
    check(!surface.hit(0, 0) && surface.hit(216, 380));
    if (hitTest)
        checkLayeredHit(surface);
    Menu menu;
    menu.open(Page::Actions, End, {});
    check(menu.buttons[menu.hit({42, 30})].action == Confirm);
    menu.open(Page::Actions, Retry, {});
    check(menu.buttons[0].action == Retry);
    menu.open(Page::Actions, Rest, {});
    check(menu.buttons[0].action == Rest);
    menu.open(Page::Actions, Busy, {});
    check(menu.hit({42, 30}) == -1);
    menu.open(Page::Confirm, End, {});
    check(menu.buttons[0].action == Dismiss);
    menu.advance(true);
    check(menu.buttons[menu.cursor].action == End);
    bool render = GetEnvironmentVariableW(L"CQ_PET_RENDER", nullptr, 0) != 0;
    checkSleep(art, render);
    auto save = [&](const wchar_t *name) { check(surface.bitmap->Save(name, &png, nullptr) == Ok); };
    if (render)
        save(L"hit.png");
    rig.training(false, false);
    rig.step(1400, false);
    surface.draw(art, hits, rig, {.5, 0, 0, -.5, 0, 453});
    check(hits.at({205, 185}) == 2 && hits.at({215, 289}) == 1);
    check(hits.at({0, 0}) == -1 && hits.at({216, 380}) == 0);
    if (render) {
        save(L"idle.png");
        for (auto page : {Page::Actions, Page::Profile, Page::Confirm, Page::Timer}) {
            menu.open(page, End, {0, 0, 0, 1, 0});
            menu.scale = 2;
            surface.resize(menu.width * 2, menu.height * 2);
            {
                Graphics g(surface.bitmap.get());
                menu.paint(g, art, 2, L"Stopwatch", L"01:02:03");
            }
            save(page == Page::Actions   ? L"actions.png"
                 : page == Page::Profile ? L"profile.png"
                 : page == Page::Confirm ? L"confirm.png"
                                         : L"timer.png");
        }
    }
}

int main() {
    HDESK original = GetThreadDesktop(GetCurrentThreadId()), privateDesktop = nullptr;
    if (GetEnvironmentVariableW(L"CQ_PET_HIT_TEST", nullptr, 0)) {
        auto name = L"CatQuestPetTest" + std::to_wstring(GetCurrentProcessId());
        privateDesktop = CreateDesktopW(name.c_str(), nullptr, nullptr, 0,
                                        DESKTOP_CREATEWINDOW | DESKTOP_READOBJECTS | DESKTOP_WRITEOBJECTS, nullptr);
        if (!privateDesktop || !SetThreadDesktop(privateDesktop)) {
            fprintf(stderr, "Isolated desktop unavailable: %lu\n", GetLastError());
            return 3;
        }
        SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    }
    ULONG_PTR token;
    GdiplusStartupInput options;
    if (GdiplusStartup(&token, &options, nullptr) != Ok)
        return 1;
    try {
        verify(privateDesktop != nullptr);
    } catch (const std::exception &e) {
        fprintf(stderr, "%s\n", e.what());
        return 2;
    }
    GdiplusShutdown(token);
    if (privateDesktop) {
        SetThreadDesktop(original);
        CloseDesktop(privateDesktop);
    }
    puts("Pet render, motion and menu checks passed.");
}
