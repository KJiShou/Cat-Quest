#pragma once
#include "Graphics.h"
#include "Pet.h"

namespace pet {
enum class Page { Closed, Timer, Actions, Profile, Confirm };
struct Button {
    Action action;
    RectF bounds;
    const wchar_t *text;
    int skin;
};
struct Menu {
    Page page = Page::Closed;
    std::vector<Button> buttons;
    int hover = -1, pressed = -1, cursor = -1;
    float scale = 1;
    int width = 214, height = 236;
    bool active() const { return page >= Page::Actions; }
    int hit(POINT p) const {
        for (int i = 0; i < (int)buttons.size(); i++)
            if (buttons[i].action != Busy && buttons[i].bounds.Contains(p.x / scale, p.y / scale))
                return i;
        return -1;
    }
    void advance(bool back) {
        int count = (int)buttons.size();
        if (!count)
            return;
        if (cursor < 0 && back)
            cursor = 0;
        do {
            cursor = (cursor + count + (back ? -1 : 1)) % count;
        } while (buttons[cursor].action == Busy);
    }
    void open(Page next, Action current, Placement pref) {
        hover = pressed = cursor = -1;
        page = next;
        buttons.clear();
        width = 214;
        height = 236;
        if (page == Page::Timer) {
            width = 184;
            height = 36;
        }
        if (page == Page::Confirm) {
            height = 138;
            buttons = {{Dismiss, {11, 39, 192, 42}, L"Keep focusing", Frames::primary},
                       {End, {11, 84, 192, 42}, L"End focus", Frames::secondary}};
        } else if (page == Page::Profile) {
            buttons = {{Back, {11, 185, 192, 40}, L"Back", Frames::primary}};
        } else if (page == Page::Actions) {
            const wchar_t *labels[] = {L"Saving…", L"Start focus", L"End focus…", L"Finish rest", L"Retry save"};
            const wchar_t *sizes[] = {L"S", L"M", L"L"};
            buttons.push_back({current == End ? Confirm : current,
                               {11, 10, 192, 42},
                               labels[current],
                               current == End ? Frames::secondary : Frames::primary});
            for (int i = 0; i < 3; ++i)
                buttons.push_back({Action(Small + i),
                                   {72.f + 44 * i, 56, 42, 38},
                                   sizes[i],
                                   i == pref.size ? Frames::selected : Frames::secondary});
            buttons.push_back(
                {Hover, {72, 98, 64, 38}, L"Hover", pref.alwaysShowTimer ? Frames::secondary : Frames::selected});
            buttons.push_back({Always,
                               {138, 98, 64, 38},
                               L"Always",
                               pref.alwaysShowTimer ? Frames::selected : Frames::secondary});
            buttons.push_back({Profile, {11, 142, 192, 40}, L"Pet profile", Frames::secondary});
            buttons.push_back({Hide, {11, 185, 192, 40}, L"Hide pet", Frames::secondary});
        }
    }
    void paint(Graphics &g, Art &art, int rank, const wchar_t *label, const wchar_t *time) {
        g.Clear(Color(0, 0, 0, 0));
        g.ScaleTransform(scale, scale);
        g.SetSmoothingMode(SmoothingModeAntiAlias);
        g.SetPixelOffsetMode(PixelOffsetModeHalf);
        art.slice(g, Frames::panel, {0, 0, (float)width, (float)height});
        SolidBrush accent(Color(0, 175, 207));
        const Color ink(20, 45, 77), muted(91, 110, 143), red(148, 33, 56);
        if (page == Page::Timer) {
            g.FillEllipse(&accent, 12, 14, 8, 8);
            art.text(g, label, {23, 0, 80, 36}, 15, false);
            art.text(g, time, {101, 0, 74, 36}, 17, true);
        } else if (page == Page::Profile) {
            const wchar_t *titles[] = {L"Just met", L"Familiar", L"Close", L"Trusted", L"Best friends"};
            const wchar_t *perks[] = {L"Head pats", L"Nuzzles", L"Paw greetings", L"Belly rolls",
                                      L"Victory salute"};
            art.text(g, L"PET BOND", {0, 10, 214, 20}, 12, true, Color(0, 130, 153));
            art.text(g, titles[rank], {0, 29, 214, 33}, 22, true);
            Pen edge(Color(164, 180, 203), 1.5f);
            for (int i = 0; i < 5; ++i) {
                if (i <= rank)
                    g.FillEllipse(&accent, 24, 70 + 23 * i, 10, 10);
                else
                    g.DrawEllipse(&edge, 24, 70 + 23 * i, 10, 10);
                std::wstring s = i == rank + 1 ? L"Next: " : L"";
                art.text(g, (s + perks[i]).c_str(), {38, 63.f + 23 * i, 163, 23}, 14, i <= rank,
                         i <= rank ? ink : muted);
            }
        } else if (page == Page::Confirm)
            art.text(g, L"End focus?", {0, 6, 214, 32}, 18, true);
        else {
            art.text(g, L"Size", {11, 56, 58, 38}, 15, false);
            art.text(g, L"Timer", {11, 98, 58, 38}, 15, false);
        }
        for (int i = 0; i < (int)buttons.size(); i++) {
            auto &b = buttons[i];
            bool hot = i == hover || i == cursor, down = pressed == i && i == hover;
            bool danger = b.action == Confirm || b.action == End;
            RectF rect = b.bounds;
            rect.Inflate(hot && !down ? 0.f : -1.5f, -2.f);
            rect.Y += down ? 1.5f : hot ? -1.f : 0.f;
            art.slice(g, b.skin, rect, danger);
            if (cursor == i) {
                Pen ring(Color(15, 121, 222), 1.8f);
                g.DrawRectangle(&ring, rect.X + 3, rect.Y + 3, rect.Width - 6, rect.Height - 7);
            }
            rect.Y -= 1;
            art.text(g, b.text, rect, b.action >= Small && b.action <= Always ? 14.f : 16.f, true,
                     b.action == Busy ? muted
                     : danger         ? red
                                      : ink);
        }
    }
};
} // namespace pet
