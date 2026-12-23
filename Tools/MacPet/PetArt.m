#import "PetArt.h"
#import "PetMotion.h"
#import <CoreText/CoreText.h>

static const uint8_t HitAlpha = 16;

static NSFont *LoadFont(NSData *data) {
    CGDataProviderRef provider = CGDataProviderCreateWithCFData((__bridge CFDataRef)data);
    CGFontRef font = CGFontCreateWithDataProvider(provider);
    CGDataProviderRelease(provider);
    if (!font) return nil;
    NSFont *result = CFBridgingRelease(CTFontCreateWithGraphicsFont(font, 16, NULL, NULL));
    CGFontRelease(font);
    return result;
}

static NSImage *Slice(NSData *data, CGFloat scale, NSEdgeInsets border, NSColor *tint) {
    NSImage *source = [[NSImage alloc] initWithData:data];
    if (!source) return nil;
    // Keep all nine-slice boundaries on integral points at both 1x and 2x.
    NSSize size = NSMakeSize(ceil(source.size.width / scale), ceil(source.size.height / scale));
    NSImage *image = [NSImage imageWithSize:size
                                    flipped:NO
                             drawingHandler:^BOOL(NSRect rect) {
                                 [source drawInRect:rect
                                           fromRect:NSZeroRect
                                          operation:NSCompositingOperationSourceOver
                                           fraction:1
                                     respectFlipped:YES
                                              hints:nil];
                                 if (tint) {
                                     [tint setFill];
                                     NSRectFillUsingOperation(rect, NSCompositingOperationMultiply);
                                     [source drawInRect:rect
                                               fromRect:NSZeroRect
                                              operation:NSCompositingOperationDestinationIn
                                               fraction:1
                                         respectFlipped:YES
                                                  hints:nil];
                                 }
                                 return YES;
                             }];
    image.capInsets = NSEdgeInsetsMake(floor(border.top / scale), floor(border.left / scale),
                                       floor(border.bottom / scale), floor(border.right / scale));
    image.resizingMode = NSImageResizingModeStretch;
    return image;
}

static CALayer *Sprite(CALayer *parent, CGRect frame) {
    CALayer *layer = [CALayer layer];
    layer.frame = frame;
    [parent addSublayer:layer];
    return layer;
}

// Ignore transparent margins when centering the menu over the island.
static CGRect PaintedSpan(CALayer *tile, NSData *pixels) {
    CGImageRef image = (__bridge CGImageRef)tile.contents;
    size_t width = CGImageGetWidth(image), height = CGImageGetHeight(image);
    size_t left = width, right = 0;
    const uint8_t *bgra = pixels.bytes;
    for (size_t y = 0; y < height; ++y) {
        const uint8_t *row = bgra + y * width * 4;
        for (size_t x = 0; x < width; ++x) {
            if (row[4 * x + 3] < HitAlpha) continue;
            left = MIN(left, x);
            right = MAX(right, x + 1);
        }
    }
    CGRect span = tile.frame;
    if (right > left) {
        CGFloat scale = span.size.width / width;
        span.origin.x += left * scale;
        span.size.width = (right - left) * scale;
    }
    return span;
}

static CAShapeLayer *Spark(CALayer *parent) {
    // Four tapered rays with a warm rim around a bright centre. A shape layer
    // keeps the small highlight readable against both the blade and the acorn.
    CAShapeLayer *light = [CAShapeLayer layer];
    light.bounds = CGRectMake(-60, -74, 120, 148);
    light.position = CGPointMake(957, 405);
    CGMutablePathRef star = CGPathCreateMutable();
    CGPathMoveToPoint(star, NULL, 0, 70);
    CGPathAddQuadCurveToPoint(star, NULL, 8, 10, 56, 0);
    CGPathAddQuadCurveToPoint(star, NULL, 8, -10, 0, -70);
    CGPathAddQuadCurveToPoint(star, NULL, -8, -10, -56, 0);
    CGPathAddQuadCurveToPoint(star, NULL, -8, 10, 0, 70);
    CGPathCloseSubpath(star);
    light.path = star;
    light.shadowPath = star;
    CGPathRelease(star);
    light.lineJoin = kCALineJoinRound;
    light.lineWidth = 9;
    light.strokeColor = [NSColor colorWithSRGBRed:1 green:.66 blue:.04 alpha:1].CGColor;
    light.fillColor = [NSColor colorWithSRGBRed:1 green:1 blue:.79 alpha:1].CGColor;
    light.shadowColor = light.strokeColor;
    light.shadowOpacity = .95;
    light.shadowRadius = 12;
    light.shadowOffset = CGSizeZero;
    light.opacity = 0;
    [parent addSublayer:light];
    return light;
}

@implementation CQPetArt {
    NSMutableArray *_frames;
    NSMutableArray<NSData *> *_pixels;
    NSDictionary *_parts, *_reaction;
    NSMutableArray<CALayer *> *_sprites;
    CALayer *_island, *_spark, *_acorn, *_torso, *_head, *_root, *_sword, *_shadow, *_targetShade;
    CALayer *_tail, *_ears[2], *_eyes[2], *_pupils[2], *_legs[2], *_arms[2], *_mask, *_mouth, *_ribbon, *_grip;
    CAShapeLayer *_heart, *_lids[2], *_apertures[2], *_tongue;
    double _lastFrame, _gaze, _turnTime, _nap, _meditation;
    CGPoint _pointer, _focus;
    double _carry, _carrySpeed, _sway, _swaySpeed, _travel, _dropWeight;
    Stance _currentPose, _exitPose;
    double _lift, _exitLift, _cycle, _period, _slashBegin, _slashEnd, _targetPeriod;
    CALayer *_shortRibbon, *_swipe[4];
    BOOL _returning;
    double _lastSit, _fromSit;
    Gesture _rub, _groom, _stretch, _polish, _adjust, _roll, _greeting, _bow;
    Gesture _poke, _glance, _look, _startle, _wake, _yawn, _heavyLids, _impact;
    int _lastLife, _lastGroup;
    BOOL _wasResting, _wasSleeping, _pawsTucked;
    CGRect _baseSpan;
    double _lastGrumpy, _rubStart, _lifeStart, _waveStart, _tapStart, _lastGaze, _nextBlink;
    double _blade, _fromBlade, _sheathe, _restBlend;
    BOOL _pendingBow;
    CAShapeLayer *_glint;
    CATextLayer *_sleepMark;
    double _hitTime, _now, _start, _next, _life, _small, _lastTouch, _hoverAt, _effect, _lastTap, _special, _born;
    int _group, _kind, _clicks, _lastChoice[ReactionCount];
    BOOL _training, _reduced, _hover, _awake;
    NSString *_move;
    double _until;
    NSFont *_bold, *_regular;
}

- (instancetype)init {
    if (!(self = [super init])) return nil;
    NSURL *url = [[NSBundle bundleForClass:self.class] URLForResource:@"Pet" withExtension:@"plist"];
    NSDictionary *pack = url ? [NSDictionary dictionaryWithContentsOfURL:url error:nil] : nil;
    if (!pack[@"base"] || !pack[@"Acorn"]) return nil;
    _frames = [NSMutableArray array];
    _pixels = [NSMutableArray array];
    for (NSDictionary *frame in pack[@"images"]) {
        if (![self addFrame:frame]) return nil;
    }
    _parts = pack[@"parts"];
    _reaction = pack[@"Acorn"];
    _hitTime = [pack[@"hitTime"] doubleValue];
    NSUInteger base = [pack[@"base"] unsignedIntegerValue];
    _period = [pack[@"idlePeriod"] doubleValue];
    _slashBegin = [pack[@"slashBegin"] doubleValue];
    _slashEnd = [pack[@"slashEnd"] doubleValue];
    _targetPeriod = [_reaction[@"idlePeriod"] doubleValue];
    if (_period <= 0 || _targetPeriod <= 0 || _slashBegin <= 0 || _slashBegin >= _hitTime || _slashEnd <= _hitTime ||
        _parts.count != 26 || !_reaction || base >= _frames.count || [_reaction[@"duration"] doubleValue] != 2.2 ||
        _hitTime != .45 || ![_reaction[@"frames"] count] ||
        [_reaction[@"times"] count] != [_reaction[@"frames"] count] + 1)
        return nil;
    for (NSNumber *index in [_parts.allValues arrayByAddingObjectsFromArray:_reaction[@"frames"]])
        if (index.unsignedIntegerValue >= _frames.count) return nil;
    _stage = [CALayer layer];
    _stage.bounds = (CGRect){CGPointZero, CQCanvas};
    _stage.anchorPoint = CGPointMake(CQFeet.x / CQCanvas.width, CQFeet.y / CQCanvas.height);
    _island = Sprite(_stage, CGRectMake(102, 20, 661, 276));
    _island.contents = _frames[base];
    _baseSpan = PaintedSpan(_island, _pixels[base]);

    CAShapeLayer *shadow = [CAShapeLayer layer];
    _shadow = shadow;
    CGPathRef oval = CGPathCreateWithEllipseInRect(CGRectMake(-116, -15, 238, 34), NULL);
    shadow.path = oval;
    CGPathRelease(oval);
    shadow.fillColor = [NSColor colorWithWhite:0 alpha:.21].CGColor;
    [_stage addSublayer:shadow];
    [self buildRig];
    _bold = LoadFont(pack[@"Bold"]);
    _regular = LoadFont(pack[@"SemiBold"]);
    _panel = Slice(pack[@"panel"], 4, NSEdgeInsetsMake(69, 69, 69, 69), nil);
    NSEdgeInsets button = NSEdgeInsetsMake(67, 46, 69, 46);
    _primary = Slice(pack[@"primary"], 4, button, nil);
    _secondary = Slice(pack[@"secondary"], 4, button, [NSColor colorWithSRGBRed:.90 green:.94 blue:.99 alpha:1]);
    _danger = Slice(pack[@"secondary"], 4, button, [NSColor colorWithSRGBRed:1 green:.886 blue:.898 alpha:1]);
    _selected = Slice(pack[@"selected"], 4, NSEdgeInsetsMake(32, 37, 76, 37), nil);
    if (!_bold || !_regular || !_panel || !_primary || !_secondary || !_danger || !_selected) return nil;
    return self;
}

- (BOOL)addFrame:(NSDictionary *)frame {
    size_t width = [frame[@"width"] unsignedIntegerValue], height = [frame[@"height"] unsignedIntegerValue];
    if (!width || !height || width > 1024 || height > 1024) return NO;
    NSData *pixels = [frame[@"pixels"] decompressedDataUsingAlgorithm:NSDataCompressionAlgorithmLZFSE error:NULL];
    if (pixels.length != width * height * 4) return NO;
    CGDataProviderRef provider = CGDataProviderCreateWithCFData((__bridge CFDataRef)pixels);
    CGColorSpaceRef space = CGColorSpaceCreateWithName(kCGColorSpaceSRGB);
    CGImageRef image = CGImageCreate(width, height, 8, 32, width * 4, space,
                                     kCGImageAlphaPremultipliedFirst | kCGBitmapByteOrder32Little, provider, NULL,
                                     YES, kCGRenderingIntentDefault);
    CGDataProviderRelease(provider);
    CGColorSpaceRelease(space);
    if (!image) return NO;
    // The image and the pointer hit test share the same BGRA bytes.
    [_pixels addObject:pixels];
    [_frames addObject:CFBridgingRelease(image)];
    return YES;
}

- (NSFont *)font:(CGFloat)size bold:(BOOL)bold {
    return (NSFont *)CFBridgingRelease(
        CTFontCreateCopyWithAttributes((__bridge CTFontRef)(bold ? _bold : _regular), size, NULL, NULL));
}

- (void)placeFeet:(NSPoint)feet scale:(CGFloat)scale facingLeft:(BOOL)left {
    [CATransaction begin];
    [CATransaction setDisableActions:YES];
    _stage.position = feet;
    _stage.affineTransform = CGAffineTransformMakeScale(left ? -scale : scale, scale);
    [CATransaction commit];
}

// Follow the turf, not the moving sprites or the transparent part of the panel.
// Converting through the stage also handles left-facing and resized islands.
- (CGPoint)popupAnchor {
    return [_stage convertPoint:CGPointMake(CGRectGetMidX(_baseSpan), 842) toLayer:_stage.superlayer];
}

// Local joints use bottom-left coordinates. Rotate around the actual socket.
static void Pose(CALayer *l, double x, double y, double r, double sx, double sy) {
    l.position = CGPointMake(x, y);
    l.affineTransform = CGAffineTransformScale(CGAffineTransformMakeRotation(r), sx, sy);
}

// A paw and the chin must arrive at the same spot on the grass regardless
// of how far the torso turns. Resolve the contact in island coordinates,
// then move the joint around that contact in its parent's coordinate system.
static void Plant(CALayer *part, CALayer *root, CGPoint point, CGPoint start, CGPoint end, double arc,
                  double direction, double oldLean, double lean, double w) {
    CGPoint contact = CGPointMake(Mix(start.x, end.x, w), Mix(start.y, end.y, w) + arc * 4 * w * (1 - w));
    CGPoint local = [part.superlayer convertPoint:contact fromLayer:root];
    double angle = Mix(atan2(part.affineTransform.b, part.affineTransform.a) + oldLean, direction, w) - lean;
    double x = point.x - part.anchorPoint.x * part.bounds.size.width;
    double y = point.y - part.anchorPoint.y * part.bounds.size.height;
    Pose(part, local.x - x * cos(angle) + y * sin(angle), local.y - x * sin(angle) - y * cos(angle), angle, 1, 1);
}

- (void)settle:(double)progress breath:(double)breath lean:(double)standing {
    CGPoint near = CGPointMake(42, 45), far = CGPointMake(92, 32);
    CGPoint nearStart = [_root convertPoint:near fromLayer:_arms[0]];
    CGPoint farStart = [_root convertPoint:far fromLayer:_arms[1]];
    CGPoint headStart = [_root convertPoint:CGPointZero fromLayer:_head];

    // Tuck the rear legs and lay the forepaws down before the cheek.
    double flank = Ramp(progress, .22, .86);
    double chin = Ramp(progress, .20, .91);
    for (int i = 0; i < 2; i++) {
        CALayer *foot = _legs[i];
        double tuck = i ? Ramp(progress, .42, .72) : Ramp(progress, .10, .42);
        double height = Mix(foot.affineTransform.d, .62, flank);
        double lift = 4 * tuck * (1 - tuck);
        Pose(foot, Mix(foot.position.x, i ? -70 : -119, tuck), 43 * height + 11 * lift, Rad(7) * lift, 1, height);
    }
    double turn = Mix(standing, Rad(-10), flank);
    CGPoint middle = [_root convertPoint:CGPointMake(0, 144) fromLayer:_torso];
    double x = Mix(middle.x, -66, Ramp(progress, .25, .87));
    double y = Mix(middle.y, 99 + 3.7 * breath, flank);
    Pose(_torso, x + 144 * sin(turn), y - 144 * cos(turn), turn, 1, 1);
    Plant(_arms[0], _root, near, nearStart, CGPointMake(24, 40), 25, Rad(62), standing, turn,
          Ramp(progress, .07, .64));
    Plant(_arms[1], _root, far, farStart, CGPointMake(111, 32), 10, Rad(6), standing, turn, Ramp(progress, 0, .55));
    Plant(_head, _root, CGPointZero, headStart, CGPointMake(20, 149 + 1.3 * breath), -12, Rad(-6), standing, turn,
          chin);
    double trail = Ramp(progress, .17, .92);
    double angle = atan2(_tail.affineTransform.b, _tail.affineTransform.a);
    Pose(_tail, Mix(_tail.position.x, -124, trail), Mix(_tail.position.y, 53, trail),
         Mix(angle, .25 + .018 * sin(2 * M_PI * _cycle), trail), 1, 1);
}

// For a slow blink, slide the lids over the original pupil rather than
// flattening it. At full closure keep only the curved eyelid stroke.
static void CloseEye(CALayer *eye, CAShapeLayer *aperture, double closed) {
    if (closed <= 0 || closed >= 1) {
        if (eye.mask) eye.mask = nil;
        return;
    }
    double width = eye.bounds.size.width;
    double middle = CGRectGetMidY(eye.bounds) - 15 * closed;
    double gap = 52 * (1 - closed);
    double bend = 19 * closed;
    CGMutablePathRef window = CGPathCreateMutable();
    CGPathMoveToPoint(window, NULL, 0, middle + bend + gap);
    CGPathAddQuadCurveToPoint(window, NULL, width / 2, middle - bend + gap, width, middle + bend + gap);
    CGPathAddLineToPoint(window, NULL, width, middle + bend - gap);
    CGPathAddQuadCurveToPoint(window, NULL, width / 2, middle - bend - gap, 0, middle + bend - gap);
    CGPathCloseSubpath(window);
    aperture.path = window;
    CGPathRelease(window);
    if (!eye.mask) eye.mask = aperture;
}

- (CALayer *)part:(NSString *)name on:(CALayer *)parent width:(double)w height:(double)h {
    CALayer *l = Sprite(parent, CGRectMake(0, 0, w, h));
    l.contents = _frames [[_parts[name] unsignedIntegerValue]];
    [_sprites addObject:l];
    return l;
}
- (void)buildRig {
    _sprites = [NSMutableArray array];
    CAShapeLayer *shade = [CAShapeLayer layer];
    CGPathRef oval = CGPathCreateWithEllipseInRect(CGRectMake(-62, -15, 124, 30), NULL);
    shade.path = oval;
    CGPathRelease(oval);
    shade.fillColor = [NSColor colorWithWhite:0 alpha:.24].CGColor;
    [_stage addSublayer:shade];
    _targetShade = shade;
    for (NSInteger i = 0; i < 4; i++) {
        NSString *name = [NSString stringWithFormat:@"vfx/slash/slash_%ld", (long)i];
        // Effects never intercept pointer events, even where the stroke is opaque.
        _swipe[i] = Sprite(_stage, CGRectMake(0, 0, 300, 410));
        _swipe[i].contents = _frames [[_parts[name] unsignedIntegerValue]];
        _swipe[i].opacity = 0;
    }
    _acorn = Sprite(_stage, CGRectMake(0, 0, 214, 262));
    _root = Sprite(_stage, CGRectZero);
    _tail = [self part:@"tail" on:_root width:167 height:141];
    _tail.anchorPoint = CGPointMake(.86, .35);
    for (int i = 0; i < 2; i++)
        _legs[i] = [self part:i ? @"leg_r_side" : @"leg_l_side" on:_root width:100 height:87];
    _legs[1].name = @"Lead foot";
    _torso = Sprite(_root, CGRectZero);
    _arms[1] = [self part:@"arm_l" on:_torso width:126 height:103];
    _arms[1].anchorPoint = CGPointMake(.18, .78);
    // The sword is carried in the far hand. On the backswing it passes
    // behind the hood, as in the game's ninja-slash frames 01–04.
    _sword = [self part:@"weapon" on:_torso width:205 height:363];
    _sword.anchorPoint = CGPointMake(.194, .132);
    _grip = [self part:@"hand_holding" on:_torso width:59 height:86];
    Pose([self part:@"hips" on:_torso width:190 height:37], -9, 66, 0, 1, 1);
    Pose([self part:@"body" on:_torso width:207 height:146], -13, 144, 0, 1, 1);
    _head = Sprite(_torso, CGRectZero);
    _shortRibbon = [self part:@"band_tail_b" on:_head width:31 height:132];
    _shortRibbon.anchorPoint = CGPointMake(.4, .97);
    _ribbon = [self part:@"band_tail_a" on:_head width:66 height:150];
    _ribbon.anchorPoint = CGPointMake(.85, .97);
    _ears[1] = [self part:@"ear_l" on:_head width:127 height:98];
    Pose([self part:@"head" on:_head width:304 height:239], 5, 25, 0, 1, 1);
    // The source face contains an empty eye socket. Cover it under the eyelids.
    CAShapeLayer *cheek = [CAShapeLayer layer];
    CGPathRef patch = CGPathCreateWithEllipseInRect(CGRectMake(-45, -76, 163, 148), NULL);
    cheek.path = patch;
    CGPathRelease(patch);
    cheek.fillColor = [NSColor colorWithSRGBRed:.90 green:.64 blue:.30 alpha:1].CGColor;
    [_head addSublayer:cheek];
    for (int i = 0; i < 2; i++) {
        _eyes[i] = [self part:i ? @"eye_l" : @"eye_r" on:_head width:i ? 69 : 104 height:95];
        _pupils[i] = [self part:i ? @"pupil_l" : @"pupil_r" on:_eyes[i] width:i ? 29 : 34 height:52];
        _apertures[i] = [CAShapeLayer layer];
        _apertures[i].frame = _eyes[i].bounds;
        _apertures[i].contentsScale = 2;
    }
    // Painted eyelids follow the face, independent of the attack clock.
    for (int i = 0; i < 2; i++) {
        CAShapeLayer *lid = [CAShapeLayer layer];
        CGMutablePathRef path = CGPathCreateMutable();
        CGPathMoveToPoint(path, NULL, -37, 0);
        CGPathAddQuadCurveToPoint(path, NULL, 0, 28, 37, 0);
        lid.path = path;
        CGPathRelease(path);
        lid.strokeColor = [NSColor colorWithSRGBRed:.18 green:.08 blue:.06 alpha:1].CGColor;
        lid.lineWidth = 10;
        lid.lineCap = kCALineCapRound;
        lid.fillColor = NULL;
        [_head addSublayer:lid];
        _lids[i] = lid;
    }
    _mouth = [self part:@"mouth" on:_head width:49 height:36];
    _tongue = [CAShapeLayer layer];
    CGPathRef tongue = CGPathCreateWithRoundedRect(CGRectMake(-12, -18, 24, 36), 12, 12, NULL);
    _tongue.path = tongue;
    CGPathRelease(tongue);
    _tongue.fillColor = [NSColor colorWithSRGBRed:1 green:.49 blue:.51 alpha:1].CGColor;
    [_head addSublayer:_tongue];
    _mask = [self part:@"mask" on:_head width:327 height:113];
    Pose([self part:@"hood" on:_head width:344 height:281], -2, 41, 0, 1, 1);
    // The front ear sits over the hood but below the headband.
    _ears[0] = [self part:@"ear_r" on:_head width:143 height:119];
    Pose([self part:@"band" on:_head width:353 height:49], 0, 60, 0, 1, 1);
    _arms[0] = [self part:@"arm_r" on:_torso width:109 height:151];
    _arms[0].anchorPoint = CGPointMake(.71, .82);
    // The glint travels along the blade only while cleaning it.
    _glint = Spark(_sword);
    _glint.transform = CATransform3DMakeScale(.33, .33, 1);
    _sleepMark = [CATextLayer layer];
    _sleepMark.string = @"Z z";
    _sleepMark.fontSize = 38;
    _sleepMark.alignmentMode = kCAAlignmentCenter;
    _sleepMark.contentsScale = 2;
    _sleepMark.bounds = CGRectMake(0, 0, 90, 52);
    _sleepMark.foregroundColor = NSColor.whiteColor.CGColor;
    _sleepMark.shadowColor = NSColor.blackColor.CGColor;
    _sleepMark.shadowOpacity = .48;
    _sleepMark.shadowRadius = 3;
    _sleepMark.shadowOffset = CGSizeMake(0, -2);
    [_stage addSublayer:_sleepMark];
    _spark = Spark(_stage);
    _heart = [CAShapeLayer layer];
    CGMutablePathRef heart = CGPathCreateMutable();
    CGPathMoveToPoint(heart, NULL, 0, -22);
    CGPathAddCurveToPoint(heart, NULL, -53, 9, -18, 40, 0, 16);
    CGPathAddCurveToPoint(heart, NULL, 18, 40, 53, 9, 0, -22);
    _heart.path = heart;
    CGPathRelease(heart);
    _heart.fillColor = [NSColor colorWithSRGBRed:1 green:.29 blue:.42 alpha:1].CGColor;
    _heart.strokeColor = NSColor.whiteColor.CGColor;
    _heart.lineWidth = 4;
    [_stage addSublayer:_heart];
    _remaining = INFINITY;
    for (int i = 0; i < ReactionCount; i++)
        _lastChoice[i] = arc4random_uniform(2);
    _now = CACurrentMediaTime();
    _lastTouch = _born = _now;
    _small = _now + 22;
    _life = _now + 76;
    _effect = _now - 100;
    _lastTap = _now - 100;
    _nextBlink = _now + 5;
    _currentPose = IdlePose(0);
}
- (void)animateTraining:(BOOL)training reduced:(BOOL)reduced {
    _returning = _training && !training && !reduced;
    _exitPose = _currentPose;
    _exitLift = _lift;
    _fromBlade = _blade;
    _fromSit = _lastSit;
    _pendingBow = NO;
    _effect = _now - 100;
    _training = training;
    _reduced = reduced;
    _next = 0;
    _group = 0;
    _move = nil;
    _until = 0;
    _lastTouch = _now;
    _special = _now - 200;
    _awake = NO;
    _turnTime = _now;
    _lastGroup = -1;
    _small = _now + 20;
    _life = _now + 75;
}
- (void)play:(NSString *)move duration:(double)d choice:(Reaction)i {
    _lastChoice[i] = !_lastChoice[i];
    if (i == ReactPet) _rubStart = _now;
    // Preserve the accent clocks through the release of an interrupted gesture.
    if (i == ReactLife) _lifeStart = _now;
    if (i == ReactHello) _waveStart = _now;
    _move = move;
    _until = _now + d;
}
- (void)land {
    if (_training) return;
    _dropWeight = .35 + .65 * _carry;
    [self play:@"land" duration:.5 choice:ReactLand];
}
- (void)celebrate {
    if (_dragging)
        _pendingBow = YES;
    else
        [self play:@"bow" duration:2 choice:ReactBow];
}
- (BOOL)hit:(NSPoint)point sprite:(CALayer *)l {
    if (!l.contents || l.opacity < .1 || l.hidden || l.superlayer.opacity < .1) return NO;
    CGPoint p = [l convertPoint:point fromLayer:_stage.superlayer];
    if (!CGRectContainsPoint(l.bounds, p)) return NO;
    NSUInteger i = [_frames indexOfObjectIdenticalTo:l.contents];
    if (i == NSNotFound) return NO;
    CGImageRef f = (__bridge CGImageRef)l.contents;
    size_t w = CGImageGetWidth(f), h = CGImageGetHeight(f);
    size_t x = MIN(w - 1, (size_t)(p.x * w / l.bounds.size.width));
    size_t y = MIN(h - 1, (size_t)(p.y * h / l.bounds.size.height));
    return ((const uint8_t *)_pixels[i].bytes)[4 * ((h - 1 - y) * w + x) + 3] >= HitAlpha;
}
- (int)region:(NSPoint)point {
    for (CALayer *l in _sprites.reverseObjectEnumerator)
        if ([self hit:point sprite:l]) return l.superlayer == _head || l.superlayer.superlayer == _head ? 2 : 1;
    return 0;
}
- (BOOL)contains:(NSPoint)point {
    if (!CGRectContainsPoint(_stage.bounds, [_stage convertPoint:point fromLayer:_stage.superlayer])) return NO;
    return [self hit:point sprite:_island] || [self hit:point sprite:_acorn] || [self region:point] != 0;
}
- (BOOL)touch:(NSPoint)point {
    int zone = [self region:point];
    if (!zone) return NO;
    BOOL fresh = _now - _lastTap >= 2;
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
    } else if (_wasSleeping) {
        [self play:@"wake" duration:1.4 choice:ReactWake];
    } else if (_clicks == 3 && _now - _lastGrumpy > 15) {
        _lastGrumpy = _now;
        [self play:@"grumpy" duration:1 choice:ReactGrumpy];
    } else if (fresh)
        [self play:zone == 2 ? @"pet" : @"poke" duration:1.2 choice:zone == 2 ? ReactPet : ReactPoke];
    return fresh;
}
- (void)trackPointer:(NSPoint)point {
    // Converting through the stage accounts for both the scale and handedness.
    CGPoint p = [_stage convertPoint:point fromLayer:_stage.superlayer];
    _pointer = CGPointMake(tanh((p.x - CQFeet.x - 52) / 115), tanh((p.y - CQFeet.y - 296) / 118));
}
- (void)carryBy:(CGFloat)dx {
    _travel += dx / _stage.affineTransform.a;
}
- (void)step:(double)t hover:(BOOL)hover {
    double dt = fmin(.1, fmax(0, t - _lastFrame));
    // Integrate speed, not phase. Falling asleep slows the same breath
    // rather than jumping to an unrelated point of another animation.
    double rate = Mix(1 - .68 * _lastSit - .14 * _restBlend, .26, _nap) / _period;
    if (!_reduced) _cycle += fmax(0, t - (_lastFrame > 0 ? _lastFrame : _born)) * rate;
    _now = t;
    _lastFrame = t;
    if (_wasResting != _resting) {
        _wasResting = _resting;
        _lastTouch = t;
    }
    if (_dragging) {
        _lastTouch = t;
        _move = nil;
    }
    // The game may pass through Saving before it confirms Resting.
    _restBlend += -expm1(-dt * 7) * ((_resting ? 1 : 0) - _restBlend);
    _carry = Follow(_carry, &_carrySpeed, _dragging && !_training ? 1 : 0, _dragging ? 28 : 22, dt);
    double velocity = _dragging && !_training && dt > 0 ? tanh(_travel / (dt * 900)) : 0;
    _sway = Follow(_sway, &_swaySpeed, velocity, 24, dt);
    _travel = 0;
    if (!_dragging && _pendingBow) {
        _pendingBow = NO;
        if (!_training) [self celebrate];
    }
    if (t > _nextBlink + .22) _nextBlink = t + 5 + arc4random_uniform(8);
    if (_training && _next && t - _next > 22) _next = 0;
    if (_training && (!_next || t >= _next)) {
        // Recover from a nap or a tucked-away sword before winding up.
        _start = t + ((_group == 0 && (_nap > .1 || _sheathe > .5)) ? .42 : 0);
        _next = t + 12 + arc4random_uniform(11);
        _kind = _lastGroup == 0 ? 1 : 0;
        _meditation = _group % 3 == 2;
        if (_meditation) _next = fmax(_next, t + 15);
        if (_remaining < 5) _kind = 0;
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
    if (hover && t - _hoverAt > .4 && t - _hoverAt < 2) _lastGaze = _hoverAt;
    _hover = hover;
    double targetGaze = hover && !_dragging && t - _hoverAt > .16 && t - _hoverAt < 2 ? 1 : 0;
    _gaze += (targetGaze - _gaze) * -expm1(-dt * 10);
    if (hover) {
        _focus.x += (_pointer.x - _focus.x) * -expm1(-dt * 17);
        _focus.y += (_pointer.y - _focus.y) * -expm1(-dt * 17);
    }
    double untilNap = _lastTouch + SleepDelay(_resting) - t;
    BOOL sleeping = !_training && !_dragging && untilNap <= 0;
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
    if (t >= _until) _move = nil;
    if (!_training && !_move && !_dragging && !_reduced && untilNap > 7 && !_nap) {
        if (!_awake) {
            _awake = YES;
            if (_greet && t - _born < 2) [self play:@"hello" duration:1.6 choice:ReactHello];
        } else if (t >= _life) {
            _life = t + 75 + arc4random_uniform(76);
            _lastLife = (_lastLife + 1 + arc4random_uniform(3)) % 4;
            [self play:@[ @"lick", @"stretch", @"clean", @"band" ][_lastLife] duration:4 choice:ReactLife];
        } else if (t >= _small) {
            _small = t + 20 + arc4random_uniform(21);
            [self play:@"look" duration:1.8 choice:ReactLook];
        }
    }
    [CATransaction begin];
    [CATransaction setDisableActions:YES];
    [self pose:t delta:dt];
    [CATransaction commit];
}
// The source impact spans four drawings on the 24 Hz Ninja track. Dissolve
// only the painted light between exposures. Character joints stay articulated.
- (void)slashLight:(double)t visible:(BOOL)visible lift:(double)lift {
    double frame = (t - .448) * 24;
    for (int i = 0; i < 4; i++) {
        double intensity = visible ? 1 - Ramp(fabs(frame - i), 0, 1) : 0;
        _swipe[i].opacity = intensity * Ramp(t, .418, .45) * .82;
        if (intensity <= 0) continue;
        double progress = Ramp(t, .39, .585);
        Pose(_swipe[i], 790 + 26 * progress, 549 + lift - 67 * progress, -.09 - progress * .18, 1, 1);
    }
}
// Each component samples the same timestamp. Touch reactions never modify
// the attack phase, so a click on contact cannot replay or skip a strike.
- (void)pose:(double)t delta:(double)dt {
#define Moving(name) (hasMove && [_move isEqual:@name])
#define SlashLight(c, v, h) [self slashLight:c visible:v lift:h]
#define PositionGlint(x, y) _glint.position = CGPointMake(x, y)
#define SelectAcorn(p) [self selectAcorn:p]
#define EyeClosure(index, value) CloseEye(_eyes[index], _apertures[index], value)
#define SetPawDepth(tucked) [self setPawDepth:(tucked)]
#define Settle(p, b, l) [self settle:p breath:b lean:l]
#include "PetPose.inc"
#undef EyeClosure
#undef SetPawDepth
#undef Settle
#undef Moving
#undef SlashLight
#undef PositionGlint
#undef SelectAcorn
}

- (void)selectAcorn:(double)phase {
    NSArray *keys = _reaction[@"times"];
    NSUInteger k = 0;
    double targetFrame = fmod(phase, _targetPeriod) / _targetPeriod;
    while (k + 2 < keys.count && [keys[k + 1] doubleValue] <= targetFrame)
        k++;
    _acorn.contents = _frames [[_reaction[@"frames"][k] unsignedIntegerValue]];
}

- (void)setPawDepth:(BOOL)tucked {
    _pawsTucked = tucked;
    if (tucked)
        [_torso insertSublayer:_arms[0] below:_head];
    else
        [_torso insertSublayer:_arms[0] above:_head];
}
@end
