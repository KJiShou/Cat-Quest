#import "PetArt.h"

// The first six values are shared with DesktopPetWidget.cs. Unity alone decides
// which action is currently valid and which focus session it belongs to.
typedef NS_ENUM(int, CQAction) {
    CQBusy, CQStart, CQEnd, CQRest, CQRetry, CQHide,
    CQDismiss, CQConfirm, CQSmall, CQMedium, CQLarge, CQTimerHover, CQTimerAlways, CQProfile, CQBack
};

@interface CQPetMenu : NSView
@property (nonatomic, strong) CQPetArt *art;
@property (nonatomic, copy) void (^choose)(CQAction);
- (void)showProfile;
- (void)showTime:(NSString *)time label:(NSString *)label;
- (void)showActions:(CQAction)action size:(int)size alwaysShowTimer:(BOOL)always confirm:(BOOL)confirm;
@end
