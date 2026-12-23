// Pose keys measured from Ninja/idle, idle active, slash, jump A/B and crouch.
// Space is the original 1258 x 981 artwork, relative to (535, 795) at the
// soles, with positive Y up. The two position tracks follow the red belt and
// headband. The blade turns in world space, the other joints in local space.
#pragma once
#include <math.h>
#include <stddef.h>

typedef struct {
    double x, y, degrees;
} Joint;
typedef struct {
    Joint belt, band, backFoot, frontFoot;
    double paw, wrist, blade, tail, ribbon, fold;
} Stance;
typedef struct {
    double time;
    Stance pose;
} PoseKey;

static double Rad(double degrees) { return degrees * M_PI / 180.; }

// Shape-preserving cubic interpolation. Across a reversal the tangent
// vanishes. Otherwise adjacent sections share the same velocity, including
// when the artist has placed keys at unequal intervals.
static double Tangent(double a, double b, double before, double after) {
    if (a * b <= 0) return 0;
    return 3 * (before + after) / ((before + 2 * after) / a + (2 * before + after) / b);
}
static double Hermite(double a, double b, double c, double d, double h0, double h1, double h2, double u) {
    double speed = (c - b) / h1;
    double left = h0 > 0 ? Tangent((b - a) / h0, speed, h0, h1) : 0;
    double right = h2 > 0 ? Tangent(speed, (d - c) / h2, h1, h2) : 0;
    return b + (c - b) * u * u * (3 - 2 * u) + h1 * u * (1 - u) * ((1 - u) * left - u * right);
}

// All tracks are sampled together, independent of display refresh rate.
static Stance ReadKeys(const PoseKey *keys, size_t count, double seconds) {
    if (seconds <= keys[0].time) return keys[0].pose;
    if (seconds >= keys[count - 1].time) return keys[count - 1].pose;
    size_t i = 0;
    while (keys[i + 1].time < seconds)
        i++;
    const PoseKey *b = &keys[i], *c = b + 1;
    const PoseKey *a = i ? b - 1 : b, *d = i + 2 < count ? c + 1 : c;
    double h0 = b->time - a->time, h1 = c->time - b->time, h2 = d->time - c->time;
    double u = (seconds - b->time) / h1;
#define TRACK(f) Hermite(a->pose.f, b->pose.f, c->pose.f, d->pose.f, h0, h1, h2, u)
#define JOINT(f)                                                                                                     \
    {                                                                                                                \
        TRACK(f.x), TRACK(f.y), TRACK(f.degrees)                                                                     \
    }
    Stance result = {JOINT(belt),  JOINT(band),  JOINT(backFoot), JOINT(frontFoot), TRACK(paw),
                    TRACK(wrist), TRACK(blade), TRACK(tail),     TRACK(ribbon),    TRACK(fold)};
    return result;
#undef JOINT
#undef TRACK
}

static Stance Blend(Stance a, Stance b, double w) {
    if (w <= 0) return a;
    if (w >= 1) return b;
#define MIX(f) (a.f + w * (b.f - a.f))
#define JOINT(f)                                                                                                     \
    {                                                                                                                \
        MIX(f.x), MIX(f.y), MIX(f.degrees)                                                                           \
    }
    Stance result = {JOINT(belt), JOINT(band), JOINT(backFoot), JOINT(frontFoot), MIX(paw),
                    MIX(wrist),  MIX(blade),  MIX(tail),       MIX(ribbon),      MIX(fold)};
    return result;
#undef JOINT
#undef MIX
}

// FocusIdle uses 15 poses in one second. The sword changes angle only
// three degrees as the eyes drop 11 px. The tail turns a little later.
// clang-format off
static const PoseKey IdleCycle[] = {
    // sec   belt           headband         rear foot    lead foot    paw wrist blade tail ties fold
    {0,     {{ 0,83, 0}, {-23,350, 0}, {-42,43,0}, {24,43,0},   0, -1, 64,   0,  0, 0}},
    {.200,  {{-1,80, 0}, {-25,346, 0}, {-42,43,0}, {24,43,0},   1,  1, 65,  -2, -5, 0}},
    {.467,  {{-2,76, 1}, {-29,339, 1}, {-42,43,0}, {24,43,0},   4,  4, 67, -10, -1, 0}},
    {.600,  {{-1,77, 1}, {-28,341, 1}, {-42,43,0}, {24,43,0},   3,  3, 66, -12,  4, 0}},
    {.800,  {{-1,81, 0}, {-25,347, 0}, {-42,43,0}, {24,43,0},   1,  0, 65,  -6,  3, 0}},
    {1,     {{ 0,83, 0}, {-23,350, 0}, {-42,43,0}, {24,43,0},   0, -1, 64,   0,  0, 0}},
};

// FocusTrainingLoop: start on 12/60, connect on 27/60 and recover on
// 42/60. Keep the recoil within the smaller floating island. Two extra
// in-betweens guide the tip around the face and through the target.
static const PoseKey DownCut[] = {
    // sec   belt             headband         rear foot      lead foot     paw wrist blade tail ties fold
    {.180, {{  0, 82,  0}, { -23,350,  0}, {-42, 43,  0}, {24, 43,  0},    0,  -1,  64,   0,   0, 0}},
    {.206, {{ -3, 78,  2}, { -34,341,  2}, {-42, 43,  0}, {24, 43,  0},    4,  12,  77,   2,  -2, 0}},
    {.249, {{-26, 66, 12}, {-104,299, 17}, {-42, 43,  0}, {24, 43,  0},   40,  58, 128,  12, -17,.04}},
    {.297, {{-42, 57, 18}, {-162,264, 33}, {-42, 43,  0}, {24, 43,  0},   72,  86, 168,  16, -30,.10}},
    {.328, {{-42, 67, 17}, {-166,282, 37}, {-42, 43,  0}, {24, 43,  0},   81,  90, 171,  13, -33,.18}},
    {.371, {{-11,129,  4}, { -96,371, 28}, {-50, 80,-24}, {21, 82,-21},   34,  78, 135,  19, -38,.54}},
    {.407, {{  9,172, -8}, { -15,417, 17}, {-54,122,-52}, {19,118,-45},   -5,  48,  78,  30, -54,.92}},
    {.450, {{ 18,189,-15}, {  69,437,  8}, {-54,149,-59}, {24,134,-54},  -37,  -9,   9,  12, -76, 1}},
    {.486, {{ 31,166,-20}, { 119,390,  1}, {-43,136,-66}, {38,114,-53},  -44, -26, -18,  -8,-100,.95}},
    {.533, {{ 48,122,-26}, { 162,319, -9}, {-30,110,-56}, {63, 79,-28},  -38, -17, -10, -34,-112,.64}},
    {.574, {{ 54, 79,-29}, { 180,262,-16}, {-19, 75,-36}, {61, 43,  0},  -27,  -6,   4, -46,-101,.36}},
    {.609, {{ 40, 69,-25}, { 155,261,-15}, {-37, 51,-13}, {61, 43,  0},  -20,  -5,  13, -39, -80,.16}},
    {.654, {{ 18, 80,-13}, {  74,322, -8}, {-42, 43,  0}, {44, 59,-12},  -10,  -3,  36, -19, -44,.06}},
    {.708, {{  2, 86, -2}, {   1,352, -2}, {-42, 43,  0}, {24, 43,  0},    0,   1,  60,  -2, -16,  0}},
    {.790, {{ -2, 84,  1}, { -30,353,  1}, {-42, 43,  0}, {24, 43,  0},    3,   2,  66,   4,   6,  0}},
    {.935, {{  0, 82,  0}, { -23,350,  0}, {-42, 43,  0}, {24, 43,  0},    0,  -1,  64,   0,   0,  0}}
};
// One quiet weight transfer, from ninja-idle active 00/04/07/11/14.
// Feet stay planted during the pause between swings.
static const PoseKey Guard[] = {
    {0,    {{23,80,-1}, { 24,337, 4}, {-42,43,0}, {24,43,0}, 16, -1,62, -5,  0,0}},
    {.167,{{-30,71,-3}, {-21,343,-3}, {-42,43,0}, {24,43,0}, -4, -3,62, -2, -8,0}},
    {.292,{{  5,82,-1}, {-14,358, 1}, {-42,43,0}, {24,43,0}, -7,  2,65, -5,  6,0}},
    {.458,{{ 37,64,-5}, { 26,315, 0}, {-42,43,0}, {24,43,0}, 12, 12,71,-16,-12,.14}},
    {.583,{{ 23,78,-1}, { 24,334, 3}, {-42,43,0}, {24,43,0}, 16,  2,63, -9,  3,0}},
};
// clang-format on

static Stance IdlePose(double cycle) {
    return ReadKeys(IdleCycle, sizeof IdleCycle / sizeof *IdleCycle, cycle - floor(cycle));
}
static Stance SlashPose(double t) { return ReadKeys(DownCut, sizeof DownCut / sizeof *DownCut, t); }
static Stance GuardPose(double t) { return ReadKeys(Guard, sizeof Guard / sizeof *Guard, t); }

// The previous reaction may still be unwinding when the next one starts.
// Keep its side, ear or paw choice until that same gesture plays again.
typedef enum {
    ReactHover,
    ReactWake,
    ReactGrumpy,
    ReactPet,
    ReactPoke,
    ReactLand,
    ReactBow,
    ReactTap,
    ReactHello,
    ReactLife,
    ReactLook,
    ReactionCount
} Reaction;

typedef struct {
    double last, releasedAt;
} Gesture;

// A drag or a new gesture can interrupt grooming, a head rub or a full roll.
// Keep the authored timing while active, then let the old pose unwind.
static double Release(Gesture *g, double weight, double now, double duration) {
    if (fabs(weight) > .001) {
        g->last = weight;
        g->releasedAt = now;
        return weight;
    }
    double x = fmin(1, fmax(0, (now - g->releasedAt) / duration));
    return g->last * (1 - x * x * (3 - 2 * x));
}

// A critically damped response makes pickup and release continuous even
// when a second drag begins before the paws have settled from the first.
static double Follow(double value, double *speed, double destination, double rate, double dt) {
    double offset = value - destination, drive = *speed + rate * offset;
    double decay = exp(-rate * dt);
    *speed = (*speed - rate * drive * dt) * decay;
    return destination + (offset + drive * dt) * decay;
}

static double Ramp(double t, double a, double b) {
    double x = fmax(0, fmin(1, (t - a) / (b - a)));
    return x * x * (3 - 2 * x);
}
static double Wave(double t, double a, double b) { return sin(M_PI * Ramp(t, a, b)); }
static double Pulse(double t, double start, double peak, double end) {
    return Ramp(t, start, peak) * (1 - Ramp(t, peak, end));
}
static double Mix(double a, double b, double amount) { return a + amount * (b - a); }
static double SleepDelay(int resting) { return resting ? 45 : 300; }
