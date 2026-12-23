#pragma once
#include "../MacPet/PetMotion.h"
#include "Frames.h"
#include <random>

struct XY {
    double x, y;
};
constexpr XY CQFeet{432, 220};
struct Part {
    double x = 0, y = 0, angle = 0, sx = 1, sy = 1, opacity = 1;
    bool hidden = false;

    XY toParent(XY point) const {
        double a = cos(angle), b = sin(angle);
        return {x + a * sx * point.x - b * sy * point.y, y + b * sx * point.x + a * sy * point.y};
    }
    XY fromParent(XY point) const {
        double a = cos(angle), b = sin(angle);
        return {((point.x - x) * a + (point.y - y) * b) / sx, ((point.y - y) * a - (point.x - x) * b) / sy};
    }
};
inline void Pose(Part &p, double x, double y, double r, double sx, double sy) {
    p.x = x;
    p.y = y;
    p.angle = r;
    p.sx = sx;
    p.sy = sy;
}

// Same stage coordinates, state transitions and gesture timing as CQPetArt.
// This object lives only on the native window thread.
struct Rig {
    Part _island, _spark, _acorn, _torso, _head, _root, _sword, _shadow, _targetShade;
    Part _tail, _ears[2], _eyes[2], _pupils[2], _legs[2], _arms[2], _mask, _mouth, _ribbon, _grip;
    Part _heart, _lids[2], _tongue;
    double _lastFrame, _gaze, _turnTime, _nap, _meditation;
    XY _pointer, _focus;
    double _carry, _carrySpeed, _sway, _swaySpeed, _travel, _dropWeight;
    Stance _currentPose, _exitPose;
    double _lift, _exitLift, _cycle, _period, _slashBegin, _slashEnd, _targetPeriod;
    Part _shortRibbon, _swipe[4];
    bool _returning;
    double _lastSit, _fromSit;
    Gesture _rub, _groom, _stretch, _polish, _adjust, _roll, _greeting, _bow;
    Gesture _poke, _glance, _look, _startle, _wake, _yawn, _heavyLids, _impact;
    int _lastLife, _lastGroup;
    bool _wasResting, _wasSleeping, _pawsTucked;
    double _eyeClosure[2];
    double _lastGrumpy, _rubStart, _lifeStart, _waveStart, _tapStart, _lastGaze, _nextBlink;
    double _blade, _fromBlade, _sheathe, _restBlend;
    bool _pendingBow;
    Part _glint;
    Part _sleepMark;
    double _hitTime, _now, _start, _next, _life, _small, _lastTouch, _hoverAt, _effect, _lastTap, _special, _born;
    int _group, _kind, _clicks, _lastChoice[ReactionCount];
    bool _training, _reduced, _hover, _awake;
    const char *_move;
    double _until;
    int _rank, frameIndex;
    double _remaining;
    bool _resting, _dragging, _greet;
    std::minstd_rand random;
    int choose(int n) { return std::uniform_int_distribution<int>(0, n - 1)(random); }

    void initialize(double now) {
        random.seed((unsigned)(now * 1000));
        _period = Frames::idlePeriod;
        _hitTime = Frames::hitTime;
        _slashBegin = Frames::slashBegin;
        _slashEnd = Frames::slashEnd;
        _targetPeriod = Frames::targetPeriod;
        _remaining = INFINITY;
        for (int i = 0; i < ReactionCount; i++)
            _lastChoice[i] = choose(2);
        _now = now;
        _lastTouch = _born = _now;
        _small = _now + 22;
        _life = _now + 76;
        _effect = _now - 100;
        _lastTap = _now - 100;
        _nextBlink = _now + 5;
        _currentPose = IdlePose(0);
    }
    void training(bool training, bool reduced) {
        _returning = _training && !training && !reduced;
        _exitPose = _currentPose;
        _exitLift = _lift;
        _fromBlade = _blade;
        _fromSit = _lastSit;
        _pendingBow = false;
        _effect = _now - 100;
        _training = training;
        _reduced = reduced;
        _next = 0;
        _group = 0;
        _move = nullptr;
        _until = 0;
        _lastTouch = _now;
        _special = _now - 200;
        _awake = false;
        _turnTime = _now;
        _lastGroup = -1;
        _small = _now + 20;
        _life = _now + 75;
    }
    void play(const char *move, double d, Reaction i) {
        _lastChoice[i] = !_lastChoice[i];
        if (i == ReactPet)
            _rubStart = _now;
        // Preserve the accent clocks through the release of an interrupted gesture.
        if (i == ReactLife)
            _lifeStart = _now;
        if (i == ReactHello)
            _waveStart = _now;
        _move = move;
        _until = _now + d;
    }
    void land() {
        if (_training)
            return;
        _dropWeight = .35 + .65 * _carry;
        play("land", .5, ReactLand);
    }
    void celebrate() {
        if (_dragging)
            _pendingBow = true;
        else
            play("bow", 2, ReactBow);
    }
    bool touch(int zone) {
        if (!zone)
            return false;
        bool fresh = _now - _lastTap >= 2;
        if (_now - _tapStart >= 2) {
            _clicks = 0;
            _tapStart = _now;
        }
        _clicks = fresh ? 1 : _clicks + 1;
        _lastTap = _now;
        _lastTouch = _now;
        if (_training) {
            if (_now - _effect >= 3) {
                _effect = _now;
                _lastChoice[ReactTap] ^= 1;
            }
        } else if (_wasSleeping)
            play("wake", 1.4, ReactWake);
        else if (_clicks == 3 && _now - _lastGrumpy > 15) {
            _lastGrumpy = _now;
            play("grumpy", 1, ReactGrumpy);
        } else if (fresh)
            play(zone == 2 ? "pet" : "poke", 1.2, zone == 2 ? ReactPet : ReactPoke);
        return fresh;
    }
    void step(double t, bool hover) {
        double dt = fmin(.1, fmax(0, t - _lastFrame));
        // Integrate speed, not phase. Falling asleep slows the same breath
        // rather than jumping to an unrelated point of another animation.
        double rate = Mix(1 - .68 * _lastSit - .14 * _restBlend, .26, _nap) / _period;
        if (!_reduced)
            _cycle += fmax(0, t - (_lastFrame > 0 ? _lastFrame : _born)) * rate;
        _now = t;
        _lastFrame = t;
        if (_wasResting != _resting) {
            _wasResting = _resting;
            _lastTouch = t;
        }
        if (_dragging) {
            _lastTouch = t;
            _move = nullptr;
        }
        // The game may pass through Saving before it confirms Resting.
        _restBlend += -expm1(-dt * 7) * ((_resting ? 1 : 0) - _restBlend);
        _carry = Follow(_carry, &_carrySpeed, _dragging && !_training ? 1 : 0, _dragging ? 28 : 22, dt);
        double velocity = _dragging && !_training && dt > 0 ? tanh(_travel / (dt * 900)) : 0;
        _sway = Follow(_sway, &_swaySpeed, velocity, 24, dt);
        _travel = 0;
        if (!_dragging && _pendingBow) {
            _pendingBow = false;
            if (!_training)
                celebrate();
        }
        if (t > _nextBlink + .22)
            _nextBlink = t + 5 + choose(8);
        if (_training && _next && t - _next > 22)
            _next = 0;
        if (_training && (!_next || t >= _next)) {
            // Recover from a nap or a tucked-away sword before winding up.
            _start = t + ((_group == 0 && (_nap > .1 || _sheathe > .5)) ? .42 : 0);
            _next = t + 12 + choose(11);
            _kind = _lastGroup == 0 ? 1 : 0;
            _meditation = _group % 3 == 2;
            if (_meditation)
                _next = fmax(_next, t + 15);
            if (_remaining < 5)
                _kind = 0;
            if (t - _special >= 300 && _group > 0 && _remaining > 3) {
                _kind = 2;
                _special = t;
            }
            _lastGroup = _kind;
            _group++;
        }
        if (hover && !_hover && t - _lastGaze >= 5) {
            _hoverAt = t;
            _lastChoice[ReactHover] ^= 1;
        }
        if (hover && t - _hoverAt > .4 && t - _hoverAt < 2)
            _lastGaze = _hoverAt;
        _hover = hover;
        double targetGaze = hover && !_dragging && t - _hoverAt > .16 && t - _hoverAt < 2 ? 1 : 0;
        _gaze += (targetGaze - _gaze) * -expm1(-dt * 10);
        if (hover) {
            _focus.x += (_pointer.x - _focus.x) * -expm1(-dt * 17);
            _focus.y += (_pointer.y - _focus.y) * -expm1(-dt * 17);
        }
        double untilNap = _lastTouch + SleepDelay(_resting) - t;
        bool sleeping = !_training && !_dragging && untilNap <= 0;
        if (_wasSleeping && !sleeping) {
            // Discard autonomous actions that came due while curled up.
            _small = t + 20;
            _life = t + 75;
        }
        _wasSleeping = sleeping;
        double riseRate = _training ? 2.8 : _dragging ? 2.1 : .89;
        if (_reduced)
            _nap = sleeping ? 1 : 0;
        else if (sleeping)
            _nap = fmin(1, _nap + .55 * fmin(dt, -untilNap));
        else
            _nap = fmax(0, _nap - dt * riseRate);
        if (t >= _until)
            _move = nullptr;
        if (!_training && !_move && !_dragging && !_reduced && untilNap > 7 && !_nap) {
            if (!_awake) {
                _awake = true;
                if (_greet && t - _born < 2)
                    play("hello", 1.6, ReactHello);
            } else if (t >= _life) {
                _life = t + 75 + choose(76);
                _lastLife = (_lastLife + 1 + choose(3)) % 4;
                static const char *moves[] = {"lick", "stretch", "clean", "band"};
                play(moves[_lastLife], 4, ReactLife);
            } else if (t >= _small) {
                _small = t + 20 + choose(21);
                play("look", 1.8, ReactLook);
            }
        }
        pose(t, dt);
    }
    void SlashLight(double t, bool visible, double lift) {
        double frame = (t - .448) * 24;
        for (int i = 0; i < 4; i++) {
            double intensity = visible ? 1 - Ramp(fabs(frame - i), 0, 1) : 0;
            _swipe[i].opacity = intensity * Ramp(t, .418, .45) * .82;
            if (intensity <= 0)
                continue;
            double progress = Ramp(t, .39, .585);
            Pose(_swipe[i], 790 + 26 * progress, 549 + lift - 67 * progress, -.09 - progress * .18, 1, 1);
        }
    }
    void PositionGlint(double x, double y) { Pose(_glint, x, y, 0, .33, .33); }
    void SelectAcorn(double phase) {
        double frame = fmod(phase, _targetPeriod) / _targetPeriod;
        size_t k = 0;
        while (k + 1 < std::size(Frames::frames) && Frames::times[k + 1] <= frame)
            ++k;
        frameIndex = Frames::frames[k];
    }
    void SetPawDepth(bool tucked) { _pawsTucked = tucked; }
    void EyeClosure(int index, double closed) { _eyeClosure[index] = closed; }

    // These are the same contact points as CQPetArt.settle, expressed relative
    // to the painted arm anchors instead of the bottom left of each layer.
    static constexpr XY nearPaw{42 - 109 * .71, 45 - 151 * .82};
    static constexpr XY farPaw{92 - 126 * .18, 32 - 103 * .78};
    XY onIsland(const Part &part, XY point) const { return _torso.toParent(part.toParent(point)); }
    void plant(Part &part, XY point, XY start, XY end, double arc, double direction, double oldLean, double lean,
               double weight) {
        XY contact{Mix(start.x, end.x, weight), Mix(start.y, end.y, weight) + arc * 4 * weight * (1 - weight)};
        XY local = _torso.fromParent(contact);
        double angle = Mix(part.angle + oldLean, direction, weight) - lean;
        Pose(part, local.x - point.x * cos(angle) + point.y * sin(angle),
             local.y - point.x * sin(angle) - point.y * cos(angle), angle, 1, 1);
    }
    void Settle(double progress, double breath, double standing) {
        XY nearStart = onIsland(_arms[0], nearPaw), farStart = onIsland(_arms[1], farPaw);
        XY headStart = onIsland(_head, {});
        double flank = Ramp(progress, .22, .86);
        for (int i = 0; i < 2; i++) {
            auto &foot = _legs[i];
            double tuck = i ? Ramp(progress, .42, .72) : Ramp(progress, .10, .42);
            double height = Mix(cos(foot.angle) * foot.sy, .62, flank);
            double lift = 4 * tuck * (1 - tuck);
            Pose(foot, Mix(foot.x, i ? -70 : -119, tuck), 43 * height + 11 * lift, Rad(7) * lift, 1, height);
        }
        double turn = Mix(standing, Rad(-10), flank);
        XY middle = _torso.toParent({0, 144});
        double x = Mix(middle.x, -66, Ramp(progress, .25, .87));
        double y = Mix(middle.y, 99 + 3.7 * breath, flank);
        Pose(_torso, x + 144 * sin(turn), y - 144 * cos(turn), turn, 1, 1);
        plant(_arms[0], nearPaw, nearStart, {24, 40}, 25, Rad(62), standing, turn, Ramp(progress, .07, .64));
        plant(_arms[1], farPaw, farStart, {111, 32}, 10, Rad(6), standing, turn, Ramp(progress, 0, .55));
        plant(_head, {}, headStart, {20, 149 + 1.3 * breath}, -12, Rad(-6), standing, turn,
              Ramp(progress, .20, .91));
        double trail = Ramp(progress, .17, .92);
        Pose(_tail, Mix(_tail.x, -124, trail), Mix(_tail.y, 53, trail),
             Mix(_tail.angle, .25 + .018 * sin(2 * M_PI * _cycle), trail), 1, 1);
    }
    void pose(double t, double dt) {
#define Moving(name) (hasMove && strcmp(_move, name) == 0)
#include "../MacPet/PetPose.inc"
#undef Moving
    }
};
