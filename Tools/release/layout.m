#import <Cocoa/Cocoa.h>
NSColor *rgb(int c) {
    return [NSColor colorWithSRGBRed:(c >> 16) / 255.
                               green:((c >> 8) & 255) / 255.
                                blue:(c & 255) / 255.
                               alpha:1];
}
void label(NSString *s, CGFloat y, CGFloat size, int color, NSString *name) {
    NSDictionary *a = @{
        NSFontAttributeName : [NSFont fontWithName:name size:size] ?: [NSFont systemFontOfSize:size],
        NSForegroundColorAttributeName : rgb(color)
    };
    [s drawAtPoint:NSMakePoint(320 - [s sizeWithAttributes:a].width / 2, y) withAttributes:a];
}
void dot(double x, double y, double w, double h, int c) {
    [rgb(c) setFill];
    [[NSBezierPath bezierPathWithOvalInRect:NSMakeRect(x - w / 2, y - h / 2, w, h)] fill];
}
void paw(double x, double y) {
    int c = 0xf6d8a7;
    dot(x, y, 19, 14, c);
    dot(x - 12, y + 8, 6, 8, c);
    dot(x - 4, y + 14, 6, 9, c);
    dot(x + 5, y + 14, 6, 9, c);
    dot(x + 12, y + 8, 6, 8, c);
}
int main() {
    @autoreleasepool {
        for (int scale = 1; scale <= 2; scale++) {
            NSBitmapImageRep *r =
                [[NSBitmapImageRep alloc] initWithBitmapDataPlanes:NULL
                                                        pixelsWide:640 * scale
                                                        pixelsHigh:360 * scale
                                                     bitsPerSample:8
                                                   samplesPerPixel:4
                                                          hasAlpha:YES
                                                          isPlanar:NO
                                                    colorSpaceName:NSCalibratedRGBColorSpace
                                                       bytesPerRow:0
                                                      bitsPerPixel:0];
            [NSGraphicsContext
                setCurrentContext:[NSGraphicsContext graphicsContextWithBitmapImageRep:r]];
            NSAffineTransform *t = [NSAffineTransform transform];
            [t scaleBy:scale];
            [t concat];
            [[[NSGradient alloc] initWithStartingColor:rgb(0xfffaf1) endingColor:rgb(0xffefd4)]
                drawInRect:NSMakeRect(0, 0, 640, 360)
                     angle:-90];
            label(@"Cat Quest", 282, 34, 0x152340, @"AvenirNext-Bold");
            paw(195, 300);
            paw(445, 300);
            label(@"Drag Cat Quest to Applications to install", 250, 16, 0x4b4541, @"AvenirNext-Medium");
            for (int x = 158; x <= 482; x += 324) {
                dot(x, 157, 156, 156, 0xfffdf8);
            }
            NSBezierPath *p = [NSBezierPath bezierPath];
            [p moveToPoint:NSMakePoint(284, 164)];
            [p lineToPoint:NSMakePoint(355, 164)];
            [p moveToPoint:NSMakePoint(338, 181)];
            [p lineToPoint:NSMakePoint(355, 164)];
            [p lineToPoint:NSMakePoint(338, 147)];
            [p setLineWidth:8];
            [p setLineCapStyle:NSLineCapStyleRound];
            [p setLineJoinStyle:NSLineJoinStyleRound];
            [rgb(0xe67819) setStroke];
            [p stroke];
            label(@"将 Cat Quest 拖入右侧的「应用程序」文件夹", 25, 14, 0x66513e, @"PingFangSC-Medium");
            [[r representationUsingType:NSBitmapImageFileTypePNG
                             properties:@{}] writeToFile:scale == 1 ? @"layout.png" : @"layout@2x.png"
                                              atomically:YES];
        }
    }
}
