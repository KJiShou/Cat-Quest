#import "PetArt.h"
#import <CoreText/CoreText.h>

// Overlapping grass tiles, as on the Focus stage. The lower tiles slide out
// under the acorn without stretching the stones or moving the cat.
static const CGFloat FoldedX = 432, ExtendedX = 993;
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
    NSImage *image = [NSImage imageWithSize:size flipped:NO drawingHandler:^BOOL(NSRect rect) {
        [source drawInRect:rect fromRect:NSZeroRect operation:NSCompositingOperationSourceOver
                  fraction:1 respectFlipped:YES hints:nil];
        if (tint) {
            [tint setFill];
            NSRectFillUsingOperation(rect, NSCompositingOperationMultiply);
            [source drawInRect:rect fromRect:NSZeroRect operation:NSCompositingOperationDestinationIn
                      fraction:1 respectFlipped:YES hints:nil];
        }
        return YES;
    }];
    image.capInsets = NSEdgeInsetsMake(floor(border.top/scale), floor(border.left/scale),
                                      floor(border.bottom/scale), floor(border.right/scale));
    image.resizingMode = NSImageResizingModeStretch;
    return image;
}

static CALayer *Sprite(CALayer *parent, CGRect frame) {
    CALayer *layer = [CALayer layer];
    layer.frame = frame;
    [parent addSublayer:layer];
    return layer;
}

// The two textures have different transparent margins. Measure the visible
// grass once, using the same alpha threshold as pointer hit testing.
static CGRect PaintedSpan(CALayer *tile, NSData *pixels) {
    CGImageRef image = (__bridge CGImageRef)tile.contents;
    size_t width = CGImageGetWidth(image), height = CGImageGetHeight(image);
    size_t left = width, right = 0;
    const uint8_t *bgra = pixels.bytes;
    for (size_t y = 0; y < height; ++y) {
        const uint8_t *row = bgra + y * width * 4;
        for (size_t x = 0; x < width; ++x) {
            if (row[4*x+3] < HitAlpha) continue;
            left = MIN(left, x);
            right = MAX(right, x+1);
        }
    }
    CGRect span = tile.frame;
    if (right > left) {
        CGFloat scale = span.size.width / width;
        span.origin.x += left * scale;
        span.size.width = (right-left) * scale;
    }
    return span;
}

static CALayer *Spark(CALayer *parent) {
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
    CAKeyframeAnimation *_idle, *_training, *_reaction;
    CALayer *_cat, *_acorn, *_island, *_middle, *_wing, *_spark;
    CGRect _baseSpan, _wingSpan;
    CFTimeInterval _hitTime;
    NSFont *_bold, *_regular;
}

- (instancetype)init {
    if (!(self = [super init])) return nil;
    NSURL *url = [[NSBundle bundleForClass:self.class] URLForResource:@"Pet" withExtension:@"plist"];
    NSDictionary *pack = url ? [NSDictionary dictionaryWithContentsOfURL:url error:nil] : nil;
    if (!pack[@"base"] || !pack[@"wing"] || !pack[@"Acorn"]) return nil;
    _frames = [NSMutableArray array];
    _pixels = [NSMutableArray array];
    for (NSDictionary *frame in pack[@"images"]) {
        if (![self addFrame:frame]) return nil;
    }
    _idle = [self clip:pack[@"FocusIdle"]];
    _training = [self clip:pack[@"FocusTrainingLoop"]];
    _reaction = [self clip:pack[@"Acorn"]];
    _hitTime = [pack[@"hitTime"] doubleValue];
    NSUInteger base = [pack[@"base"] unsignedIntegerValue], wing = [pack[@"wing"] unsignedIntegerValue];
    if (!_reaction || _reaction.duration != _training.duration || _hitTime <= 0 ||
        _hitTime + .2 >= _training.duration || base >= _frames.count || wing >= _frames.count) return nil;
    _stage = [CALayer layer];
    _stage.bounds = (CGRect){CGPointZero, CQCanvas};
    _stage.anchorPoint = CGPointMake(CQFeet.x/CQCanvas.width, CQFeet.y/CQCanvas.height);
    _middle = Sprite(_stage, CGRectMake(FoldedX-329, 6, 658, 286));
    _middle.contents = _frames[base];
    _middle.opacity = 0;
    _wing = Sprite(_stage, CGRectMake(FoldedX-340, 24, 680, 296));
    _wing.contents = _frames[wing];
    _wing.opacity = 0;
    _island = Sprite(_stage, CGRectMake(102, 20, 661, 276));
    _island.contents = _frames[base];
    _baseSpan = PaintedSpan(_island, _pixels[base]);
    _wingSpan = PaintedSpan(_wing, _pixels[wing]);
    CAShapeLayer *shadow = [CAShapeLayer layer];
    CGPathRef oval = CGPathCreateWithEllipseInRect(CGRectMake(CQFeet.x-116, CQFeet.y-15, 238, 34), NULL);
    shadow.path = oval;
    CGPathRelease(oval);
    shadow.fillColor = [NSColor colorWithWhite:0 alpha:.21].CGColor;
    [_stage addSublayer:shadow];
    _acorn = Sprite(_stage, CGRectMake(880, 170, 372, 470));
    _acorn.opacity = 0;
    _cat = Sprite(_stage, CGRectMake(0, CQFeet.y-66, 1100, 800));
    _spark = Spark(_stage);
    _bold = LoadFont(pack[@"Bold"]);
    _regular = LoadFont(pack[@"SemiBold"]);
    _panel = Slice(pack[@"panel"], 4, NSEdgeInsetsMake(69,69,69,69), nil);
    NSEdgeInsets button = NSEdgeInsetsMake(67,46,69,46);
    _primary = Slice(pack[@"primary"], 4, button, nil);
    _secondary = Slice(pack[@"secondary"], 4, button, [NSColor colorWithSRGBRed:.90 green:.94 blue:.99 alpha:1]);
    _danger = Slice(pack[@"secondary"], 4, button, [NSColor colorWithSRGBRed:1 green:.886 blue:.898 alpha:1]);
    _selected = Slice(pack[@"selected"], 4, NSEdgeInsetsMake(32,37,76,37), nil);
    if (!_idle || !_training || !_bold || !_regular || !_panel || !_primary || !_secondary || !_danger || !_selected)
        return nil;
    return self;
}

- (BOOL)addFrame:(NSDictionary *)frame {
    size_t width = [frame[@"width"] unsignedIntegerValue], height = [frame[@"height"] unsignedIntegerValue];
    if (!width || !height || width > 1024 || height > 1024) return NO;
    NSData *pixels = [frame[@"pixels"] decompressedDataUsingAlgorithm:NSDataCompressionAlgorithmLZFSE error:NULL];
    if (pixels.length != width*height*4) return NO;
    CGDataProviderRef provider = CGDataProviderCreateWithCFData((__bridge CFDataRef)pixels);
    CGColorSpaceRef space = CGColorSpaceCreateWithName(kCGColorSpaceSRGB);
    CGImageRef image = CGImageCreate(width, height, 8, 32, width*4, space,
        kCGImageAlphaPremultipliedFirst | kCGBitmapByteOrder32Little, provider, NULL, YES, kCGRenderingIntentDefault);
    CGDataProviderRelease(provider);
    CGColorSpaceRelease(space);
    if (!image) return NO;
    // The image and the pointer hit test share the same BGRA bytes.
    [_pixels addObject:pixels];
    [_frames addObject:CFBridgingRelease(image)];
    return YES;
}

- (NSFont *)font:(CGFloat)size bold:(BOOL)bold {
    return (NSFont *)CFBridgingRelease(CTFontCreateCopyWithAttributes((__bridge CTFontRef)(bold ? _bold : _regular), size, NULL, NULL));
}

- (CAKeyframeAnimation *)clip:(NSDictionary *)data {
    NSMutableArray *values = [NSMutableArray array];
    for (NSNumber *index in data[@"frames"]) {
        if (index.unsignedIntegerValue >= _frames.count) return nil;
        [values addObject:_frames[index.unsignedIntegerValue]];
    }
    if (!values.count || [data[@"times"] count] != values.count+1) return nil;
    CAKeyframeAnimation *clip = [CAKeyframeAnimation animationWithKeyPath:@"contents"];
    clip.calculationMode = kCAAnimationDiscrete;
    clip.values = values;
    clip.keyTimes = data[@"times"];
    clip.duration = [data[@"duration"] doubleValue];
    clip.repeatCount = HUGE_VALF;
    return clip;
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
    CALayer *wing = _wing.presentationLayer ?: _wing;
    CGFloat extension = wing.position.x - FoldedX;
    CGRect ground = _baseSpan;
    if (wing.opacity > .1) ground = CGRectUnion(ground, CGRectOffset(_wingSpan, extension, 0));
    CGFloat progress = extension / (ExtendedX - FoldedX);
    CGFloat idleTop = CQFeet.y + 501;
    CGFloat top = idleTop + progress * (CQCanvas.height - idleTop);
    return [_stage convertPoint:CGPointMake(CGRectGetMidX(ground), top) toLayer:_stage.superlayer];
}

// The training clips and the flash start in the same transaction and repeat
// for exactly the same duration. No timer can drift away from the hit frame.
- (void)flash {
    CFTimeInterval duration = _training.duration;
    NSArray *times = @[@0, @(_hitTime/duration), @((_hitTime+.035)/duration),
                       @((_hitTime+.09)/duration), @((_hitTime+.19)/duration), @1];
    CAKeyframeAnimation *pulse = [CAKeyframeAnimation animationWithKeyPath:@"opacity"];
    pulse.values = @[@0, @0, @1, @1, @0, @0];
    pulse.keyTimes = times;
    pulse.duration = duration;
    pulse.repeatCount = HUGE_VALF;
    [_spark addAnimation:pulse forKey:@"flash"];
    CAKeyframeAnimation *scale = [CAKeyframeAnimation animationWithKeyPath:@"transform.scale"];
    scale.values = @[@.3, @.3, @1.12, @.96, @.5, @.3];
    scale.keyTimes = times;
    scale.duration = duration;
    scale.repeatCount = HUGE_VALF;
    [_spark addAnimation:scale forKey:@"rays"];
}

// Reverse from the actual position and opacity if the session changes mid-hop.
static void Slide(CALayer *tile, CGFloat target, BOOL reduced) {
    CALayer *shown = tile.presentationLayer ?: tile;
    CGFloat x = shown.position.x;
    float opacity = shown.opacity;
    BOOL open = target != FoldedX;
    [tile removeAllAnimations];
    tile.position = CGPointMake(target, tile.position.y);
    tile.opacity = open ? 1 : 0;
    if (reduced || fabs(x-target) < .1) return;
    CABasicAnimation *expand = [CABasicAnimation animationWithKeyPath:@"position.x"];
    expand.fromValue = @(x);
    expand.toValue = @(target);
    expand.duration = .29;
    expand.timingFunction = [CAMediaTimingFunction functionWithName:kCAMediaTimingFunctionEaseInEaseOut];
    [tile addAnimation:expand forKey:@"extend"];
    CAKeyframeAnimation *reveal = [CAKeyframeAnimation animationWithKeyPath:@"opacity"];
    reveal.values = @[@(opacity), @(open ? 1 : opacity), @(tile.opacity)];
    reveal.keyTimes = @[@0, @(open ? .26 : .74), @1];
    reveal.duration = expand.duration;
    [tile addAnimation:reveal forKey:@"reveal"];
}

- (void)animateTraining:(BOOL)training reduced:(BOOL)reduced {
    [CATransaction begin];
    [CATransaction setDisableActions:YES];
    Slide(_wing, training ? ExtendedX : FoldedX, reduced);
    Slide(_middle, training ? (FoldedX+ExtendedX)/2 : FoldedX, reduced);
    float opacity = (_acorn.presentationLayer ?: _acorn).opacity;
    [_cat removeAllAnimations];
    [_acorn removeAllAnimations];
    [_spark removeAllAnimations];
    _acorn.opacity = training ? 1 : 0;
    _acorn.contents = _reaction.values.firstObject;
    CAKeyframeAnimation *clip = training ? _training : _idle;
    _cat.contents = clip.values.firstObject;
    if (!reduced) {
        [_cat addAnimation:clip forKey:@"pose"];
        if (training) {
            [_acorn addAnimation:_reaction forKey:@"pose"];
            [self flash];
        }
        if (opacity != _acorn.opacity) {
            CAKeyframeAnimation *fade = [CAKeyframeAnimation animationWithKeyPath:@"opacity"];
            fade.values = @[@(opacity), @(opacity), @(_acorn.opacity)];
            fade.keyTimes = @[@0, @(training && opacity == 0 ? .55 : .05), @1];
            fade.duration = training ? .24 : .10;
            [_acorn addAnimation:fade forKey:@"entry"];
            if (training && opacity == 0) {
                CAKeyframeAnimation *hop = [CAKeyframeAnimation animationWithKeyPath:@"transform.translation.y"];
                hop.values = @[@0, @0, @57, @0, @7, @0];
                hop.keyTimes = @[@0, @.28, @.54, @.84, @.92, @1];
                hop.duration = .39;
                hop.calculationMode = kCAAnimationCubic;
                [_acorn addAnimation:hop forKey:@"hop"];
            }
        }
    }
    [CATransaction commit];
}

- (BOOL)hit:(NSPoint)point sprite:(CALayer *)sprite {
    CALayer *layer = sprite.presentationLayer ?: sprite;
    CGRect rect = layer.frame;
    if (layer.opacity < .1 || !CGRectContainsPoint(rect, point)) return NO;
    id image = layer.contents;
    if (!image) return NO;
    NSUInteger i = [_frames indexOfObjectIdenticalTo:image];
    if (i == NSNotFound) return NO;
    CGImageRef frame = (__bridge CGImageRef)image;
    size_t width = CGImageGetWidth(frame), height = CGImageGetHeight(frame);
    size_t x = MIN(width-1, (size_t)((point.x-rect.origin.x) * width / rect.size.width));
    size_t y = MIN(height-1, (size_t)((point.y-rect.origin.y) * height / rect.size.height));
    const uint8_t *pixels = _pixels[i].bytes;
    return pixels[4*((height-1-y)*width+x)+3] >= HitAlpha;
}

- (BOOL)contains:(NSPoint)point {
    NSPoint local = [_stage convertPoint:point fromLayer:_stage.superlayer];
    if (!NSPointInRect(local, _stage.bounds)) return NO;
    return [self hit:local sprite:_cat] || [self hit:local sprite:_acorn] ||
           [self hit:local sprite:_island] || [self hit:local sprite:_wing] || [self hit:local sprite:_middle];
}
@end
