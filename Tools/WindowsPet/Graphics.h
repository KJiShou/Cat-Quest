#pragma once
#include <windows.h>
#include <gdiplus.h>
#include <shlwapi.h>
#include <algorithm>
#include <array>
#include <cmath>
#include <memory>
#include <stdexcept>
#include <string>
#include <vector>
#include "Rig.h"

namespace pet {
using namespace Gdiplus;
extern HINSTANCE module;

inline void check(bool ok) {
    if (!ok)
        throw std::runtime_error("Desktop pet drawing failed");
}

struct Canvas {
    HDC dc = CreateCompatibleDC(nullptr);
    HBITMAP dib = nullptr;
    HGDIOBJ old = nullptr;
    DWORD *pixels = nullptr;
    std::unique_ptr<Bitmap> bitmap;
    int width = 0, height = 0;

    void clear() {
        bitmap.reset();
        if (old)
            SelectObject(dc, old);
        if (dib)
            DeleteObject(dib);
        old = nullptr;
        dib = nullptr;
        pixels = nullptr;
    }
    ~Canvas() {
        clear();
        DeleteDC(dc);
    }
    void resize(int w, int h) {
        if (w == width && h == height)
            return;
        clear();
        BITMAPINFO bi{};
        auto &info = bi.bmiHeader;
        info.biSize = sizeof(info);
        info.biWidth = w;
        info.biHeight = -h;
        info.biPlanes = 1;
        info.biBitCount = 32;
        info.biCompression = BI_RGB;
        dib = CreateDIBSection(dc, &bi, DIB_RGB_COLORS, reinterpret_cast<void **>(&pixels), nullptr, 0);
        check(dib && pixels && dc);
        old = SelectObject(dc, dib);
        width = w;
        height = h;
        bitmap.reset(new Bitmap(w, h, w * 4, PixelFormat32bppPARGB, (BYTE *)pixels));
        check(bitmap->GetLastStatus() == Ok);
    }
    bool hit(int x, int y) const {
        return x >= 0 && y >= 0 && x < width && y < height && (pixels[y * width + x] >> 24) >= 16;
    }
    void present(HWND window, POINT pos) {
        POINT src{};
        SIZE size{width, height};
        BLENDFUNCTION blend{AC_SRC_OVER, 0, 255, AC_SRC_ALPHA};
        check(UpdateLayeredWindow(window, nullptr, &pos, &size, dc, &src, 0, &blend, ULW_ALPHA) != 0);
    }
};

struct Blob {
    BYTE *data;
    DWORD size;
    explicit Blob(int id) {
        HRSRC r = FindResourceW(module, MAKEINTRESOURCEW(100 + id), RT_RCDATA);
        check(r != nullptr);
        data = (BYTE *)LockResource(LoadResource(module, r));
        size = SizeofResource(module, r);
        check(data && size);
    }
};

struct Art {
    std::array<std::unique_ptr<Bitmap>, Frames::Bold> images;
    PrivateFontCollection fonts[2];
    FontFamily families[2];
    Art() {
        for (int i = 0; i < 2; i++) {
            Blob f(Frames::Bold + i);
            check(fonts[i].AddMemoryFont(f.data, f.size) == Ok);
            int count = 0;
            check(fonts[i].GetFamilies(1, &families[i], &count) == Ok && count == 1);
        }
        for (int i = 0; i < Frames::Bold; i++) {
            Blob b(i);
            auto release = [](IStream *s) { s->Release(); };
            std::unique_ptr<IStream, decltype(release)> stream(SHCreateMemStream(b.data, b.size), release);
            check(stream != nullptr);
            Bitmap source(stream.get());
            check(source.GetLastStatus() == Ok);
            Rect crop(0, 0, source.GetWidth(), source.GetHeight());
            if (i == Frames::island)
                crop = Rect(87, 2, 661, 276);
            if (i < Frames::tail)
                crop = Rect(72, 30, 372, 470);
            // Decode once into premultiplied pixels. Shrink acorn frames to their
            // rendered size at 200% scaling and remove the original baked shadow.
            int w = i < Frames::tail ? 160 : crop.Width, h = i < Frames::tail ? 202 : crop.Height;
            auto &image = images[i];
            image.reset(new Bitmap(w, h, PixelFormat32bppPARGB));
            {
                Graphics g(image.get());
                g.SetInterpolationMode(InterpolationModeHighQualityBicubic);
                check(g.DrawImage(&source, Rect(0, 0, w, h), crop.X, crop.Y, crop.Width, crop.Height, UnitPixel) ==
                      Ok);
            }
            if (i < Frames::tail) {
                BitmapData data{};
                Rect box(0, 0, w, h);
                check(image->LockBits(&box, ImageLockModeRead | ImageLockModeWrite, PixelFormat32bppPARGB, &data) ==
                      Ok);
                for (int y = h * 4 / 5; y < h; y++) {
                    auto row = (BYTE *)data.Scan0 + y * data.Stride;
                    for (int x = 0; x < w; x++) {
                        BYTE *p = row + x * 4;
                        if (p[3] <= 80 && p[0] + p[1] + p[2] < 4)
                            memset(p, 0, 4);
                    }
                }
                image->UnlockBits(&data);
            }
        }
    }
    void text(Graphics &g, const wchar_t *str, RectF box, float size, bool bold, Color color = Color(20, 45, 77)) {
        auto family = &families[bold ? 0 : 1];
        Font font(family, size, family->IsStyleAvailable(FontStyleBold) ? FontStyleBold : FontStyleRegular,
                  UnitPixel);
        StringFormat fmt;
        fmt.SetAlignment(StringAlignmentCenter);
        fmt.SetLineAlignment(StringAlignmentCenter);
        fmt.SetFormatFlags(StringFormatFlagsNoWrap | StringFormatFlagsNoClip);
        SolidBrush ink(color);
        g.SetTextRenderingHint(TextRenderingHintAntiAliasGridFit);
        g.DrawString(str, -1, &font, box, &fmt, &ink);
    }
    void slice(Graphics &g, int id, RectF rect, bool danger = false) {
        Bitmap *bmp = images[id].get();
        float w = (float)bmp->GetWidth(), h = (float)bmp->GetHeight();
        float side = id == Frames::panel ? 69.f : id == Frames::selected ? 37.f : 46.f;
        float top = id == Frames::panel ? 69.f : id == Frames::selected ? 32.f : 67.f;
        float bottom = id == Frames::selected ? 76.f : 69.f;
        float scale = std::min(.25f, rect.Height / (top + bottom + 1));
        float u[] = {0, side, w - side, w}, v[] = {0, top, h - bottom, h};
        float x[] = {rect.X, rect.X + side * scale, rect.GetRight() - side * scale, rect.GetRight()};
        float y[] = {rect.Y, rect.Y + top * scale, rect.GetBottom() - bottom * scale, rect.GetBottom()};
        ImageAttributes attr;
        attr.SetWrapMode(WrapModeTileFlipXY);
        if (id == Frames::secondary) {
            ColorMatrix tint = {{{danger ? 1.f : .90f},
                                 {0, danger ? .886f : .94f},
                                 {0, 0, danger ? .898f : .99f},
                                 {0, 0, 0, 1},
                                 {0, 0, 0, 0, 1}}};
            attr.SetColorMatrix(&tint);
        }
        for (int j = 0; j < 3; j++)
            for (int i = 0; i < 3; i++)
                g.DrawImage(bmp, RectF(x[i], y[j], x[i + 1] - x[i], y[j + 1] - y[j]), u[i], v[j], u[i + 1] - u[i],
                            v[j + 1] - v[j], UnitPixel, &attr);
    }
};

// Compose joints in the original Y-up coordinates. Flip the texture axis
// only when mapping its top-left corner to the final Windows DIB.
struct Transform {
    double a, b, c, d, x, y, opacity = 1;
    XY at(double u, double v) const { return {x + a * u + c * v, y + b * u + d * v}; }
    Transform scaled(double factor) const {
        return {factor * a, factor * b, factor * c, factor * d, factor * x, factor * y, opacity};
    }
    Transform child(Part p) const {
        auto point = at(p.x, p.y);
        double co = cos(p.angle), si = sin(p.angle);
        return {(a * co + c * si) * p.sx,
                (b * co + d * si) * p.sx,
                (c * co - a * si) * p.sy,
                (d * co - b * si) * p.sy,
                point.x,
                point.y,
                p.hidden ? 0 : opacity * p.opacity};
    }
    void apply(Graphics &g, bool flip = false) const {
        Matrix m((float)a, (float)b, (float)(flip ? -c : c), (float)(flip ? -d : d), (float)x, (float)y);
        g.SetTransform(&m);
    }
};

// A draw records the exact transform and anchor used for each interactive sprite.
// Sampling in reverse paint order distinguishes a head pat from a paw or the island.
// Glints, motion trails, shadows and the heart never become touch targets.
struct HitMap {
    struct Layer {
        Transform transform;
        RectF destination;
        Bitmap *image;
        int zone;
    };
    std::vector<Layer> layers;
    int at(POINT point) const {
        for (auto it = layers.rbegin(); it != layers.rend(); ++it) {
            const auto &tr = it->transform;
            double det = tr.a * tr.d - tr.b * tr.c;
            if (std::abs(det) < 1e-8)
                continue;
            double dx = point.x - tr.x, dy = point.y - tr.y;
            double x = (tr.d * dx - tr.c * dy) / det;
            double y = (tr.b * dx - tr.a * dy) / det; // The texture's Y axis points down.
            auto &rect = it->destination;
            double u = (x - rect.X) / rect.Width, v = (y - rect.Y) / rect.Height;
            if (u < 0 || u >= 1 || v < 0 || v >= 1)
                continue;
            Color pixel;
            if (it->image->GetPixel(int(u * it->image->GetWidth()), int(v * it->image->GetHeight()), &pixel) ==
                    Ok &&
                pixel.GetA() >= 16)
                return it->zone;
        }
        return -1;
    }
};

struct Painter {
    Graphics &g;
    Art &art;
    HitMap &hits;
    int zone = 0;
    void sprite(const Transform &tr, int id, float w, float h, float ax = .5f, float ay = .5f) {
        if (tr.opacity < .005)
            return;
        auto image = art.images[id].get();
        tr.apply(g, true);
        RectF dst(-w * ax, -h * (1 - ay), w, h);
        if (zone >= 0 && tr.opacity >= .1)
            hits.layers.push_back({tr, dst, image, zone});
        ImageAttributes attr;
        if (tr.opacity < .999) {
            ColorMatrix tint = {{{1}, {0, 1}, {0, 0, 1}, {0, 0, 0, (float)tr.opacity}, {0, 0, 0, 0, 1}}};
            attr.SetColorMatrix(&tint);
        }
        g.DrawImage(image, dst, 0.f, 0.f, (float)image->GetWidth(), (float)image->GetHeight(), UnitPixel, &attr);
    }
    void oval(Transform tr, Color color, int x, int y, int w, int h) {
        if (tr.opacity < .005)
            return;
        tr.apply(g);
        SolidBrush brush(Color((BYTE)(color.GetA() * tr.opacity), color.GetR(), color.GetG(), color.GetB()));
        g.FillEllipse(&brush, x, y, w, h);
    }
    void effect(Transform tr, bool heart = false) {
        if (tr.opacity < .005)
            return;
        tr.apply(g);
        GraphicsPath path;
        if (heart) {
            path.AddBezier(0, -22, -53, 9, -18, 40, 0, 16);
            path.AddBezier(0, 16, 18, 40, 53, 9, 0, -22);
        } else {
            path.AddBezier(0, 70, 6, 25, 18, 5, 56, 0);
            path.AddBezier(56, 0, 18, -5, 6, -25, 0, -70);
            path.AddBezier(0, -70, -6, -25, -18, -5, -56, 0);
            path.AddBezier(-56, 0, -18, 5, -6, 25, 0, 70);
        }
        auto alpha = (BYTE)(tr.opacity * 255);
        SolidBrush fill(heart ? Color(alpha, 255, 74, 107) : Color(alpha, 255, 255, 202));
        Pen edge(heart ? Color(alpha, 255, 255, 255) : Color(alpha, 255, 168, 10), heart ? 4.f : 9.f);
        edge.SetLineJoin(LineJoinRound);
        g.FillPath(&fill, &path);
        g.DrawPath(&edge, &path);
    }
    void draw(Rig &r, Transform stage);
};
} // namespace pet
