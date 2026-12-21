#import "PetMenu.h"

// Matches MacPetWidget.Placement. Relative coordinates survive scale and
// resolution changes. Screen zero requests the default bottom-right position.
typedef struct { uint32_t screen; float x, y; int size, alwaysShowTimer; } CQPlacement;
static const CGFloat Scales[] = {.18, .25, .34};

static uint32_t ScreenID(NSScreen *screen) {
    return [screen.deviceDescription[@"NSScreenNumber"] unsignedIntValue];
}
static NSScreen *ScreenAt(NSPoint point) {
    for (NSScreen *screen in NSScreen.screens) if (NSPointInRect(point, screen.frame)) return screen;
    return nil;
}
static NSPoint Inside(NSRect frame, NSRect area) {
    return NSMakePoint(round(MAX(NSMinX(area), MIN(NSMinX(frame), NSMaxX(area)-frame.size.width))),
                       round(MAX(NSMinY(area), MIN(NSMinY(frame), NSMaxY(area)-frame.size.height))));
}

// currentSystemPresentationOptions can be empty while a different application
// is full screen. Check only the geometry of normal windows on this display.
// macOS can inset the top of a full-screen window around the camera housing.
static BOOL DisplayCovered(NSScreen *screen) {
    if (!screen) return NO;
    CGRect display = CGDisplayBounds(ScreenID(screen));
    CGFloat top = screen.safeAreaInsets.top;
    NSArray *windows = CFBridgingRelease(CGWindowListCopyWindowInfo(
        kCGWindowListOptionOnScreenOnly | kCGWindowListExcludeDesktopElements, kCGNullWindowID));
    for (NSDictionary *info in windows) {
        if ([info[(id)kCGWindowLayer] intValue] != kCGNormalWindowLevel ||
            [info[(id)kCGWindowAlpha] doubleValue] <= 0) continue;
        CGRect frame;
        if (!CGRectMakeWithDictionaryRepresentation((__bridge CFDictionaryRef)info[(id)kCGWindowBounds], &frame)) continue;
        if (fabs(CGRectGetMinX(frame)-CGRectGetMinX(display)) > 1 ||
            fabs(CGRectGetMaxX(frame)-CGRectGetMaxX(display)) > 1 ||
            fabs(CGRectGetMaxY(frame)-CGRectGetMaxY(display)) > 1) continue;
        CGFloat inset = CGRectGetMinY(frame)-CGRectGetMinY(display);
        if (fabs(inset) <= 1 || (top > 0 && fabs(inset-top) <= 1)) return YES;
    }
    return NO;
}

@interface CQPetPanel : NSPanel
@property BOOL acceptsKeys;
@end
@implementation CQPetPanel
- (instancetype)init {
    self = [super initWithContentRect:NSMakeRect(0,0,1,1)
        styleMask:NSWindowStyleMaskBorderless | NSWindowStyleMaskNonactivatingPanel
        backing:NSBackingStoreBuffered defer:NO];
    if (!self) return nil;
    self.opaque = NO;
    self.backgroundColor = NSColor.clearColor;
    self.hasShadow = NO;
    self.ignoresMouseEvents = YES;
    self.releasedWhenClosed = NO;
    self.hidesOnDeactivate = NO;
    self.floatingPanel = YES;
    self.level = NSFloatingWindowLevel;
    self.animationBehavior = NSWindowAnimationBehaviorNone;
    self.excludedFromWindowsMenu = YES;
    self.restorable = NO;
    NSWindowCollectionBehavior behavior = NSWindowCollectionBehaviorCanJoinAllSpaces |
        NSWindowCollectionBehaviorTransient | NSWindowCollectionBehaviorIgnoresCycle |
        NSWindowCollectionBehaviorFullScreenDisallowsTiling;
    // Join other Stage Manager sets but opt out of their full-screen Spaces.
    if (@available(macOS 13, *)) {
        behavior |= NSWindowCollectionBehaviorCanJoinAllApplications | NSWindowCollectionBehaviorFullScreenPrimary;
    } else {
        behavior |= NSWindowCollectionBehaviorFullScreenNone;
    }
    self.collectionBehavior = behavior;
    return self;
}
- (BOOL)canBecomeKeyWindow { return self.acceptsKeys; }
- (BOOL)canBecomeMainWindow { return NO; }
@end

@class CQPet;
@interface CQSpriteView : NSView
@property (weak) CQPet *owner;
@end

@interface CQPet : NSObject <NSWindowDelegate>
@property (nonatomic, readonly) CQPlacement placement;
- (instancetype)initWithPlacement:(CQPlacement)placement;
- (void)beginDrag:(NSPoint)point;
- (void)dragTo:(NSPoint)point;
- (void)finishDrag;
- (void)toggleMenu;
- (void)close;
@end

@implementation CQSpriteView
- (BOOL)isAccessibilityElement { return YES; }
- (NSString *)accessibilityRole { return NSAccessibilityButtonRole; }
- (NSString *)accessibilityLabel { return @"Cat Quest pet"; }
- (NSString *)accessibilityHelp { return @"Open Focus controls or adjust the size of your cat."; }
- (BOOL)accessibilityPerformPress { [self.owner toggleMenu]; return YES; }
- (BOOL)accessibilityPerformShowMenu { return [self accessibilityPerformPress]; }
- (BOOL)acceptsFirstMouse:(NSEvent *)event { return YES; }
- (void)rightMouseDown:(NSEvent *)event { [self.owner toggleMenu]; }
- (void)mouseDown:(NSEvent *)event {
    if (event.modifierFlags & NSEventModifierFlagControl) { [self.owner toggleMenu]; return; }
    [self.owner beginDrag:[self.window convertPointToScreen:event.locationInWindow]];
}
- (void)mouseDragged:(NSEvent *)event {
    [self.owner dragTo:[self.window convertPointToScreen:event.locationInWindow]];
}
- (void)mouseUp:(NSEvent *)event { [self.owner finishDrag]; }
@end

@implementation CQPet {
    CQPetArt *_art;
    CQPetPanel *_pet, *_popup;
    CQPetMenu *_menu;
    NSString *_time, *_label;
    CQAction _action, _pending;
    int _revision;
    BOOL _reduced, _dragging, _menuOpen, _timerVisible, _suppressed, _covered;
    CFTimeInterval _checkSpaceAt;
    NSPoint _offset, _lastHit, _lastAnchor;
    CFTimeInterval _lastHitTime;
    NSUInteger _buttons;
}

- (instancetype)initWithPlacement:(CQPlacement)placement {
    if (!(self = [super init])) return nil;
    _art = [CQPetArt new];
    if (!_art || !NSScreen.screens.count) return nil;
    _revision = -1;
    _placement = placement;
    _placement.alwaysShowTimer = placement.alwaysShowTimer == 1;
    _pet = [CQPetPanel new];
    _pet.title = @"Cat Quest pet";
    CQSpriteView *view = [[CQSpriteView alloc] initWithFrame:_pet.contentView.bounds];
    view.owner = self;
    view.wantsLayer = YES;
    [view.layer addSublayer:_art.stage];
    _pet.contentView = view;
    _popup = [CQPetPanel new];
    _popup.title = @"Pet Widget";
    _popup.hasShadow = YES;
    _popup.delegate = self;
    _menu = [[CQPetMenu alloc] initWithFrame:_popup.contentView.bounds];
    _menu.art = _art;
    __weak CQPet *owner = self;
    _menu.choose = ^(CQAction choice) { [owner choose:choice]; };
    _popup.contentView = _menu;
    [self restore];
    [NSNotificationCenter.defaultCenter addObserver:self selector:@selector(screensChanged:)
        name:NSApplicationDidChangeScreenParametersNotification object:nil];
    [NSWorkspace.sharedWorkspace.notificationCenter addObserver:self selector:@selector(spaceChanged:)
        name:NSWorkspaceActiveSpaceDidChangeNotification object:nil];
    [NSWorkspace.sharedWorkspace.notificationCenter addObserver:self selector:@selector(checkSpace:)
        name:NSWorkspaceDidActivateApplicationNotification object:nil];
    [NSNotificationCenter.defaultCenter addObserver:self selector:@selector(checkSpace:)
        name:NSWindowDidEnterFullScreenNotification object:nil];
    [NSNotificationCenter.defaultCenter addObserver:self selector:@selector(checkSpace:)
        name:NSWindowDidExitFullScreenNotification object:nil];
    return self;
}

- (NSPoint)feet {
    NSPoint anchor = _art.stage.position;
    return NSMakePoint(NSMinX(_pet.frame) + anchor.x, NSMinY(_pet.frame) + anchor.y);
}

- (void)placeAt:(NSPoint)feet screen:(NSScreen *)screen {
    CGFloat scale = Scales[_placement.size];
    NSRect area = screen.visibleFrame;
    // Reserve room for the full island even at rest. Only painted pixels catch
    // clicks. Reflect the stage around the cat's feet, never the clock or menu.
    NSSize size = NSMakeSize(ceil(CQCanvas.width*scale), ceil(CQCanvas.height*scale));
    CGFloat near = round(CQFeet.x*scale), reach = size.width-near;
    BOOL left = round(feet.x)+reach > NSMaxX(area) && feet.x > NSMidX(area);
    NSPoint anchor = NSMakePoint(left ? reach : near, round(CQFeet.y*scale));
    NSRect frame = NSMakeRect(feet.x-anchor.x, feet.y-anchor.y, size.width, size.height);
    frame.origin = Inside(frame, area);
    [_art placeFeet:anchor scale:scale facingLeft:left];
    [_pet setFrame:frame display:YES];
    if (_placement.screen != ScreenID(screen)) _checkSpaceAt = 0;
    _placement.screen = ScreenID(screen);
    _placement.x = (self.feet.x - area.origin.x) / area.size.width;
    _placement.y = (self.feet.y - area.origin.y) / area.size.height;
}

- (void)restore {
    NSScreen *target = nil;
    for (NSScreen *screen in NSScreen.screens) if (ScreenID(screen) == _placement.screen) target = screen;
    if (!target) target = NSScreen.mainScreen ?: NSScreen.screens.firstObject;
    if (!target) return;
    if (_placement.size < 0 || _placement.size > 2) _placement.size = 1;
    NSRect area = target.visibleFrame;
    NSPoint feet = NSMakePoint(NSMinX(area)+area.size.width*_placement.x, NSMinY(area)+area.size.height*_placement.y);
    if (!_placement.screen || !isfinite(feet.x) || !isfinite(feet.y)) {
        CGFloat scale = Scales[_placement.size];
        feet = NSMakePoint(NSMaxX(area)-CQFeet.x*scale-12, NSMinY(area)+CQFeet.y*scale+12);
    }
    [self placeAt:feet screen:target];
}

- (void)screensChanged:(NSNotification *)event {
    [self spaceChanged:event];
    [self restore];
}
- (void)spaceChanged:(NSNotification *)event {
    [self dismiss];
    [self finishDrag];
    [self checkSpace:event];
}
- (void)checkSpace:(NSNotification *)event {
    _checkSpaceAt = 0;
}

// Recheck after the Space transition finishes. Avoid querying the window
// server every frame, including while the pet is hidden.
- (BOOL)shouldHide {
    CFTimeInterval now = CACurrentMediaTime();
    if (now >= _checkSpaceAt) {
        NSScreen *target = _pet.screen;
        for (NSScreen *screen in NSScreen.screens)
            if (ScreenID(screen) == _placement.screen) target = screen;
        _covered = DisplayCovered(target);
        _checkSpaceAt = _checkSpaceAt == 0 ? now + .5 : DBL_MAX;
    }
    return _covered || ((NSApp.currentSystemPresentationOptions & NSApplicationPresentationFullScreen)
        && (NSScreen.screens.count == 1 || !NSScreen.screensHaveSeparateSpaces));
}

- (void)beginDrag:(NSPoint)point {
    if (!_placement.alwaysShowTimer || _menuOpen) [self dismiss];
    _dragging = YES;
    _offset = NSMakePoint(point.x-NSMinX(_pet.frame), point.y-NSMinY(_pet.frame));
}
- (void)dragTo:(NSPoint)point {
    if (!_dragging) return;
    [_pet setFrameOrigin:NSMakePoint(round(point.x-_offset.x), round(point.y-_offset.y))];
    if (_timerVisible) [self positionPopup];
}
- (void)finishDrag {
    if (!_dragging) return;
    _dragging = NO;
    NSScreen *screen = ScreenAt(self.feet) ?: _pet.screen ?: NSScreen.mainScreen;
    if (screen) [self placeAt:self.feet screen:screen];
}

- (void)dismiss {
    _menuOpen = _timerVisible = NO;
    [_popup orderOut:nil];
    _popup.acceptsKeys = NO;
    _popup.ignoresMouseEvents = YES;
}
- (void)windowDidResignKey:(NSNotification *)notification {
    if (_menuOpen) [self dismiss];
}
- (void)positionPopup {
    NSPoint anchor = [_pet convertPointToScreen:_art.popupAnchor];
    NSRect rect = _menu.frame;
    // Only move the native window when the island or the bubble has changed.
    if (_timerVisible && NSEqualPoints(anchor, _lastAnchor) && NSEqualSizes(rect.size, _popup.frame.size)) return;
    _lastAnchor = anchor;
    NSRect area = (_pet.screen ?: NSScreen.mainScreen).visibleFrame;
    rect.origin = NSMakePoint(anchor.x-rect.size.width/2, anchor.y+9);
    if (NSMaxY(rect) > NSMaxY(area)) rect.origin.y = NSMinY(_pet.frame)-rect.size.height-10;
    rect.origin = Inside(rect, area);
    if (NSEqualRects(rect, _popup.frame)) return;
    [_popup setFrame:rect display:YES];
    [_popup invalidateShadow];
}
- (void)showMenu:(BOOL)confirm {
    _menuOpen = YES;
    _timerVisible = NO;
    _buttons = NSEvent.pressedMouseButtons;
    [_menu showActions:_action size:_placement.size alwaysShowTimer:_placement.alwaysShowTimer confirm:confirm];
    [self positionPopup];
    _popup.ignoresMouseEvents = NO;
    _popup.acceptsKeys = YES;
    [_popup makeKeyAndOrderFront:nil];
    [_popup makeFirstResponder:_menu];
}
- (void)toggleMenu {
    if (_menuOpen) [self dismiss];
    else if (!_dragging && !_pending) [self showMenu:NO];
}
- (void)choose:(CQAction)choice {
    if (!_menuOpen) return;
    if (choice == CQConfirm) { [self showMenu:YES]; return; }
    [self dismiss];
    if (choice >= CQSmall && choice <= CQLarge) {
        NSPoint feet = self.feet;
        _placement.size = choice-CQSmall;
        [self placeAt:feet screen:_pet.screen ?: NSScreen.mainScreen];
    } else if (choice == CQTimerHover || choice == CQTimerAlways) {
        _placement.alwaysShowTimer = choice == CQTimerAlways;
    } else if (choice == CQHide || choice == _action) {
        _pending = choice;
    }
}

- (void)updateTimerAt:(NSPoint)point over:(BOOL)over changed:(BOOL)changed {
    // A lunge can move the cat away from a stationary cursor. Keep only the
    // timer visible through that motion. Clicks still test the current pixels.
    if (over) { _lastHit = point; _lastHitTime = CACurrentMediaTime(); }
    BOOL lunge = _timerVisible && _action == CQEnd && NSEqualPoints(point, _lastHit)
        && CACurrentMediaTime() - _lastHitTime < .5;
    BOOL show = _time.length && (_placement.alwaysShowTimer || (!_dragging && (over || lunge)));
    if (show) {
        if (!_timerVisible || changed) [_menu showTime:_time label:_label];
        [self positionPopup];
        if (!_timerVisible) [_popup orderFrontRegardless];
    } else if (_timerVisible) [self dismiss];
    _timerVisible = show;
}

- (CQAction)tick:(CQAction)action revision:(int)revision reduced:(BOOL)reduced
            time:(const char *)time label:(const char *)label {
    if (_revision != revision) {
        if (_menuOpen) [self dismiss];
        if (_pending != CQHide) _pending = CQBusy;
    }
    if (_revision < 0 || (_action == CQEnd) != (action == CQEnd) || reduced != _reduced)
        [_art animateTraining:action == CQEnd reduced:reduced];
    _revision = revision;
    _reduced = reduced;
    _action = action;
    if (time) {
        _time = [NSString stringWithUTF8String:time];
        _label = [NSString stringWithUTF8String:label];
    }
    CQAction result = _pending;
    _pending = CQBusy;
    BOOL hide = [self shouldHide];
    if (hide != _suppressed || (!hide && !_pet.visible)) {
        _suppressed = hide;
        if (hide) { [self dismiss]; [self finishDrag]; [_pet orderOut:nil]; }
        else [_pet orderFrontRegardless];
    }
    if (hide) return result;

    NSPoint point = NSEvent.mouseLocation;
    if (_dragging && !(NSEvent.pressedMouseButtons & 1)) [self finishDrag];
    BOOL over = [_art contains:[_pet convertPointFromScreen:point]];
    BOOL pass = !over && !_dragging;
    if (_pet.ignoresMouseEvents != pass) _pet.ignoresMouseEvents = pass;
    if (_menuOpen) {
        NSUInteger buttons = NSEvent.pressedMouseButtons;
        if ((buttons & ~_buttons) && !NSPointInRect(point, _popup.frame) && !over) [self dismiss];
        _buttons = buttons;
    } else [self updateTimerAt:point over:over changed:time != NULL];
    return result;
}

- (void)close {
    [NSNotificationCenter.defaultCenter removeObserver:self];
    [NSWorkspace.sharedWorkspace.notificationCenter removeObserver:self];
    _popup.delegate = nil;
    [_popup close];
    [_pet close];
}
@end

static CQPet *ActivePet;
#define EXPORT __attribute__((visibility("default")))

// Version the entry point so an older player cannot pass a shorter placement.
EXPORT int CQPetOpenV3(CQPlacement *placement) {
    if (!NSThread.isMainThread || ActivePet) return 0;
    ActivePet = [[CQPet alloc] initWithPlacement:*placement];
    if (!ActivePet) return 0;
    *placement = ActivePet.placement;
    return 1;
}

EXPORT int CQPetTick(int action, int revision, int reduced, const char *time, const char *label, CQPlacement *placement) {
    CQAction result = [ActivePet tick:action revision:revision reduced:reduced time:time label:label];
    *placement = ActivePet.placement;
    return result;
}

EXPORT void CQPetClose(CQPlacement *placement) {
    [ActivePet finishDrag];
    *placement = ActivePet.placement;
    [ActivePet close];
    ActivePet = nil;
}
