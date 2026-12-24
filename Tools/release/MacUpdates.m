// Unity owns the UI and stages the ZIP. Sparkle owns feed validation, extraction,
// authorization and relaunch. All calls and driver callbacks run on the main thread.
#import <Cocoa/Cocoa.h>
#import <Sparkle/Sparkle.h>

typedef void (^Answer)(SPUUserUpdateChoice);
@interface CQDriver : NSObject <SPUUserDriver, SPUUpdaterDelegate>
@property SPUUpdater *updater;
@property(copy) Answer offer, ready;
@property(copy) NSURL *archive;
@property(copy) NSData *event;
@end

@implementation CQDriver
- (void)send:(NSDictionary *)value {
    NSMutableData *json = [[NSJSONSerialization dataWithJSONObject:value options:0 error:nil] mutableCopy];
    [json appendBytes:"" length:1];
    self.event = json;
}
- (void)fail:(NSString *)message {
    self.ready = self.offer = nil;
    self.archive = nil;
    [self send:@{@"error":message}];
}
- (void)check {
    NSNumber *readOnly = nil;
    [NSBundle.mainBundle.bundleURL getResourceValue:&readOnly forKey:NSURLVolumeIsReadOnlyKey error:nil];
    if (readOnly.boolValue) {
        [self fail:@"Move Cat Quest to Applications and open it there to update."];
        return;
    }
    if (!self.updater) {
        NSBundle *app = NSBundle.mainBundle;
        self.updater = [[SPUUpdater alloc] initWithHostBundle:app applicationBundle:app userDriver:self delegate:self];
        NSError *error = nil;
        if (![self.updater startUpdater:&error]) {
            self.updater = nil;
            [self fail:error.localizedDescription ?: @"Updater could not start."];
            return;
        }
    }
    if (self.updater.sessionInProgress || !self.updater.canCheckForUpdates) {
        [self fail:@"Previous check still finishing. Please retry."];
        return;
    }
    [self.updater checkForUpdates];
}
- (void)showUpdateFoundWithAppcastItem:(SUAppcastItem *)item state:(SPUUserUpdateState *)state reply:(Answer)reply {
    NSString *sha = item.propertiesDictionary[@"enclosure"][@"sha256"];
    if (state.stage != SPUUserUpdateStageNotDownloaded || ![sha isKindOfClass:NSString.class] ||
        !item.fileURL || item.informationOnlyUpdate || ![item.versionString isEqual:item.displayVersionString]) {
        reply(SPUUserUpdateChoiceDismiss);
        [self fail:@"Unsupported Mac update. Please check the release."];
        return;
    }
    self.offer = reply;
    [self send:@{@"version":item.versionString, @"notes":item.itemDescription ?: @"",
                 @"url":item.fileURL.absoluteString, @"size":@(item.contentLength), @"sha256":sha}];
}
- (void)updater:(SPUUpdater *)updater willDownloadUpdate:(SUAppcastItem *)item withRequest:(NSMutableURLRequest *)request {
    // Use the staged file only after explicit confirmation. Sparkle still checks
    // its EdDSA signature against the signed appcast before extraction.
    request.URL = self.archive;
}
- (void)showReadyToInstallAndRelaunch:(Answer)reply {
    self.ready = reply;
    [self send:@{@"authorized":@YES}];
}
- (void)showUpdaterError:(NSError *)error acknowledgement:(void (^)(void))ack {
    NSLog(@"Sparkle update failed: %@",error);
    [self fail:error.localizedDescription];
    ack();
}
- (void)showUpdateNotFoundWithError:(NSError *)error acknowledgement:(void (^)(void))ack {
    [self send:@{@"current":@YES}];
    ack();
}
- (void)updater:(SPUUpdater *)updater didFinishUpdateCycleForUpdateCheck:(SPUUpdateCheck)check error:(NSError *)error {
    if (self.archive && !self.ready) [self fail:error.localizedDescription ?: @"Installation cancelled."];
}
- (void)showUpdatePermissionRequest:(SPUUpdatePermissionRequest *)request reply:(void (^)(SUUpdatePermissionResponse *))reply {
    reply([[SUUpdatePermissionResponse alloc] initWithAutomaticUpdateChecks:NO sendSystemProfile:NO]);
}
- (void)showUserInitiatedUpdateCheckWithCancellation:(void (^)(void))cancel {}
- (void)showUpdateReleaseNotesWithDownloadData:(SPUDownloadData *)data {}
- (void)showUpdateReleaseNotesFailedToDownloadWithError:(NSError *)error {}
- (void)showDownloadInitiatedWithCancellation:(void (^)(void))cancel {}
- (void)showDownloadDidReceiveExpectedContentLength:(uint64_t)length {}
- (void)showDownloadDidReceiveDataOfLength:(uint64_t)length {}
- (void)showDownloadDidStartExtractingUpdate {}
- (void)showExtractionReceivedProgress:(double)value {}
- (void)showInstallingUpdateWithApplicationTerminated:(BOOL)done retryTerminatingApplication:(void (^)(void))retry {}
- (void)showUpdateInstalledAndRelaunched:(BOOL)relaunched acknowledgement:(void (^)(void))ack { ack(); }
- (void)dismissUpdateInstallation {}
@end

static CQDriver *driver;
void CQCheck(void) {
    if (!driver) driver = [CQDriver new];
    driver.event = nil;
    [driver check];
}
const char *CQPoll(void) { return driver.event.bytes; }
void CQClear(void) { driver.event = nil; }
void CQPrepare(const char *path) {
    Answer offer = driver.offer;
    if (!offer) { [driver fail:@"Update expired. Check again."]; return; }
    driver.archive = [NSURL URLWithString:@(path)];
    driver.offer = nil;
    offer(SPUUserUpdateChoiceInstall);
}
void CQFinish(int install) {
    BOOL prepared = driver.ready != nil;
    Answer reply = driver.ready ?: driver.offer;
    driver.ready = driver.offer = nil;
    driver.archive = nil;
    if (reply) reply(install ? SPUUserUpdateChoiceInstall :
        (prepared ? SPUUserUpdateChoiceSkip : SPUUserUpdateChoiceDismiss));
}
