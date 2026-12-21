#import <Foundation/Foundation.h>
#import <UIKit/UIKit.h>
#import "UnityInterface.h"
#import "UnityAppController.h"

#if __has_include(<GoogleSignIn/GoogleSignIn.h>)
#import <GoogleSignIn/GoogleSignIn.h>
#define CQ_HAS_GOOGLE 1
#endif

extern "C" void CQGoogleStart(const char *recipient, const char *request, const char *challenge) {
    NSString *receiver = [NSString stringWithUTF8String:recipient];
    NSString *identifier = [NSString stringWithUTF8String:request];
    NSString *nonce = [NSString stringWithUTF8String:challenge];
    void (^finish)(NSString *) = ^(NSString *reply) {
        NSString *message = [NSString stringWithFormat:@"%@|%@", identifier, reply];
        UnitySendMessage(receiver.UTF8String, "OnGoogleSignIn", message.UTF8String);
    };
#if CQ_HAS_GOOGLE
    dispatch_async(dispatch_get_main_queue(), ^{
        [[GIDSignIn sharedInstance] signInWithPresentingViewController:UnityGetGLViewController()
            hint:nil additionalScopes:nil nonce:nonce
            completion:^(GIDSignInResult *result, NSError *error) {
                NSString *token = result.user.idToken.tokenString;
                finish(token ?: (error.code == kGIDSignInErrorCodeCanceled ? @"cancel" : @"failed"));
            }];
    });
#else
    finish(@"unavailable");
#endif
}

extern "C" void CQGoogleUrl(const char *url) {
#if CQ_HAS_GOOGLE
    NSString *callback = [NSString stringWithUTF8String:url];
    dispatch_async(dispatch_get_main_queue(), ^{
        [[GIDSignIn sharedInstance] handleURL:[NSURL URLWithString:callback]];
    });
#endif
}

extern "C" void CQGoogleForget() {
#if CQ_HAS_GOOGLE
    [[GIDSignIn sharedInstance] signOut];
#endif
}
