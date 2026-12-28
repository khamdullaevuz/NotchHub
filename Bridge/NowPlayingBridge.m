// Loaded into /usr/bin/perl, which macOS still allows to read MediaRemote.
// Prints one JSON object per line whenever the now-playing state changes.
#import <Foundation/Foundation.h>
#import <dlfcn.h>
#import <unistd.h>

typedef void (*GetInfo)(dispatch_queue_t, void (^)(CFDictionaryRef));
typedef void (*GetPlaying)(dispatch_queue_t, void (^)(Boolean));
typedef void (*GetClient)(dispatch_queue_t, void (^)(id));
typedef void (*Register)(dispatch_queue_t);

static NSString *lastLine, *lastArtKey;

__attribute__((visibility("default"))) void np_stream(void) {
    @autoreleasepool {
        void *h = dlopen("/System/Library/PrivateFrameworks/MediaRemote.framework/MediaRemote", RTLD_NOW);
        if (!h) exit(2);
        GetInfo getInfo = dlsym(h, "MRMediaRemoteGetNowPlayingInfo");
        GetPlaying getPlaying = dlsym(h, "MRMediaRemoteGetNowPlayingApplicationIsPlaying");
        GetClient getClient = dlsym(h, "MRMediaRemoteGetNowPlayingClient");
        Register reg = dlsym(h, "MRMediaRemoteRegisterForNowPlayingNotifications");
        if (!getInfo || !getPlaying || !getClient) exit(3);
        dispatch_queue_t q = dispatch_get_main_queue();

        void (^emit)(void) = ^{
            getClient(q, ^(id client) {
                NSString *bid = nil;
                @try {
                    bid = [client valueForKey:@"parentApplicationBundleIdentifier"];
                    if (!bid.length) bid = [client valueForKey:@"bundleIdentifier"];
                } @catch (NSException *e) {}
                getPlaying(q, ^(Boolean playing) {
                    getInfo(q, ^(CFDictionaryRef ref) {
                        NSDictionary *d = (__bridge NSDictionary *)ref;
                        NSString *P = @"kMRMediaRemoteNowPlayingInfo";
                        id (^g)(NSString *) = ^id(NSString *k) { return d[[P stringByAppendingString:k]]; };
                        NSMutableDictionary *o = [NSMutableDictionary dictionary];
                        o[@"playing"] = @(playing != 0);
                        if (bid) o[@"bundle"] = bid;
                        for (NSString *k in @[@"Title", @"Artist", @"Album", @"Duration", @"ElapsedTime"]) {
                            id v = g(k);
                            if ([v isKindOfClass:NSNumber.class] && !isfinite([v doubleValue])) continue;
                            if (v) o[k.lowercaseString] = v;
                        }
                        NSDate *ts = g(@"Timestamp");
                        if ([ts isKindOfClass:NSDate.class]) o[@"timestamp"] = @(ts.timeIntervalSince1970);
                        NSData *art = g(@"ArtworkData");
                        NSString *artKey = [NSString stringWithFormat:@"%@|%@|%lu", o[@"title"], o[@"artist"], (unsigned long)art.length];
                        o[@"artkey"] = artKey;
                        NSData *j = [NSJSONSerialization dataWithJSONObject:o options:NSJSONWritingSortedKeys error:nil];
                        if (!j) return;
                        NSString *line = [[NSString alloc] initWithData:j encoding:NSUTF8StringEncoding];
                        if ([line isEqualToString:lastLine]) return;
                        lastLine = line;
                        if (art.length && ![artKey isEqualToString:lastArtKey]) {
                            o[@"artwork"] = [art base64EncodedStringWithOptions:0];
                            j = [NSJSONSerialization dataWithJSONObject:o options:0 error:nil];
                        }
                        lastArtKey = artKey;
                        fwrite(j.bytes, 1, j.length, stdout);
                        fputc('\n', stdout);
                        fflush(stdout);
                    });
                });
            });
        };

        if (reg) reg(q);
        for (NSString *n in @[@"kMRMediaRemoteNowPlayingInfoDidChangeNotification",
                              @"kMRMediaRemoteNowPlayingApplicationIsPlayingDidChangeNotification",
                              @"kMRMediaRemoteNowPlayingApplicationDidChangeNotification"]) {
            [NSNotificationCenter.defaultCenter addObserverForName:n object:nil queue:NSOperationQueue.mainQueue
                                                        usingBlock:^(NSNotification *x) { emit(); }];
        }
        emit();
        // Safety net for missed notifications, and exit when the app that started us is gone.
        dispatch_source_t t = dispatch_source_create(DISPATCH_SOURCE_TYPE_TIMER, 0, 0, q);
        dispatch_source_set_timer(t, dispatch_time(DISPATCH_TIME_NOW, 3 * NSEC_PER_SEC), 3 * NSEC_PER_SEC, NSEC_PER_SEC);
        dispatch_source_set_event_handler(t, ^{ if (getppid() == 1) exit(0); emit(); });
        dispatch_resume(t);
        CFRunLoopRun();
    }
}
