#import "Capture.h"

// ScreenCaptureKit reports the visible part of a window separately from the
// stream dimensions. Exclude padding after the user resizes a captured window.
static SFRect windowBounds(NSDictionary *info, SFSize pixels, SFSize *logical) {
    id raw = info[SCStreamFrameInfoContentRect];
    CGRect r = NSZeroRect;
    if ([raw isKindOfClass:[NSDictionary class]])
        CGRectMakeWithDictionaryRepresentation((__bridge CFDictionaryRef)raw, &r);
    else if ([raw isKindOfClass:[NSValue class]]) r = [raw rectValue];
    double scale = [info[SCStreamFrameInfoScaleFactor] doubleValue];
    double content = [info[SCStreamFrameInfoContentScale] doubleValue];
    return SFWindowArea(SFBox(r),scale,content,pixels,logical);
}

@implementation SFCapture {
    SCStream *_stream;
    BOOL _window, _queued, _interrupted;
    SFSize _initial, _latestSize;
    id _latest;
}

- (void)start:(SCContentFilter *)filter window:(BOOL)window {
    _window = window;
    _initial = (SFSize){filter.contentRect.size.width, filter.contentRect.size.height};
    if (_initial.w < 1 || _initial.h < 1) {
        [_receiver capture:self failed:@"This source has no visible content. Try another source."];
        return;
    }
    SCStreamConfiguration *config = [SCStreamConfiguration new];
    double scale = fmax(1,filter.pointPixelScale);
    // Keep an ultrawide legible while bounding memory use on very large displays.
    scale = fmin(scale, fmin(7680/_initial.w,4320/_initial.h));
    config.width = (NSUInteger)ceil(_initial.w*scale);
    config.height = (NSUInteger)ceil(_initial.h*scale);
    config.pixelFormat = kCVPixelFormatType_32BGRA;
    config.minimumFrameInterval = CMTimeMake(1,30);
    config.queueDepth = 5;
    config.showsCursor = YES;
    config.capturesAudio = NO;
    config.scalesToFit = YES;
    config.preservesAspectRatio = YES;
    if (window) config.ignoreShadowsSingleWindow = YES;
    _stream = [[SCStream alloc] initWithFilter:filter configuration:config delegate:self];
    dispatch_queue_t q = dispatch_queue_create("app.shareframe.capture", DISPATCH_QUEUE_SERIAL);
    NSError *error = nil;
    if (![_stream addStreamOutput:self type:SCStreamOutputTypeScreen sampleHandlerQueue:q error:&error]) {
        [_receiver capture:self failed:error.localizedDescription ?: @"Could not attach the screen capture output."];
        return;
    }
    [_stream startCaptureWithCompletionHandler:^(NSError *err) {
        if (err) [self report:err];
    }];
}

- (void)report:(NSError *)error {
    dispatch_async(dispatch_get_main_queue(), ^{
        [self.receiver capture:self failed:error.localizedDescription ?: @"Screen capture stopped."];
    });
}

- (void)stop {
    self.receiver = nil;
    SCStream *old = _stream;
    _stream = nil;
    [old stopCaptureWithCompletionHandler:^(NSError *unused) { (void)unused; }];
}

- (void)stream:(SCStream *)stream didStopWithError:(NSError *)error {
    [self report:error];
}

// At most one waiting frame, even when a menu or modal blocks the main loop.
// Always deliver an interruption before any resumed frame, even when both
// events arrive while the current main-queue block is still pending.
- (void)submit:(id)image size:(SFSize)size {
    @synchronized(self) {
        if (!image) _interrupted=YES;
        _latest = image;
        _latestSize = size;
        if (_queued) return;
        _queued = YES;
    }
    dispatch_async(dispatch_get_main_queue(), ^{
        id next; SFSize logical; BOOL interrupted;
        @synchronized(self) {
            interrupted=self->_interrupted;
            self->_interrupted=NO;
            next = self->_latest;
            logical = self->_latestSize;
            self->_latest = nil;
            self->_queued = NO;
        }
        if (interrupted) [self.receiver capture:self image:nil size:logical];
        if (next) [self.receiver capture:self image:next size:logical];
    });
}

- (void)stream:(SCStream *)stream didOutputSampleBuffer:(CMSampleBufferRef)sample
        ofType:(SCStreamOutputType)type {
    if (type != SCStreamOutputTypeScreen) return;
    @autoreleasepool {
        NSArray *items = (__bridge NSArray *)CMSampleBufferGetSampleAttachmentsArray(sample,false);
        NSDictionary *info = items.firstObject;
        NSInteger status = [info[SCStreamFrameInfoStatus] integerValue];
        if (status == SCFrameStatusIdle) return;
        if (status != SCFrameStatusComplete && status != SCFrameStatusStarted) {
            [self submit:nil size:_initial];
            return;
        }
        CVPixelBufferRef buf = CMSampleBufferGetImageBuffer(sample);
        if (!buf) return;
        CGImageRef ref = NULL;
        if (VTCreateCGImageFromCVPixelBuffer(buf, NULL, &ref) != 0 || !ref) {
            [self report:nil];
            return;
        }
        SFSize logical = _initial;
        if (_window) {
            SFSize px = {CGImageGetWidth(ref), CGImageGetHeight(ref)};
            SFRect bounds = windowBounds(info, px, &logical);
            if (bounds.w != px.w || bounds.h != px.h) {
                CGImageRef trimmed = CGImageCreateWithImageInRect(ref, SFNative(bounds));
                CGImageRelease(ref);
                ref = trimmed;
            }
        }
        [self submit:(__bridge_transfer id)ref size:logical];
    }
}
@end
