// Standalone macOS visual and timing regression harness. Loads the built bundle,
// uses only private test clocks, and never opens a player save.
#import "PetMenu.h"

@interface GestureProbe : NSObject
@property int taps, drags, drops;
@end
@implementation GestureProbe
- (void)beginDrag:(NSPoint)point {
    _drags++;
}
- (void)dragTo:(NSPoint)point {
}
- (void)finishDrag {
    _drops++;
}
- (void)tap:(NSPoint)point {
    _taps++;
}
@end

static void Check(BOOL value, NSString *message) {
    if (!value) {
        NSLog(@"FAIL %@", message);
        exit(2);
    }
}
static void Capture(CALayer *root, NSString *path) {
    NSBitmapImageRep *b = [[NSBitmapImageRep alloc] initWithBitmapDataPlanes:nil
                                                                  pixelsWide:root.bounds.size.width
                                                                  pixelsHigh:root.bounds.size.height
                                                               bitsPerSample:8
                                                             samplesPerPixel:4
                                                                    hasAlpha:YES
                                                                    isPlanar:NO
                                                              colorSpaceName:NSDeviceRGBColorSpace
                                                                 bytesPerRow:0
                                                                bitsPerPixel:0];
    CGContextRef ctx = [NSGraphicsContext graphicsContextWithBitmapImageRep:b].CGContext;
    CGColorSpaceRef space = CGColorSpaceCreateDeviceRGB();
    CGFloat colors[] = {.89, .95, .95, 1, .68, .84, .96, 1};
    CGGradientRef g = CGGradientCreateWithColorComponents(space, colors, NULL, 2);
    CGContextDrawLinearGradient(ctx, g, CGPointZero, CGPointMake(0, root.bounds.size.height), 0);
    CGGradientRelease(g);
    CGColorSpaceRelease(space);
    [root renderInContext:ctx];
    Check([[b representationUsingType:NSBitmapImageFileTypePNG properties:@{}] writeToFile:path atomically:YES],
          path);
}
static void Menu(CQPetMenu *view, NSString *file) {
    NSBitmapImageRep *rep = [view bitmapImageRepForCachingDisplayInRect:view.bounds];
    [view cacheDisplayInRect:view.bounds toBitmapImageRep:rep];
    Check([[rep representationUsingType:NSBitmapImageFileTypePNG properties:@{}] writeToFile:file atomically:YES],
          file);
}
static double Number(id art, NSString *key) { return [[art valueForKey:key] doubleValue]; }

static void VerifyCoveredFace(CQPetArt *art, CGPoint fitted) {
    CALayer *mask = [art valueForKey:@"mask"], *mouth = [art valueForKey:@"mouth"];
    CALayer *tongue = [art valueForKey:@"tongue"];
    Check(mask.superlayer == [art valueForKey:@"head"] && !mask.hidden && mask.opacity == 1 &&
              CGPointEqualToPoint(mask.position, fitted) && mouth.opacity == 0 && tongue.opacity == 0,
          @"sleep uncovered the face");
}

static void VerifySleep(CQPetArt *art, double t) {
    CALayer *body = [art valueForKey:@"torso"], *head = [art valueForKey:@"head"];
    CALayer *root = [art valueForKey:@"root"], *blade = [art valueForKey:@"sword"];
    CALayer *mask = [art valueForKey:@"mask"];
    CALayer *paw = body.sublayers.lastObject, *far = body.sublayers.firstObject;
    // Real touch, pickup and training events, with only the idle wait skipped.
    for (int run = 0; run < 6; run++) {
        BOOL rest = run % 2, reduced = run == 5;
        [art placeFeet:CGPointMake(480, 158) scale:(double[]){.36, .5, .68}[run / 2] facingLeft:rest];
        [art animateTraining:NO reduced:reduced];
        art.resting = rest;
        [art step:t hover:NO];
        [art setValue:@(t) forKey:@"lastTouch"];
        double start = t + (rest ? 45 : 300);
        CGPoint fixed = art.popupAnchor, fitted = mask.position;
        double bottom = INFINITY, top = -INFINITY, low = INFINITY, high = -INFINITY;
        int last = run == 2 ? 51 : 366;
        CGPoint prev = CGPointZero;
        for (int frame = -204; frame <= last; frame++) {
            [art step:start + frame / 60. hover:NO];
            Check(CGPointEqualToPoint(fixed, art.popupAnchor), @"sleep shifted island");
            VerifyCoveredFace(art, fitted);
            if (frame < 0) Check(Number(art, @"nap") == 0, @"fell asleep early");
            if (frame == -15 && !reduced) Check(blade.hidden, @"blade still drawn before lying down");
            CGPoint face = [root convertPoint:CGPointZero fromLayer:head];
            if (!reduced && frame > 0) Check(hypot(face.x - prev.x, face.y - prev.y) < 8, @"sleep transition jumped");
            prev = face;
            if (frame < 120) continue;
            CGPoint p = [root convertPoint:CGPointMake(42, 45) fromLayer:paw];
            CGPoint q = [root convertPoint:CGPointMake(92, 32) fromLayer:far];
            Check(fabs(p.y - 40) < 1 && fabs(q.y - 32) < 1 && p.x < q.x, @"forepaws moved during sleep");
            Check(face.y > 145 && face.y < 154 && face.x > 10 && face.x < 30, @"chin off paws");
            Check(blade.hidden && body.sublayers.lastObject == head, @"sleeping face obstructed");
            double back = [root convertPoint:CGPointMake(0, 144) fromLayer:body].y;
            bottom = fmin(bottom, back);
            top = fmax(top, back);
            low = fmin(low, face.y);
            high = fmax(high, face.y);
        }
        if (reduced)
            Check(top == bottom && high == low, @"reduced motion sleep changed");
        else if (run != 2)
            Check(top - bottom > 6 && top - bottom < 9 && high - low < 3, @"sleep breathing amplitude");
        t = start + last / 60.;
        if (run == 3)
            art.dragging = YES;
        else if (run == 4)
            [art animateTraining:YES reduced:NO];
        else {
            CGPoint point = [art.stage.superlayer convertPoint:CGPointMake(0, 20) fromLayer:head];
            Check([art touch:point] && [[art valueForKey:@"move"] isEqual:@"wake"], @"sleep tap missed");
        }
        for (int frame = 1; frame <= 100; frame++) {
            if (run == 3 && frame == 40) {
                art.dragging = NO;
                [art land];
            }
            [art step:t + frame / 60. hover:NO];
            VerifyCoveredFace(art, fitted);
            if (frame == 1 && !reduced) {
                CGPoint face = [root convertPoint:CGPointZero fromLayer:head];
                Check(hypot(face.x - prev.x, face.y - prev.y) < 9, @"wake snapped upright");
            }
            if (run == 4 && frame == 45)
                Check(Number(art, @"nap") == 0 && blade.opacity > .99, @"started training while curled up");
        }
        Check(Number(art, @"nap") == 0 && body.sublayers.lastObject == paw, @"wake did not restore pose");
        t += 2;
    }
    puts("PASS masked sleep, grounded paws, breathing, interrupted nap, drag, training and reduced motion");
}

static void VerifyIdle(CQPetArt *art, double t) {
    CALayer *head = [art valueForKey:@"head"];
    [art animateTraining:NO reduced:NO];
    [art step:t hover:NO];
    [art setValue:@0 forKey:@"cycle"];
    double high = -INFINITY, low = INFINITY;
    for (int k = 0; k <= 60; k++) {
        [art step:t + k / 60. hover:NO];
        CGPoint band = [art.stage convertPoint:CGPointMake(0, 60) fromLayer:head];
        high = fmax(high, band.y);
        low = fmin(low, band.y);
        Check(band.y > CQFeet.y + 336 && band.y < CQFeet.y + 353, @"bad opening pose");
        if (k == 60) Check(fabs(band.y - (CQFeet.y + 350)) < .05, @"idle cycle seam");
    }
    Check(fabs(high - low - 11) < .1, @"idle amplitude");
    puts("PASS first frame, idle range and one-second loop");
}

static void VerifyCadence(CQPetArt *art, double t) {
    // Sample the same first stroke at different rates. Compare only shared
    // timestamps, including the frames on either side of the contact.
    CALayer *sword = [art valueForKey:@"sword"], *head = [art valueForKey:@"head"];
    CGPoint tips[31], bands[31];
    for (int rate = 1; rate <= 4; rate *= 2) {
        t += 2;
        [art animateTraining:YES reduced:NO];
        [art step:t hover:NO];
        [art setValue:@0 forKey:@"cycle"];
        for (int i = 0; i <= rate * 30; ++i) {
            [art step:t + (double)i / (rate * 30) hover:NO];
            if (i % rate) continue;
            CGPoint tip = [art.stage convertPoint:CGPointMake(182, 363) fromLayer:sword];
            CGPoint band = [art.stage convertPoint:CGPointMake(0, 60) fromLayer:head];
            int j = i / rate;
            if (rate == 1) {
                tips[j] = tip;
                bands[j] = band;
            } else {
                Check(hypot(tips[j].x - tip.x, tips[j].y - tip.y) < .05, @"blade speed changed with refresh rate");
                Check(hypot(bands[j].x - band.x, bands[j].y - band.y) < .05, @"jump speed changed with refresh rate");
            }
        }
    }
    puts("PASS matching stroke at 30, 60 and 120 samples per second");
}

static void VerifyLanding(CQPetArt *art, double t) {
    CALayer *sword = [art valueForKey:@"sword"], *head = [art valueForKey:@"head"];
    [art animateTraining:NO reduced:NO];
    for (int i = 0; i < 4; i++) {
        t += 4;
        [art step:t hover:NO];
        art.dragging = YES;
        for (int f = 1; f <= 36; f++)
            [art step:t + f / 60. hover:NO];
        art.dragging = NO;
        [art land];
        t += .6;
        for (int f = 1; f <= 4 + 2 * i; f++)
            [art step:t + f / 60. hover:NO];
        t += (4 + 2 * i) / 60.;
        CGPoint before = [art.stage convertPoint:CGPointMake(182, 363) fromLayer:sword];
        CGPoint band = [art.stage convertPoint:CGPointMake(0, 60) fromLayer:head];
        if (i % 2) {
            Check([art touch:[art.stage.superlayer convertPoint:band fromLayer:art.stage]], @"tap on landing");
            Check([[art valueForKey:@"move"] isEqual:@"pet"], @"lost landing gesture");
        } else {
            art.dragging = YES;
        }
        [art step:t + 1. / 60 hover:NO];
        CGPoint after = [art.stage convertPoint:CGPointMake(182, 363) fromLayer:sword];
        CGPoint next = [art.stage convertPoint:CGPointMake(0, 60) fromLayer:head];
        Check(hypot(before.x - after.x, before.y - after.y) < 32, @"blade popped on landing");
        Check(hypot(band.x - next.x, band.y - next.y) < 9, @"head popped on landing");
        art.dragging = NO;
        for (int f = 2; f <= 90; f++)
            [art step:t + f / 60. hover:NO];
    }
    puts("PASS tap or pickup during landing");
}

static void VerifyMotion(CQPetArt *art, double t) {
    CALayer *feet = [art valueForKey:@"root"], *sword = [art valueForKey:@"sword"];
    CALayer *spark = [art valueForKey:@"spark"], *shadow = [art valueForKey:@"targetShade"];
    CALayer *acorn = [art valueForKey:@"acorn"];
    CALayer *head = [art valueForKey:@"head"];
    CALayer *lead = nil;
    for (CALayer *part in feet.sublayers)
        if ([part.name isEqual:@"Lead foot"]) lead = part;
    Check(lead != nil, @"missing support foot");
    [art animateTraining:YES reduced:NO];
    [art step:t hover:NO];
    t = Number(art, @"next");
    [art step:t hover:NO];
    Check(Number(art, @"kind") == 1, @"expected target practice");
    CGPoint last = CGPointZero, lastBand = CGPointZero;
    for (int i = 0; i <= 270; i++) {
        [art step:t + i / 60. hover:NO];
        CGPoint tip = [art.stage convertPoint:CGPointMake(182, 363) fromLayer:sword];
        CGPoint band = [art.stage convertPoint:CGPointMake(0, 60) fromLayer:head];
        CGPoint hand = [art.stage convertPoint:sword.position fromLayer:sword.superlayer];
        double dx = tip.x - hand.x, dy = tip.y - hand.y;
        Check(CGPointEqualToPoint(feet.position, CQFeet), @"moving island origin");
        Check(fabs(hypot(dx, dy) - 345.7) < 1, @"blade length changed");
        Check(CGRectContainsPoint(art.stage.bounds, tip), @"blade clipped");
        int frame = i % 132;
        if (i) {
            BOOL rapid = (frame >= 12 && frame <= 29);
            Check(hypot(tip.x - last.x, tip.y - last.y) < (rapid ? 224 : 85), @"blade discontinuity");
            Check(hypot(band.x - lastBand.x, band.y - lastBand.y) < 57, @"head snapped");
        }
        if (i == 18 || i == 150) {
            Check(band.x < CQFeet.x - 130 && band.y < CQFeet.y + 290, @"missing wind-up");
            Check(lead.position.y == 43, @"support foot drifted");
        }
        if (frame >= 33 && frame < 43)
            Check(hypot(tip.x - acorn.position.x, tip.y - acorn.position.y) > 108, @"second contact on recovery");
        last = tip;
        lastBand = band;
        if (i == 27 || i == 159) {
            double miss = fabs((spark.position.x - hand.x) * dy - (spark.position.y - hand.y) * dx) / hypot(dx, dy);
            Check(spark.opacity > .95 && miss < 36, @"blade missed contact");
            Check(lead.position.y > 115 && band.y > CQFeet.y + 410, @"missing airborne cut");
            Check(hypot(tip.x - acorn.position.x, tip.y - acorn.position.y) < 40, @"contact timing");
        }
        if (i == 32 || i == 164) {
            Check(acorn.position.x > 933 && !shadow.hidden && shadow.affineTransform.b == 0, @"target recoil");
        }
    }
    t = Number(art, @"next");
    [art step:t hover:NO];
    [art setValue:@2 forKey:@"kind"];
    [art step:t + .45 hover:NO];
    CGPoint jump = [art.stage convertPoint:CGPointMake(0, 60) fromLayer:head];
    Check(jump.y > CQFeet.y + 486 && jump.y < CQCanvas.height - 150, @"jump height");
    [art step:t + .8 hover:NO];
    Check(CGPointEqualToPoint(feet.position, CQFeet), @"jump landing");
    art.rank = 4;
    art.resting = YES;
    [art animateTraining:NO reduced:NO];
    [art step:t + 1 hover:NO];
    [art step:t + 19 hover:NO];
    Check(feet.position.x < CQFeet.x - 150, @"rest roll");
    art.dragging = YES;
    [art step:t + 19.017 hover:NO];
    Check(feet.position.x < CQFeet.x - 145, @"interrupted roll snapped upright");
    art.dragging = NO;
    [art land];
    [art step:t + 19.55 hover:NO];
    Check(CGPointEqualToPoint(feet.position, CQFeet), @"roll recovery");
    art.resting = NO;
    art.rank = 0;
    puts("PASS stance, blade path, both contacts, recoil, leap and interrupted roll");
}

int main(int argc, char **argv) {
    @autoreleasepool {
        if (argc < 2) return 1;
        [NSApplication sharedApplication];
        NSBundle *bundle = [NSBundle bundleWithPath:@(argv[1])];
        Check([bundle load], @"bundle");
        // Exercise real AppKit event handling without moving a user's pointer.
        GestureProbe *probe = [GestureProbe new];
        NSWindow *input = [[NSWindow alloc] initWithContentRect:NSMakeRect(0, 0, 220, 220)
                                                      styleMask:NSWindowStyleMaskBorderless
                                                        backing:NSBackingStoreBuffered
                                                          defer:NO];
        NSView *view = [[[bundle classNamed:@"CQSpriteView"] alloc] initWithFrame:input.contentView.bounds];
        [view setValue:probe forKey:@"owner"];
        input.contentView = view;
        for (int i = 0; i < 21; i++) {
            NSEventType kinds[] = {NSEventTypeLeftMouseDown, NSEventTypeLeftMouseDragged, NSEventTypeLeftMouseUp};
            for (int j = 0; j < 3; j++) {
                NSEvent *e = [NSEvent mouseEventWithType:kinds[j]
                                                location:NSMakePoint(50 + (j ? (i ? 12 : 2) : 0), 60)
                                           modifierFlags:0
                                               timestamp:0
                                            windowNumber:input.windowNumber
                                                 context:nil
                                             eventNumber:0
                                              clickCount:1
                                                pressure:1];
                if (j == 0)
                    [view mouseDown:e];
                else if (j == 1)
                    [view mouseDragged:e];
                else
                    [view mouseUp:e];
            }
        }
        Check(probe.taps == 1 && probe.drags == 20 && probe.drops == 20, @"click vs drag");
        puts("PASS 20 drags and one click");
        CQPetArt *a = [[[bundle classNamed:@"CQPetArt"] alloc] init];
        Check(a != nil, @"rig");
        CALayer *root = [CALayer layer];
        root.bounds = CGRectMake(0, 0, 960, 640);
        [root addSublayer:a.stage];
        [CATransaction begin];
        [CATransaction setDisableActions:YES];
        double t = CACurrentMediaTime();
        VerifyIdle(a, t);
        VerifyCadence(a, t + 2);
        VerifyLanding(a, t + 12);
        VerifySleep(a, t + 32);
        t = Number(a, @"now");
        for (int i = 0; i < 3; i++)
            for (int left = 0; left < 2; left++) {
                double scale = (double[]){.36, .5, .68}[i];
                [a placeFeet:CGPointMake(480, 158) scale:scale facingLeft:left];
                CGPoint fixed = a.popupAnchor;
                for (int state = 0; state < 3; state++) {
                    t += 40;
                    [a animateTraining:state == 1 reduced:NO];
                    a.resting = state == 2;
                    [a step:t hover:NO];
                    if (state == 1) {
                        t = Number(a, @"next");
                        [a step:t hover:NO];
                        t += 2.73;
                    } else
                        for (int step = 0; step < 30; step++) {
                            t += .1;
                            [a step:t hover:NO];
                        }
                    [a step:t hover:NO];
                    Check(CGPointEqualToPoint(fixed, a.popupAnchor), @"clock moved");
                    Check([a contains:CGPointMake(480, 158 + scale * 288)], @"cat miss");
                    Check(![a contains:CGPointMake(480 + (left ? -1 : 1) * 490 * scale, 158 - 88 * scale)],
                          @"former wing");
                    NSString *name = [NSString stringWithFormat:@"%@-%@-%@.png", @[ @"S", @"M", @"L" ][i],
                                                                left ? @"left" : @"right",
                                                                @[ @"idle", @"training", @"rest" ][state]];
                    Capture(root, name);
                }
            }
        [a placeFeet:CGPointMake(345, 145) scale:.64 facingLeft:NO];
        a.resting = NO;
        VerifyMotion(a, t + 5);
        t += 90;
        [a animateTraining:YES reduced:NO];
        t += 20;
        int kinds[3] = {0};
        int meditation = 0;
        for (int i = 0; i < 120; i++) {
            [a step:t hover:NO];
            double delta = Number(a, @"next") - t;
            Check(delta >= 12 && delta <= 22, @"group interval");
            kinds[(int)Number(a, @"kind")]++;
            meditation += Number(a, @"meditation");
            // The first set may include a transition out of sleep or rest.
            double start = Number(a, @"start");
            Check(start == t || (i == 0 && fabs(start - t - .42) < .0001), @"unexpected wind-up delay");
            [a step:start + .42 hover:NO];
            Check([a touch:CGPointMake(345, 354)], @"mid-swing tap");
            [a step:start + .45 hover:NO];
            Check(Number(a, @"start") == start, @"gesture restarted attack");
            t += delta;
        }
        Check(kinds[0] && kinds[1] && kinds[2] && meditation, @"missing action");
        printf("120 groups: sword %d, acorn %d, special %d, meditation breaks %d\n", kinds[0], kinds[1], kinds[2],
               meditation);
        [a animateTraining:NO reduced:NO];
        t += 10;
        for (int i = 0; i < 2; i++) {
            [a step:t hover:NO];
            Check([a touch:CGPointMake(345, 339)], @"head");
            Check([[a valueForKey:@"move"] isEqual:@"pet"], @"head classified as body");
            CALayer *head = [a valueForKey:@"head"];
            [a step:t + .28 hover:NO];
            double tilt = head.affineTransform.b;
            t += 3;
            [a step:t hover:NO];
            Check([a touch:CGPointMake(345, 339)], @"second head tap");
            [a step:t + .15 hover:NO];
            [a touch:CGPointMake(345, 339)];
            [a step:t + .28 hover:NO];
            Check(fabs(tilt - head.affineTransform.b) > .2, @"same head reaction");
            [a touch:CGPointMake(345, 339)];
            Check([[a valueForKey:@"move"] isEqual:@"grumpy"], @"rapid click");
            t += 17;
            [a step:t hover:NO];
            [a touch:CGPointMake(345, 214)];
            Check([[a valueForKey:@"move"] isEqual:@"poke"], @"body");
            t += 7;
        }
        for (int i = 0; i < 600; i++) {
            t += 1;
            [a step:t hover:NO];
        }
        Check(Number(a, @"nap") > .99, @"sleep after 10 idle minutes");
        Capture(root, @"sleep.png");
        [a touch:CGPointMake(345, 267)];
        Check([[a valueForKey:@"move"] isEqual:@"wake"], @"wake");
        [a animateTraining:YES reduced:YES];
        [a step:t hover:NO];
        Capture(root, @"still1.png");
        [a step:t + 10 hover:NO];
        Capture(root, @"still2.png");
        Check([[NSData dataWithContentsOfFile:@"still1.png"] isEqual:[NSData dataWithContentsOfFile:@"still2.png"]],
              @"reduced motion changed");
        CQPetMenu *menu = [[[bundle classNamed:@"CQPetMenu"] alloc] initWithFrame:NSMakeRect(0, 0, 214, 236)];
        menu.art = a;
        NSWindow *window = [[NSWindow alloc] initWithContentRect:menu.bounds
                                                       styleMask:NSWindowStyleMaskBorderless
                                                         backing:NSBackingStoreBuffered
                                                           defer:NO];
        window.contentView = menu;
        [menu showActions:CQStart size:1 alwaysShowTimer:YES confirm:NO];
        Menu(menu, @"menu.png");
        for (int i = 0; i < 5; i++) {
            a.rank = i;
            [menu showProfile];
            Menu(menu, [NSString stringWithFormat:@"profile-%d.png", i]);
        }
        if (argc > 2)
            for (int scene = 0; scene < 4; scene++) {
                t += 50;
                [a animateTraining:scene != 1 reduced:NO];
                a.resting = NO;
                [a step:t hover:NO];
                if (scene == 0) {
                    t = Number(a, @"next");
                    [a step:t hover:NO];
                }
                if (scene == 2) {
                    for (int j = 0; j < 2; j++) {
                        t = Number(a, @"next");
                        [a step:t hover:NO];
                    }
                    t += 4;
                }
                if (scene == 3) {
                    t = Number(a, @"next");
                    [a step:t hover:NO];
                    [a setValue:@2 forKey:@"kind"];
                }
                for (int f = 0; f < (scene == 3 ? 150 : 300); f++)
                    @autoreleasepool {
                        double x = f / 60.;
                        if (scene == 1) {
                            a.dragging = f >= 108 && f < 198;
                            if (a.dragging) [a carryBy:4.19 * cos((x - 1.8) * M_PI / 1.5)];
                            [a placeFeet:CGPointMake(345 + (a.dragging ? 120 * sin((x - 1.8) * M_PI / 1.5) : 0),
                                                     145 + (a.dragging ? 45 * sin((x - 1.8) * M_PI / 1.5) : 0))
                                     scale:.64
                                facingLeft:NO];
                            if (f == 198) [a land];
                        }
                        if (scene == 2 && f == 156) {
                            [a animateTraining:NO reduced:NO];
                            a.resting = YES;
                            [a celebrate];
                        }
                        [a step:t + x hover:NO];
                        if (scene < 2 && f == 20) Check([a touch:CGPointMake(345, 354)], @"interaction");
                        Capture(root, [NSString stringWithFormat:@"clip-%d-%03d.png", scene, f]);
                    }
                t += 5;
            }
        [CATransaction commit];
        puts("PASS");
    }
}
