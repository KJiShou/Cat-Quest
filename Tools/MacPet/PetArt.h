#import <Cocoa/Cocoa.h>
#import <QuartzCore/QuartzCore.h>

// All frames share the same canvas. Coordinates are in source pixels from
// bottom left, so changing size can keep the cat's feet still.
static const NSSize CQCanvas = {1060, 906};
static const NSPoint CQFeet = {432, 220};

@interface CQPetArt : NSObject
@property(nonatomic, readonly) NSImage *panel, *primary, *secondary, *selected, *danger;
@property(nonatomic, readonly) CALayer *stage;
- (NSFont *)font:(CGFloat)size bold:(BOOL)bold;
- (void)placeFeet:(NSPoint)feet scale:(CGFloat)scale facingLeft:(BOOL)left;
- (void)animateTraining:(BOOL)training reduced:(BOOL)reduced;
- (CGPoint)popupAnchor;
- (BOOL)contains:(NSPoint)point;
@property int rank;
@property double remaining;
@property BOOL resting, dragging, greet;
- (void)trackPointer:(NSPoint)point;
- (void)carryBy:(CGFloat)dx;
- (void)step:(double)now hover:(BOOL)hover;
- (BOOL)touch:(NSPoint)point;
- (void)land;
- (void)celebrate;
@end
