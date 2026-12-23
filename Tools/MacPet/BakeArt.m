// Run only by build.py. Decode and crop the original Unity textures here so
// opening the pet never resizes a hundred PNGs on the application's UI thread.
#import <Foundation/Foundation.h>
#import <ImageIO/ImageIO.h>

static NSDictionary *Bake(NSData *png, CGRect crop, BOOL acorn) {
    CGImageSourceRef source = CGImageSourceCreateWithData((__bridge CFDataRef)png, NULL);
    if (!source) return nil;
    CGImageRef image = CGImageSourceCreateImageAtIndex(source, 0, NULL);
    CFRelease(source);
    if (!image) return nil;
    // Maximum size (L) at Retina scale. The crop is in bottom-left Unity pixels.
    if (CGRectIsEmpty(crop)) crop = CGRectMake(0,0,CGImageGetWidth(image),CGImageGetHeight(image));
    size_t width = ceil(crop.size.width*.68), height = ceil(crop.size.height*.68);
    NSMutableData *rgba = [NSMutableData dataWithLength:width*height*4];
    CGColorSpaceRef space = CGColorSpaceCreateWithName(kCGColorSpaceSRGB);
    CGContextRef ctx = CGBitmapContextCreate(rgba.mutableBytes, width, height, 8, width*4, space,
                                             kCGImageAlphaPremultipliedFirst | kCGBitmapByteOrder32Little);
    CGColorSpaceRelease(space);
    if (!ctx) { CGImageRelease(image); return nil; }
    CGContextScaleCTM(ctx, width/crop.size.width, height/crop.size.height);
    CGContextSetInterpolationQuality(ctx, kCGInterpolationHigh);
    CGContextDrawImage(ctx, CGRectMake(-crop.origin.x, -crop.origin.y,
        CGImageGetWidth(image), CGImageGetHeight(image)), image);
    CGImageRelease(image);
    CGContextRelease(ctx);
    if (acorn) {
        // The source ellipse is black at 29% alpha. Render a separate,
        // horizontal contact shadow so it cannot twist with the target.
        uint8_t *px = rgba.mutableBytes;
        for (size_t i = (height * 4 / 5) * width; i < height * width; i++) {
            uint8_t *p = px + i * 4;
            if (p[3] <= 80 && p[0] + p[1] + p[2] < 4) memset(p, 0, 4);
        }
    }
    NSData *packed = [rgba compressedDataUsingAlgorithm:NSDataCompressionAlgorithmLZFSE error:NULL];
    return packed ? @{@"width":@(width), @"height":@(height), @"pixels":packed} : nil;
}

int main(int argc, const char *argv[]) {
    @autoreleasepool {
        if (argc != 2) return 1;
        NSURL *url = [NSURL fileURLWithPath:@(argv[1])];
        NSMutableDictionary *pack = [[NSDictionary dictionaryWithContentsOfURL:url error:NULL] mutableCopy];
        if (!pack) return 1;
        NSMutableArray *frames = [NSMutableArray array];
        NSUInteger parts = [pack[@"parts"][@"tail"] unsignedIntegerValue];
        for (NSData *png in pack[@"images"]) {
            @autoreleasepool {
                CGRect crop = frames.count < parts ? CGRectMake(72,12,372,470) : CGRectZero;
                NSDictionary *frame = Bake(png, crop, frames.count < parts);
                if (!frame) return 1;
                [frames addObject:frame];
            }
        }
        // main water ferr_1 and _13 from the Island ground SpriteShape.
        NSDictionary *base = Bake(pack[@"island"], CGRectMake(87,672,661,276), NO);
        if (!base) return 1;
        [pack removeObjectForKey:@"island"];
        pack[@"base"] = @(frames.count);
        [frames addObject:base];
        pack[@"images"] = frames;
        NSData *data = [NSPropertyListSerialization dataWithPropertyList:pack
            format:NSPropertyListBinaryFormat_v1_0 options:0 error:NULL];
        return [data writeToURL:url options:NSDataWritingAtomic error:NULL] ? 0 : 1;
    }
}
