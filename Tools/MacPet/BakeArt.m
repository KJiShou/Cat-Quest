// Run only by build.py. Decode and crop the original Unity textures here so
// opening the pet never resizes a hundred PNGs on the application's UI thread.
#import <Foundation/Foundation.h>
#import <ImageIO/ImageIO.h>

static NSDictionary *Bake(NSData *png, CGRect crop) {
    CGImageSourceRef source = CGImageSourceCreateWithData((__bridge CFDataRef)png, NULL);
    if (!source) return nil;
    CGImageRef image = CGImageSourceCreateImageAtIndex(source, 0, NULL);
    CFRelease(source);
    if (!image) return nil;
    // Maximum size (L) at Retina scale. The crop is in bottom-left Unity pixels.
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
        NSUInteger acorn = [pack[@"Acorn"][@"frames"][0] unsignedIntegerValue];
        for (NSData *png in pack[@"images"]) {
            @autoreleasepool {
                CGRect crop = frames.count < acorn ? CGRectMake(96,119,1100,800) : CGRectMake(72,12,372,470);
                NSDictionary *frame = Bake(png, crop);
                if (!frame) return 1;
                [frames addObject:frame];
            }
        }
        // main water ferr_1 and _13 from the Island ground SpriteShape.
        NSDictionary *base = Bake(pack[@"island"], CGRectMake(87,672,661,276));
        NSDictionary *wing = Bake(pack[@"island"], CGRectMake(72,41,681,296));
        if (!base || !wing) return 1;
        [pack removeObjectForKey:@"island"];
        pack[@"base"] = @(frames.count);
        [frames addObject:base];
        pack[@"wing"] = @(frames.count);
        [frames addObject:wing];
        pack[@"images"] = frames;
        NSData *data = [NSPropertyListSerialization dataWithPropertyList:pack
            format:NSPropertyListBinaryFormat_v1_0 options:0 error:NULL];
        return [data writeToURL:url options:NSDataWritingAtomic error:NULL] ? 0 : 1;
    }
}
