#pragma once
#include "Graphics.h"
#include "Pet.h"

namespace pet {
inline int roundPx(double value) { return (int)std::lround(value); }

inline bool coversDisplay(RECT client, RECT monitor) {
    return client.left <= monitor.left && client.top <= monitor.top && client.right >= monitor.right &&
           client.bottom >= monitor.bottom;
}

// Store the cat's feet in work-area coordinates. A removed display can then be
// replaced by the primary display without keeping any out-of-bounds pixels.
inline bool savedPoint(const Placement &pref, RECT work, POINT &point) {
    if (pref.screen && pref.x >= 0 && pref.x <= 1 && pref.y >= 0 && pref.y <= 1) {
        point = {work.left + roundPx((work.right - work.left) * pref.x),
                 work.top + roundPx((work.bottom - work.top) * pref.y)};
        return true;
    }
    point = {work.right - 12, work.bottom - 12};
    return false;
}

struct Layout {
    int width, height;
    POINT pos, feet;
    Transform stage;
    float menuScale;
    double scale;
};

inline Layout layout(RECT work, UINT dpi, POINT p, int size, bool first) {
    static constexpr double sizes[] = {.18, .25, .34};
    LONG width = work.right - work.left, height = work.bottom - work.top;
    check(width > 0 && height > 0);
    float menu = std::min({dpi / 96.f, width / 216.f, height / 238.f});
    double scale = std::min({sizes[size] * menu, width / 1060., height / 906.});
    if (first) {
        p.x -= roundPx(CQFeet.x * scale);
        p.y -= roundPx(CQFeet.y * scale);
    }
    int w = roundPx(1060 * scale), h = roundPx(906 * scale), nearEdge = roundPx(CQFeet.x * scale);
    bool left = p.x + w - nearEdge > work.right && p.x > (work.left + work.right) / 2;
    LONG ax = left ? w - nearEdge : nearEdge, ay = h - roundPx(CQFeet.y * scale);
    POINT pos{std::clamp(p.x - ax, work.left, work.right - w), std::clamp(p.y - ay, work.top, work.bottom - h)};
    POINT feet{pos.x + ax, pos.y + ay};
    double sx = left ? -scale : scale;
    return {w, h, pos, feet, {sx, 0, 0, -scale, ax - CQFeet.x * sx, ay + CQFeet.y * scale}, menu, scale};
}
} // namespace pet
