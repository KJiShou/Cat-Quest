#pragma once
#include "Graphics.h"
namespace pet {
inline void Painter::draw(Rig &r, Transform stage) {
    hits.layers.clear();
    zone = 0;
    g.SetPixelOffsetMode(PixelOffsetModeHalf);
    g.SetSmoothingMode(SmoothingModeAntiAlias);
    g.SetInterpolationMode(InterpolationModeNearestNeighbor);
    sprite(stage.child({432.5, 158}), Frames::island, 661, 276);
    oval(stage.child(r._shadow), Color(54, 0, 0, 0), -116, -15, 238, 34);
    oval(stage.child(r._targetShade), Color(61, 0, 0, 0), -62, -15, 124, 30);
    zone = -1;
    for (int i = 0; i < 4; i++)
        sprite(stage.child(r._swipe[i]), Frames::slash_0 + i, 300, 410);
    zone = 0;
    sprite(stage.child(r._acorn), r.frameIndex, 214, 262);
    zone = 1;
    auto root = stage.child(r._root);
    sprite(root.child(r._tail), Frames::tail, 167, 141, .86f, .35f);
    sprite(root.child(r._legs[0]), Frames::leg_l_side, 100, 87);
    sprite(root.child(r._legs[1]), Frames::leg_r_side, 100, 87);
    auto torso = root.child(r._torso);
    sprite(torso.child(r._arms[1]), Frames::arm_l, 126, 103, .18f, .78f);
    auto sword = torso.child(r._sword);
    sprite(sword, Frames::weapon, 205, 363, .194f, .132f);
    effect(sword.child({-205 * .194, -363 * .132}).child(r._glint));
    sprite(torso.child(r._grip), Frames::hand_holding, 59, 86);
    sprite(torso.child({-9, 66}), Frames::hips, 190, 37);
    sprite(torso.child({-13, 144}), Frames::body, 207, 146);
    auto drawPaw = [&] {
        zone = 1;
        sprite(torso.child(r._arms[0]), Frames::arm_r, 109, 151, .71f, .82f);
    };
    if (r._pawsTucked)
        drawPaw();
    zone = 2;
    auto head = torso.child(r._head);
    sprite(head.child(r._shortRibbon), Frames::band_tail_b, 31, 132, .4f, .97f);
    sprite(head.child(r._ribbon), Frames::band_tail_a, 66, 150, .85f, .97f);
    sprite(head.child(r._ears[1]), Frames::ear_l, 127, 98);
    sprite(head.child({5, 25}), Frames::head, 304, 239);
    oval(head, Color(230, 163, 77), -45, -76, 163, 148);
    for (int i = 0; i < 2; i++) {
        float width = i ? 69.f : 104.f;
        auto eye = head.child(r._eyes[i]);
        float closed = (float)r._eyeClosure[i];
        bool masked = closed > 0 && closed < 1 && eye.opacity > .005;
        GraphicsState before{};
        if (masked) {
            // Match the two quadratic eyelid curves in AppKit using cubic Beziers.
            // Clip both the eye and its pupil in the moving head's coordinate space.
            before = g.Save();
            eye.apply(g);
            float x = width / 2, center = -15 * closed, gap = 52 * (1 - closed), bend = 19 * closed;
            float top = center + bend + gap, bottom = center + bend - gap, control = 4 * bend / 3;
            GraphicsPath opening;
            opening.AddBezier(-x, top, -x / 3, top - control, x / 3, top - control, x, top);
            opening.AddLine(x, top, x, bottom);
            opening.AddBezier(x, bottom, x / 3, bottom - control, -x / 3, bottom - control, -x, bottom);
            opening.CloseFigure();
            check(g.SetClip(&opening, CombineModeIntersect) == Ok);
        }
        sprite(eye, i ? Frames::eye_l : Frames::eye_r, width, 95);
        sprite(eye.child({-width / 2, -47.5}).child(r._pupils[i]), i ? Frames::pupil_l : Frames::pupil_r,
               i ? 29.f : 34.f, 52);
        if (masked)
            check(g.Restore(before) == Ok);
        auto lid = head.child(r._lids[i]);
        if (lid.opacity > .005) {
            lid.apply(g);
            Pen pen(Color((BYTE)(255 * lid.opacity), 46, 20, 15), 10.f);
            pen.SetLineCap(LineCapRound, LineCapRound, DashCapRound);
            g.DrawBezier(&pen, -37, 0, -15, 19, 15, 19, 37, 0);
        }
    }
    sprite(head.child(r._mouth), Frames::mouth, 49, 36);
    oval(head.child(r._tongue), Color(255, 125, 130), -12, -18, 24, 36);
    sprite(head.child(r._mask), Frames::mask, 327, 113);
    sprite(head.child({-2, 41}), Frames::hood, 344, 281);
    sprite(head.child(r._ears[0]), Frames::ear_r, 143, 119);
    sprite(head.child({0, 60}), Frames::band, 353, 49);
    if (!r._pawsTucked)
        drawPaw();
    auto sleep = stage.child(r._sleepMark);
    if (sleep.opacity > .005) {
        if (sleep.a < 0)
            sleep = sleep.child({0, 0, 0, -1, 1});
        sleep.apply(g, true);
        art.text(g, L"Z z", {-45, -22, 90, 52}, 38, true, Color((BYTE)(160 * sleep.opacity), 0, 0, 0));
        art.text(g, L"Z z", {-45, -26, 90, 52}, 38, true, Color((BYTE)(255 * sleep.opacity), 255, 255, 255));
    }
    effect(stage.child(r._spark));
    effect(stage.child(r._heart), true);
}

struct PetSurface final : Canvas {
    Canvas samples;

    // Four premultiplied pixels, rounded in separate blue/red and green/alpha lanes.
    static DWORD average(DWORD a, DWORD b, DWORD c, DWORD d) {
        auto pair = [](DWORD x, DWORD y, DWORD u, DWORD v) {
            constexpr DWORD mask = 0x00ff00ff;
            return (((x & mask) + (y & mask) + (u & mask) + (v & mask) + 0x00020002) >> 2) & mask;
        };
        return pair(a, b, c, d) | (pair(a >> 8, b >> 8, c >> 8, d >> 8) << 8);
    }

    // On rotated sprites GDI+ bilinear interpolation can cost more than rendering
    // the whole scene at 2x. Filter once and keep the native hit map in screen pixels.
    void draw(Art &art, HitMap &hits, Rig &rig, Transform stage) {
        samples.resize(2 * width, 2 * height);
        {
            Graphics g(samples.bitmap.get());
            g.Clear(Color(0, 0, 0, 0));
            Painter{g, art, hits}.draw(rig, stage.scaled(2));
        }
        for (auto &layer : hits.layers)
            layer.transform = layer.transform.scaled(.5);
        auto dst = pixels;
        for (int y = 0; y < height; ++y) {
            const auto top = samples.pixels + 2 * y * samples.width;
            const auto bottom = top + samples.width;
            for (int x = 0; x < samples.width; x += 2)
                *dst++ = average(top[x], top[x + 1], bottom[x], bottom[x + 1]);
        }
    }
};
} // namespace pet
