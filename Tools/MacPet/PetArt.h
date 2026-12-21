#import <Cocoa/Cocoa.h>
#import <QuartzCore/QuartzCore.h>

// All frames share the same canvas. Coordinates are in source pixels from
// bottom left, so changing size can keep the cat's feet still.
static const NSSize CQCanvas = {1340, 954};
static const NSPoint CQFeet = {432, 220};

@interface CQPetArt : NSObject
@property (nonatomic, readonly) NSImage *panel, *primary, *secondary, *selected, *danger;
@property (nonatomic, readonly) CALayer *stage;
- (NSFont *)font:(CGFloat)size bold:(BOOL)bold;
- (void)placeFeet:(NSPoint)feet scale:(CGFloat)scale facingLeft:(BOOL)left;
- (void)animateTraining:(BOOL)training reduced:(BOOL)reduced;
- (CGPoint)popupAnchor;
- (BOOL)contains:(NSPoint)point;
@end
