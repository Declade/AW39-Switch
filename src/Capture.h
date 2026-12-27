#pragma once
#import "Platform.h"

@class SFCapture;
@protocol SFReceiver <NSObject>
- (void)capture:(SFCapture *)capture image:(id)image size:(SFSize)size;
- (void)capture:(SFCapture *)capture failed:(NSString *)message;
@end

@interface SFCapture : NSObject <SCStreamOutput, SCStreamDelegate>
@property(nonatomic,weak) id<SFReceiver> receiver;
- (void)start:(SCContentFilter *)filter window:(BOOL)window;
- (void)stop;
@end
