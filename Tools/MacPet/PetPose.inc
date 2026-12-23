// Shared pose evaluation for the AppKit and Win32 rigs. Platform adapters handle
// layer ordering, local transforms, clipping and frame selection.
// Source coordinates are relative to the lower left of the 1060 x 906 stage.
    double age = t - _start, phase = _training && !_reduced ? age : 100;
    double strike = fmod(phase, 2.2);
    BOOL special = _kind == 2, active = phase >= 0 && phase < (special ? 2.2 : 4.4) && _remaining > 0;
    BOOL target = active && _kind == 1;
    double transition = _reduced ? 1 : Ramp(t, _turnTime, _turnTime + .30);
    _blade = _fromBlade * (1 - transition) + (_training ? transition : 0);
    double ready = _blade;
    // Time-warp the rig around the three authored FocusTrainingLoop events.
    double cut = strike <= _hitTime ? .45 + (strike - _hitTime) * .25 / (_hitTime - _slashBegin)
                                    : .45 + (strike - _hitTime) * .25 / (_slashEnd - _hitTime);
    double power = active ? Ramp(cut, .13, .20) * (1 - Ramp(cut, .735, .935)) : 0;
    Stance pose = IdlePose(_reduced ? 0 : _cycle);
    if (_training && !_reduced && !_meditation) {
        // Step into guard between strikes and again before the next set.
        double settle = age < 2.2 ? age - 1.20 : t - (_next - 1.05);
        double weight = Ramp(settle, 0, .19) * (1 - Ramp(settle, .62, .94));
        pose = Blend(pose, GuardPose(settle - .14), .46 * weight);
    }
    double extra = 0;
    if (power > 0) {
        Stance strikePose = SlashPose(cut);
        if (special) {
            // Jump A trails the rear foot. Jump B brings the leading knee
            // forward before the toes reach for the turf again.
            double flight = fmin(1, fmax(0, (cut - .316) / .278));
            extra = 4 * flight * (1 - flight) * 69;
            double tuck = Pulse(cut, .315, .413, .53);
            double reach = Pulse(cut, .43, .513, .594);
            strikePose.backFoot.degrees -= 24 * tuck;
            strikePose.frontFoot.x += 38 * reach;
            strikePose.frontFoot.y += 26 * reach;
            strikePose.band.y -= 14 * Pulse(cut, .235, .29, .357);
        }
        double strength = special || phase >= 2.2 ? 1 : .88;
        pose = Blend(pose, strikePose, power * strength);
        // Vary how much weight the cat commits, not the contact angle.
        pose.blade += (strikePose.blade - pose.blade) * power;
    }
    if (_returning && transition < 1) {
        pose = Blend(_exitPose, pose, transition);
        extra += _exitLift * (1 - transition);
    }
    _currentPose = pose;
    _lift = extra;
    double sit = _training && _meditation && !_reduced ? Ramp(age, 4.5, 5.4) * (1 - Ramp(t, _next - 1, _next)) : 0;
    sit += _fromSit * (1 - transition);
    _lastSit = sit;
    double u = _until - t, idle = t - _lastTouch;
    double nap = _nap;
    double sleeping = Ramp(nap, 0, 1);
    int hasMove = !_wasSleeping && _move;
    double pet = Moving("pet") ? Ramp(1.2 - u, 0, .18) * Ramp(u, 0, .46) : 0;
    double poke = Moving("poke") ? Pulse(1.2 - u, 0, .13, .63) - .2 * Pulse(1.2 - u, .54, .72, 1.18) : 0;
    double angry = Moving("grumpy") ? Pulse(1 - u, 0, .18, 1) : 0;
    // Give each longer action an approach, time to actually perform it,
    // and a shorter return. Drive the accents from the gesture clock.
    double lifeAge = t - _lifeStart;
    double groom = Moving("lick") ? Ramp(lifeAge, .12, .84) * Ramp(u, .14, .79) : 0;
    double stretch = Moving("stretch") ? Ramp(lifeAge, 0, 1.41) * Ramp(u, .1, 1.46) : 0;
    double clean = Moving("clean") ? Ramp(lifeAge, .1, .67) * Ramp(u, .19, .85) : 0;
    double band = Moving("band") ? Ramp(lifeAge, .08, .76) * Ramp(u, .48, 1.27) : 0;
    double greet = Moving("hello") ? Ramp(1.6 - u, 0, .39) * Ramp(u, 0, .52) : 0;
    double bow = Moving("bow") ? Ramp(2 - u, .09, .72) * Ramp(u, 0, .84) : 0;
    double land = Moving("land")
                      ? _dropWeight * (.76 * Pulse(.5 - u, 0, .103, .31) - .13 * Pulse(.5 - u, .26, .35, .50))
                      : 0;
    double wake = Moving("wake") ? Pulse(1.4 - u, .02, .31, 1.32) : 0;
    double look = Moving("look") ? Ramp(1.8 - u, .11, .5) * Ramp(u, .1, .62) : 0;
    double glance = Moving("look") && !_reduced ? Ramp(1.8 - u, 0, .15) * Ramp(u, .44, .6) : 0;
    double tap = _training ? Pulse(t - _effect, 0, .15, .65) : 0;
    double attention = _gaze * (1 - sleeping) * (1 - sit) * (1 - .68 * ready);
    double bedtime = idle - SleepDelay(_resting);
    double yawn = !_training ? Pulse(bedtime, -2.85, -1.61, -.42) : 0;
    double sleepyEyes = !_training ? Ramp(bedtime, -2.3, -.45) : 0;
    if (!_reduced && _rank >= 3 && _resting && idle >= 16 && idle < 20) stretch = Wave(idle, 16, 20);
    double roll = _rank >= 3 && _resting && stretch > 0 ? stretch : 0;
    pet = Release(&_rub, pet, t, .17);
    double nuzzle = _rank > 0 ? pet : 0;
    groom = Release(&_groom, groom, t, .28);
    stretch = Release(&_stretch, stretch, t, .34);
    clean = Release(&_polish, clean, t, .26);
    band = Release(&_adjust, band, t, .32);
    roll = Release(&_roll, roll, t, .44);
    greet = Release(&_greeting, greet, t, .21);
    bow = Release(&_bow, bow, t, .32);
    poke = Release(&_poke, poke, t, .16);
    angry = Release(&_startle, angry, t, .2);
    look = Release(&_look, look, t, .19);
    glance = Release(&_glance, glance, t, .13);
    wake = Release(&_wake, wake, t, .22);
    yawn = Release(&_yawn, yawn, t, .23);
    sleepyEyes = Release(&_heavyLids, sleepyEyes, t, .32);
    land = Release(&_impact, land, t, .19);
    double rest = _reduced ? (_resting ? 1 : 0) : fmax(sit, _restBlend * (1 - bow));
    double breath = _reduced ? 0 : cos(2 * M_PI * _cycle);
    double sway = _reduced ? 0 : _sway;
    double crouch = .62 * _carry + land;
    double shift = pet * (_rank ? 14 : 4) + greet * 8 - poke * 14;
    double tilt =
        .14 * pet * (_lastChoice[ReactPet] ? 1 : -1) - .12 * poke - .12 * look + .14 * stretch - .18 * groom;
    double nod = (_rank >= 4 ? .36 : .18) * bow;
    double blink = Pulse(t, _nextBlink, _nextBlink + .065, _nextBlink + .189) * (1 - power);
    double closed = fmax(fmax(sit, pet), fmax(blink, groom));
    closed = fmax(closed, .29 * angry);
    // Let the slow blink open only partway before the chin reaches the paws.
    double drowsy = Mix(.72 * sleepyEyes, 1, yawn);
    drowsy = Mix(drowsy, 1 - .55 * wake, Ramp(nap, .18, .65));
    closed = fmax(closed, fmax(drowsy, Ramp(roll, .53, .91)));
    tilt += _lastChoice[ReactGrumpy] * angry * .16 + _lastChoice[ReactLand] * land * .11;
    if (_reduced) {
        yawn = nuzzle = groom = stretch = band = clean = poke = angry = pet = greet = bow = wake = land = look = 0;
        shift = tilt = nod = roll = crouch = sleepyEyes = 0;
        closed = _wasSleeping || hasMove || tap ? 1 : 0;
        attention = 0;
    }
    double rubTime = t - _rubStart;
    double rub = .82 * Pulse(rubTime, .09, .38, .72) - .45 * Pulse(rubTime, .47, .86, 1.18);
    double lick =
        groom * (Pulse(lifeAge, .81, 1.02, 1.43) + Pulse(lifeAge, 1.51, 1.75, 2.16) + Pulse(lifeAge, 2.32, 2.6, 3.1));
    double adjust = band * (Pulse(lifeAge, .78, 1.18, 1.62) + .65 * Pulse(lifeAge, 1.84, 2.18, 2.62));
    double wave = greet * (Pulse(t - _waveStart, .34, .54, .72) + .83 * Pulse(t - _waveStart, .78, .96, 1.16));
    double reach = stretch * (1 - roll);
    // Shadow stays on the island. The separation of the soles from the turf
    // sets its size even when the legs tuck at different moments.
    double air = fmin(1, fmax(0, (fmin(pose.backFoot.y, pose.frontFoot.y) - 43 + extra) / 152));
    double shade = 1 - .32 * air;
    Pose(_shadow, CQFeet.x, CQFeet.y, 0, shade + .84 * sleeping, shade + .32 * sleeping);
    _shadow.opacity = 1 - .63 * air;
    // Pivot onto the leading paw, then let the hip and cheek settle onto
    // the turf. Limbs fold in as weight transfers off the rear foot.
    double curl = Ramp(roll, .36, 1);
    Pose(_root, CQFeet.x - roll * 165, CQFeet.y + extra + roll * 90 - 36 * curl, -roll * 1.24, 1 - .16 * roll,
         1 - .16 * roll);
    double bend = 1 - .15 * crouch;
    for (int i = 0; i < 2; i++) {
        Joint foot = i ? pose.frontFoot : pose.backFoot;
        Pose(_legs[i], foot.x, foot.y * bend, Rad(foot.degrees), 1, bend);
    }
    // Solve the belt in island space. Convert the independently keyed head
    // back into local coordinates so taps and sleep still follow the torso.
    double low = rest * 39 + crouch * 28 - 17 * stretch - 10 * greet;
    double body = Rad(pose.belt.degrees), face = Rad(pose.band.degrees);
    double lean = body + .094 * sway - .12 * crouch - nod - .12 * reach;
    double bx = pose.belt.x + 82 * sin(body), by = pose.belt.y - 82 * cos(body);
    Pose(_torso, bx + shift, by - low, lean, 1, 1);
    double wag = Rad(pose.tail) + .24 * sway - angry * (.44 + .26 * sin(15 * (1 - (t - _lastGrumpy)))) -
                 (_lastChoice[ReactTap] ? tap * .46 : 0) - poke * .35 - .22 * nuzzle * rub - .26 * reach;
    if (_reduced) wag = 0;
    Pose(_tail, pose.belt.x - 90 + shift * .44, pose.belt.y - 9 - low * .35 - 45 * sin(body), wag - .24 * rest, 1, 1);
    double dx = pose.band.x + 60 * sin(face) - bx, dy = pose.band.y - 60 * cos(face) - by;
    double hx = cos(body) * dx + sin(body) * dy, hy = cos(body) * dy - sin(body) * dx;
    // A small inhale followed by a sleepy nod. Keep the mask anchored to the face.
    tilt += -.05 * sway + .073 * attention * _focus.y + .085 * yawn - .06 * sleepyEyes;
    hy += 5 * yawn - 7 * sleepyEyes;
    Pose(_head, hx + 10 * curl + 5 * attention * _focus.x + 12 * nuzzle * rub - 8 * look,
         hy - 9 * pet + 21 * nuzzle * rub - 20 * poke - 14 * groom - 10 * lick - 8 * crouch - 6 * adjust,
         face - body + tilt + .12 * nuzzle * rub - .06 * lick, 1, 1);
    double ribbon = Rad(pose.ribbon) + .21 * crouch - .18 * sway - .29 * sleeping;
    Pose(_ribbon, -139, 46, ribbon, 1, 1);
    Pose(_shortRibbon, -133, 33, ribbon * .82 - .065 * breath - .14 * pose.fold, 1, 1);
    double twitch = _reduced ? 0
                             : .27 * Pulse(fmod(t, 9), 0, .105, .43) + .24 * attention * _lastChoice[ReactHover] +
                                   .65 * angry + (!_lastChoice[ReactTap] ? tap * .36 : 0);
    twitch = twitch * (1 - .88 * sleeping) + (_lastChoice[ReactWake] ? .28 : -.22) * wake;
    double droop = .14 * yawn + .14 * sleepyEyes * (1 - sleeping) + .39 * sleeping * (1 - wake);
    double fold = fmax(pose.fold, .43 * angry + .25 * pet + .24 * poke + droop);
    Pose(_ears[0], -71 - 6 * fold, 143 - 25 * fold, twitch + .24 * pet + .06 * fold, 1 + .17 * fold, 1 - .54 * fold);
    Pose(_ears[1], 87, 154 - 20 * fold, -.62 * twitch - .16 * pet, 1, 1 - .41 * fold);
    BOOL tired = _reduced ? _wasSleeping : (drowsy > 0 || wake > 0);
    for (int i = 0; i < 2; i++) {
        double h = tired ? 1 : 1 - .94 * closed;
        EyeClosure(i, tired ? closed : 0);
        _lids[i].opacity = tired ? Ramp(closed, .89, .98) : Ramp(closed, .53, .85);
        Pose(_lids[i], i ? 127 : 8, -6, 0, i ? .7 : 1, tired ? -.75 : 1);
        _eyes[i].opacity = 1 - (tired ? Ramp(closed, .93, .99) : Ramp(closed, .5, .83));
        Pose(_eyes[i], i ? 128 : 8, -1, angry * (i ? -.21 : .21), 1, h);
        double pupil = 1 - .45 * fold;
        Pose(_pupils[i], (i ? 45 : 71) + attention * (9 * _focus.x - 4) - glance * 22 - 10 * angry,
             46 + attention * 10 * _focus.y - 3 * ready, 0, pupil, pupil);
    }
    _tongue.opacity = lick;
    _mouth.opacity = groom;
    Pose(_tongue, 55, -58 - 19 * lick, -.2, 1, 1);
    Pose(_mouth, 66, -51, 0, 1, 1);
    Pose(_mask, 3, -54 - 59 * groom, 0, 1, 1);
    double paw = (_rank >= 4 ? bow * 1.03 : 0) + stretch * 1.54 + groom * 1.43 + lick * .13 + band * 1.93 -
                 .18 * adjust + clean * 1.42 + (_rank >= 2 ? greet * 1.76 + wave * .43 : 0);
    double lift = fmax(groom, band);
    double wipe = clean * (Pulse(lifeAge, .7, 1.32, 1.86) + Pulse(lifeAge, 1.9, 2.57, 3.12));
    Pose(_arms[0], -87 + 41 * lift + clean * 129 + wipe * 18 - 20 * adjust + 17 * reach,
         153 + 43 * groom + 116 * band + clean * 26 + wipe * 48 + 21 * greet + 22 * reach,
         Rad(pose.paw) + paw + (_lastChoice[ReactPoke] ? .54 : 0) * poke + land * .5 + groom * .69 + band * 1.0 +
             wipe * .3 + .19 * sway,
         1, 1);
    _sleepMark.opacity = Ramp(nap, .75, 1) * (1 - wake) * (.83 + .13 * breath);
    Pose(_sleepMark, 701, 498 + breath * 8, .14, 1, 1);
    _glint.opacity = clean * wipe;
    PositionGlint(83 + 29 * wipe, 146 + 61 * wipe);
    double affection = fmax(pet, tap);
    double drift = Ramp(_training ? t - _effect : rubTime, 0, _training ? .65 : 1.2);
    _heart.opacity = _reduced ? 0 : affection;
    Pose(_heart, 218 - 18 * drift, 638 + 85 * drift, -.22 + .12 * drift, .6 + .48 * affection, .6 + .48 * affection);
    BOOL stow = _resting || Moving("bow") || (!_training && !_reduced && bedtime > -1.05) || nap > .08 ||
                fmax(rest, fmax(fmax(stretch, groom), band)) > .08;
    double destination = stow ? 1 : 0;
    _sheathe = _reduced ? destination : _sheathe + fmax(-dt * 4, fmin(dt * 4, destination - _sheathe));
    _sword.opacity = _grip.opacity = 1 - Ramp(_sheathe, 0, 1);
    _sword.hidden = _grip.hidden = _sheathe >= 1;
    // The painted fist is 68 px forward and 48 px below its shoulder socket.
    // Rotate that same offset for both the grip and blade. Keep blade length fixed.
    double arm = Rad(pose.wrist) + land * .21 + .17 * sway + reach * .91 - .27 * crouch + clean * .14;
    double draw = Ramp(pose.blade, 88, 166);
    double retract = Ramp(pose.band.x, 12, 84) * (1 - Ramp(pose.band.y, 311, 392));
    double shoulder = 67 - 62 * draw - 60 * retract - 26 * clean - 62 * roll - 13 * curl;
    double shoulderHeight = 148 + 27 * draw + 12 * retract;
    double x = shoulder + 68 * cos(arm) + 48 * sin(arm), y = shoulderHeight + 68 * sin(arm) - 48 * cos(arm);
    double a = Rad(pose.blade - 64) - body + clean * .29 - _sheathe * .85 + .05 * sway - .42 * crouch;
    Pose(_arms[1], shoulder, shoulderHeight, arm, 1, 1);
    Pose(_sword, x, y, a, 1, 1);
    Pose(_grip, x, y, a, 1, 1);
    // Change depth while the paw is clear of the face in either direction.
    if (_pawsTucked != (nap > .17)) SetPawDepth(nap > .17);
    if (nap > 0) Settle(nap, breath, lean);
    SlashLight(cut, active, extra);
    // The original acorn track shares the contact key at 0.45 seconds.
    _targetShade.hidden = _acorn.hidden = !target;
    if (target) {
        SelectAcorn(phase);
        double since = strike - _hitTime;
        double recoil = Ramp(since, 0, .09) * (1 - Ramp(since, .155, .45)) - .12 * Pulse(since, .435, .53, .68);
        double bounce = Pulse(since, 0, .158, .405) + .16 * Pulse(since, .405, .475, .59);
        double squash = Pulse(since, 0, .038, .097) - .42 * Pulse(since, .088, .143, .26);
        Pose(_acorn, 888 + recoil * 65, 449 + bounce * 47 + breath * 4, -.24 * recoil, 1 - .09 * squash,
             1 + .064 * squash);
        _acorn.opacity = Ramp(phase, 0, .2) * (1 - Ramp(phase, 4, 4.4));
        Pose(_targetShade, 888 + recoil * 15, 334, 0, 1 - .19 * bounce, 1 - .19 * bounce);
        _targetShade.opacity = _acorn.opacity * (1 - .43 * bounce);
        double flash = Ramp(since, -.016, 0) * (1 - Ramp(since, .018, .17));
        double size = .78 - .38 * Ramp(since, 0, .17);
        Pose(_spark, 860 + 23 * recoil, 418 + 19 * bounce, -.21 + .55 * recoil, size, size);
        _spark.opacity = flash;
    } else {
        _spark.opacity = 0;
    }
