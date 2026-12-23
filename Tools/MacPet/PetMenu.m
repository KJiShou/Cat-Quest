#import "PetMenu.h"

static NSColor *Ink(void) { return [NSColor colorWithSRGBRed:.078 green:.176 blue:.302 alpha:1]; }
static NSColor *Red(void) { return [NSColor colorWithSRGBRed:.58 green:.13 blue:.22 alpha:1]; }

static void Text(NSString *s, NSRect box, NSFont *font, NSColor *color) {
    NSDictionary *attrs = @{NSFontAttributeName:font, NSForegroundColorAttributeName:color};
    NSSize size = [s sizeWithAttributes:attrs];
    [s drawAtPoint:NSMakePoint(round(NSMidX(box)-size.width/2), round(NSMidY(box)-size.height/2))
    withAttributes:attrs];
}

// NSButton keeps native accessibility and target/action. Don't enter a modal
// tracking loop on mouseDown: Unity needs to keep advancing Focus during a hold.
@interface CQPetButton : NSButton
@property NSImage *skin;
@property BOOL hovered, pressed, keyboard;
@end

@implementation CQPetButton
- (BOOL)acceptsFirstMouse:(NSEvent *)event { return YES; }
- (BOOL)acceptsFirstResponder { return NO; }
- (void)mouseEntered:(NSEvent *)event { self.hovered = YES; self.needsDisplay = YES; }
- (void)mouseExited:(NSEvent *)event { self.hovered = NO; self.needsDisplay = YES; }
- (void)mouseDown:(NSEvent *)event {
    self.pressed = self.enabled;
    self.needsDisplay = YES;
}
- (void)mouseDragged:(NSEvent *)event {
    self.pressed = self.enabled && NSPointInRect([self convertPoint:event.locationInWindow fromView:nil], self.bounds);
    self.needsDisplay = YES;
}
- (void)mouseUp:(NSEvent *)event {
    BOOL fire = self.enabled && self.pressed && NSPointInRect([self convertPoint:event.locationInWindow fromView:nil], self.bounds);
    self.pressed = NO;
    self.needsDisplay = YES;
    if (fire) [self sendAction:self.action to:self.target];
}
- (void)drawRect:(NSRect)dirty {
    BOOL hot = self.enabled && (self.hovered || self.keyboard);
    NSRect rect = NSInsetRect(self.bounds, hot && !self.pressed ? 0 : 1.5, 2);
    rect.origin.y += self.pressed ? 1.5 : (hot ? -1 : 0);
    // Keep the artwork's bottom bevel below the label in flipped controls.
    [NSGraphicsContext saveGraphicsState];
    NSAffineTransform *flip = [NSAffineTransform transform];
    [flip translateXBy:0 yBy:2*NSMidY(rect)];
    [flip scaleXBy:1 yBy:-1];
    [flip concat];
    [self.skin drawInRect:rect fromRect:NSZeroRect operation:NSCompositingOperationSourceOver
                 fraction:self.enabled ? 1 : .48 respectFlipped:NO hints:nil];
    [NSGraphicsContext restoreGraphicsState];
    if (self.keyboard) {
        [[NSColor systemBlueColor] setStroke];
        NSBezierPath *ring = [NSBezierPath bezierPathWithRoundedRect:NSInsetRect(rect,1,1) xRadius:10 yRadius:10];
        ring.lineWidth = 2;
        [ring stroke];
    }
    rect.origin.y -= 1;
    Text(self.title, rect, self.font, self.enabled ? self.contentTintColor : NSColor.systemGrayColor);
}
@end

@implementation CQPetMenu {
    NSString *_label, *_time;
    NSInteger _cursor;
    BOOL _confirm, _profile;
}
- (BOOL)isFlipped { return YES; }
- (BOOL)acceptsFirstResponder { return YES; }

- (void)showTime:(NSString *)time label:(NSString *)label {
    self.subviews = @[];
    _label = label;
    _time = time;
    // A stable width keeps the bubble still when the displayed digits change.
    CGFloat width = 52 + 11 * time.length +
        [label sizeWithAttributes:@{NSFontAttributeName:[_art font:15 bold:NO]}].width;
    [self setFrameSize:NSMakeSize(ceil(width), 36)];
    self.needsDisplay = YES;
}

- (void)addButton:(NSString *)title action:(CQAction)action rect:(NSRect)rect skin:(NSImage *)skin {
    CQPetButton *button = [[CQPetButton alloc] initWithFrame:rect];
    button.bordered = NO;
    button.title = title;
    button.skin = skin;
    button.enabled = action != CQBusy;
    button.font = [_art font:action >= CQSmall ? 14 : 16 bold:YES];
    button.contentTintColor = skin == _art.danger ? Red() : Ink();
    button.tag = action;
    button.target = self;
    button.action = @selector(pressed:);
    if (action >= CQSmall && action <= CQLarge) {
        [button setAccessibilityLabel:@[@"Small", @"Medium", @"Large"][action - CQSmall]];
        [button setAccessibilityValue:@(skin == _art.selected)];
    } else if (action == CQTimerHover || action == CQTimerAlways) {
        [button setAccessibilityLabel:action == CQTimerAlways ? @"Always show timer" : @"Show timer on hover"];
        [button setAccessibilityValue:@(skin == _art.selected)];
    }
    [button addTrackingArea:[[NSTrackingArea alloc] initWithRect:NSZeroRect
        options:NSTrackingInVisibleRect|NSTrackingMouseEnteredAndExited|NSTrackingActiveAlways owner:button userInfo:nil]];
    [self addSubview:button];
}

- (void)showActions:(CQAction)action size:(int)size alwaysShowTimer:(BOOL)always confirm:(BOOL)confirm {
    self.subviews = @[];
    _cursor = -1;
    _profile = NO; _confirm = confirm;
    _time = nil;
    [self setFrameSize:NSMakeSize(214, confirm ? 138 : 236)];
    if (confirm) {
        [self addButton:@"Keep focusing" action:CQDismiss rect:NSMakeRect(11,39,192,42) skin:_art.primary];
        [self addButton:@"End focus" action:CQEnd rect:NSMakeRect(11,84,192,42) skin:_art.danger];
    } else {
        NSString *title = @[@"Saving…", @"Start focus", @"End focus…", @"Finish rest", @"Retry save"][action];
        [self addButton:title action:action == CQEnd ? CQConfirm : action rect:NSMakeRect(11,10,192,42)
                   skin:action == CQEnd ? _art.danger : _art.primary];
        for (int i = 0; i < 3; i++) {
            [self addButton:@[@"S",@"M",@"L"][i] action:CQSmall+i rect:NSMakeRect(72+44*i,56,42,38)
                       skin:size == i ? _art.selected : _art.secondary];
        }
        [self addButton:@"Hover" action:CQTimerHover rect:NSMakeRect(72,98,64,38)
                   skin:always ? _art.secondary : _art.selected];
        [self addButton:@"Always" action:CQTimerAlways rect:NSMakeRect(138,98,64,38)
                   skin:always ? _art.selected : _art.secondary];
        [self addButton:@"Pet profile" action:CQProfile rect:NSMakeRect(11,142,192,40) skin:_art.secondary];
        [self addButton:@"Hide pet" action:CQHide rect:NSMakeRect(11,185,192,40) skin:_art.secondary];
    }
    self.needsDisplay = YES;
}

- (void)showProfile {
    self.subviews=@[]; _profile=YES; _cursor=-1; _time=nil;
    [self setFrameSize:NSMakeSize(214,236)];
    [self addButton:@"Back" action:CQBack rect:NSMakeRect(11,185,192,40) skin:_art.primary];
    self.needsDisplay=YES;
}
- (void)pressed:(NSButton *)sender { if (sender.enabled) self.choose((CQAction)sender.tag); }

- (void)keyDown:(NSEvent *)event {
    NSInteger count = self.subviews.count;
    if (!count) return;
    unichar key = event.charactersIgnoringModifiers.length ? [event.charactersIgnoringModifiers characterAtIndex:0] : 0;
    if (key == 27) { self.choose(CQDismiss); return; }
    if (key == '\r' || key == ' ') {
        NSInteger index = _cursor < 0 ? 0 : _cursor;
        [self pressed:(CQPetButton *)self.subviews[index]];
        return;
    }
    BOOL back = key == NSUpArrowFunctionKey || key == NSLeftArrowFunctionKey || key == NSBackTabCharacter ||
        (key == '\t' && (event.modifierFlags & NSEventModifierFlagShift));
    if (!back && key != NSDownArrowFunctionKey && key != NSRightArrowFunctionKey && key != '\t') {
        [super keyDown:event]; return;
    }
    if (_cursor < 0 && back) _cursor = 0;
    do { _cursor = (_cursor + (back ? -1 : 1) + count) % count; }
    while (![(CQPetButton *)self.subviews[_cursor] isEnabled]);
    for (NSInteger i = 0; i < count; i++) {
        CQPetButton *button = (CQPetButton *)self.subviews[i];
        button.keyboard = i == _cursor;
        button.needsDisplay = YES;
    }
}

- (void)drawRect:(NSRect)dirty {
    [_art.panel drawInRect:self.bounds fromRect:NSZeroRect operation:NSCompositingOperationSourceOver
                  fraction:1 respectFlipped:YES hints:nil];
    if (_time) {
        [[NSColor colorWithSRGBRed:.02 green:.77 blue:.98 alpha:1] setFill];
        [[NSBezierPath bezierPathWithOvalInRect:NSMakeRect(13,14,8,8)] fill];
        CGFloat w = ceil([_label sizeWithAttributes:@{NSFontAttributeName:[_art font:15 bold:NO]}].width);
        Text(_label, NSMakeRect(28,0,w,36), [_art font:15 bold:NO], Ink());
        Text(_time, NSMakeRect(36+w,0,self.bounds.size.width-50-w,36), [_art font:17 bold:YES], Ink());
    } else if (_profile) {
        int r=_art.rank;
        NSArray *titles=@[@"Just met",@"Familiar",@"Close",@"Trusted",@"Best friends"];
        NSArray *perks=@[@"Head pats",@"Nuzzles",@"Paw greetings",@"Belly rolls",@"Victory salute"];
        Text(@"PET BOND", NSMakeRect(0,10,214,20), [_art font:12 bold:YES], [NSColor colorWithSRGBRed:.0 green:.51 blue:.60 alpha:1]);
        Text(titles[r], NSMakeRect(0,29,214,33), [_art font:22 bold:YES], Ink());
        for(int i=0;i<5;i++){
            NSColor *color=i<=r?Ink():[NSColor colorWithSRGBRed:.36 green:.43 blue:.56 alpha:1];
            NSRect dot=NSMakeRect(24,70+23*i,10,10);
            NSBezierPath *circle=[NSBezierPath bezierPathWithOvalInRect:dot];
            if(i<=r){
                [[NSColor colorWithSRGBRed:.00 green:.69 blue:.81 alpha:1] setFill];
                [circle fill];
            }else{
                [NSColor.lightGrayColor setStroke]; circle.lineWidth=1.5;[circle stroke];
            }
            NSString *name=i==r+1?[@"Next: " stringByAppendingString:perks[i]]:perks[i];
            Text(name,NSMakeRect(38,63+23*i,163,23),[_art font:14 bold:i<=r],color);
        }
    } else if (_confirm) {
        Text(@"End focus?", NSMakeRect(0,6,214,32), [_art font:18 bold:YES], Ink());
    } else {
        Text(@"Size", NSMakeRect(11,56,58,38), [_art font:15 bold:NO], Ink());
        Text(@"Timer", NSMakeRect(11,98,58,38), [_art font:15 bold:NO], Ink());
    }
}
@end
