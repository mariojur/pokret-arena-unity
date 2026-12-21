// The iPhone's camera (AVFoundation) and Apple Vision's body pose for up to two people, for VisionBodySource.cs.
// The camera belongs to the app and not to a Unity scene. Late pictures are dropped, never queued.
// Design: Docs/ios-native-tracking.md

#import <AVFoundation/AVFoundation.h>
#import <CoreMedia/CoreMedia.h>
#import <CoreVideo/CoreVideo.h>
#import <ImageIO/ImageIO.h>
#import <UIKit/UIKit.h>
#import <Vision/Vision.h>
#include <atomic>
#include <string.h>

#if !__has_feature(objc_arc)
#error PokretCamera.mm needs -fobjc-arc (set in its import settings)
#endif

namespace
{
    const int kMaxPeople = 2, kPoints = 19, kValues = kMaxPeople * kPoints * 3;

    /// One finished picture. Written by the camera queue, read by Unity's main thread.
    struct Result
    {
        float points[kValues];
        int people;
        double captured;   // seconds on the host clock
        double processing; // milliseconds in Vision
    };

    Result gResult;
    /// Odd while the result is being written; the reader copies again when it changed meanwhile.
    std::atomic<unsigned> gSequence(0);
    unsigned gRead = 0;

    std::atomic<int> gPictures(0), gDropped(0), gInterruptions(0), gErrors(0), gRunning(0);
    std::atomic<bool> gTurned(false);

    double HostSeconds()
    {
        return CMTimeGetSeconds(CMClockGetTime(CMClockGetHostTimeClock()));
    }
}

@interface PokretCamera : NSObject <AVCaptureVideoDataOutputSampleBufferDelegate>
- (BOOL)startWithCamera:(int)camera;
- (void)stop;
- (CVPixelBufferRef)copyPicture CF_RETURNS_RETAINED;
@end

@implementation PokretCamera
{
    AVCaptureSession *_session;
    dispatch_queue_t _queue;
    VNDetectHumanBodyPoseRequest *_request;
    NSArray<VNHumanBodyPoseObservationJointName> *_names;
    CVPixelBufferRef _picture;
    NSObject *_pictureLock;
    BOOL _wanted;
}

- (instancetype)init
{
    self = [super init];
    if (self)
    {
        _queue = dispatch_queue_create("pokret.camera", dispatch_queue_attr_make_with_qos_class(DISPATCH_QUEUE_SERIAL, QOS_CLASS_USER_INTERACTIVE, 0));
        _pictureLock = [[NSObject alloc] init];
        _picture = NULL;
        // The order VisionBodySource.cs expects.
        _names = @[
            VNHumanBodyPoseObservationJointNameNose,
            VNHumanBodyPoseObservationJointNameLeftEye, VNHumanBodyPoseObservationJointNameRightEye,
            VNHumanBodyPoseObservationJointNameLeftEar, VNHumanBodyPoseObservationJointNameRightEar,
            VNHumanBodyPoseObservationJointNameLeftShoulder, VNHumanBodyPoseObservationJointNameRightShoulder,
            VNHumanBodyPoseObservationJointNameLeftElbow, VNHumanBodyPoseObservationJointNameRightElbow,
            VNHumanBodyPoseObservationJointNameLeftWrist, VNHumanBodyPoseObservationJointNameRightWrist,
            VNHumanBodyPoseObservationJointNameLeftHip, VNHumanBodyPoseObservationJointNameRightHip,
            VNHumanBodyPoseObservationJointNameLeftKnee, VNHumanBodyPoseObservationJointNameRightKnee,
            VNHumanBodyPoseObservationJointNameLeftAnkle, VNHumanBodyPoseObservationJointNameRightAnkle,
            VNHumanBodyPoseObservationJointNameNeck, VNHumanBodyPoseObservationJointNameRoot
        ];
    }
    return self;
}

- (void)dealloc
{
    [[NSNotificationCenter defaultCenter] removeObserver:self];
    if (_picture) CVPixelBufferRelease(_picture);
}

/// 0 rear ultra-wide, 1 rear wide, 2 front; the wide camera when the phone has no ultra-wide.
- (AVCaptureDevice *)deviceFor:(int)camera
{
    AVCaptureDevicePosition position = camera == 2 ? AVCaptureDevicePositionFront : AVCaptureDevicePositionBack;
    AVCaptureDevice *device = nil;
    if (camera == 0) device = [AVCaptureDevice defaultDeviceWithDeviceType:AVCaptureDeviceTypeBuiltInUltraWideCamera mediaType:AVMediaTypeVideo position:position];
    if (!device) device = [AVCaptureDevice defaultDeviceWithDeviceType:AVCaptureDeviceTypeBuiltInWideAngleCamera mediaType:AVMediaTypeVideo position:position];
    return device;
}

- (BOOL)startWithCamera:(int)camera
{
    if ([AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeVideo] != AVAuthorizationStatusAuthorized) return NO;
    [self stop];

    AVCaptureDevice *device = [self deviceFor:camera];
    if (!device) return NO;
    NSError *error = nil;
    AVCaptureDeviceInput *input = [AVCaptureDeviceInput deviceInputWithDevice:device error:&error];
    if (!input) return NO;

    AVCaptureSession *session = [[AVCaptureSession alloc] init];
    [session beginConfiguration];
    if ([session canSetSessionPreset:AVCaptureSessionPreset1280x720]) session.sessionPreset = AVCaptureSessionPreset1280x720;
    if (![session canAddInput:input]) { [session commitConfiguration]; return NO; }
    [session addInput:input];

    AVCaptureVideoDataOutput *output = [[AVCaptureVideoDataOutput alloc] init];
    output.alwaysDiscardsLateVideoFrames = YES;
    output.videoSettings = @{ (NSString *)kCVPixelBufferPixelFormatTypeKey : @(kCVPixelFormatType_420YpCbCr8BiPlanarFullRange) };
    [output setSampleBufferDelegate:self queue:_queue];
    if (![session canAddOutput:output]) { [session commitConfiguration]; return NO; }
    [session addOutput:output];
    [session commitConfiguration];

    if ([device lockForConfiguration:&error])
    {
        // 30 pictures a second, only when this format can do it: a wrong value would throw.
        for (AVFrameRateRange *range in device.activeFormat.videoSupportedFrameRateRanges)
            if (range.minFrameRate <= 30.0 && range.maxFrameRate >= 30.0)
            {
                device.activeVideoMinFrameDuration = CMTimeMake(1, 30);
                device.activeVideoMaxFrameDuration = CMTimeMake(1, 30);
                break;
            }
        [device unlockForConfiguration];
    }

    _request = [[VNDetectHumanBodyPoseRequest alloc] init];
    _session = session;
    _wanted = YES;
    NSNotificationCenter *center = [NSNotificationCenter defaultCenter];
    [center addObserver:self selector:@selector(interrupted:) name:AVCaptureSessionWasInterruptedNotification object:session];
    [center addObserver:self selector:@selector(resumed:) name:AVCaptureSessionInterruptionEndedNotification object:session];
    [center addObserver:self selector:@selector(failed:) name:AVCaptureSessionRuntimeErrorNotification object:session];
    [center addObserver:self selector:@selector(foreground:) name:UIApplicationDidBecomeActiveNotification object:nil];
    [self run];
    return YES;
}

/// startRunning blocks until the camera runs, so it is never called on Unity's thread.
- (void)run
{
    AVCaptureSession *session = _session;
    if (!session || !_wanted) return;
    dispatch_async(_queue, ^{
        if (!session.isRunning) [session startRunning];
        gRunning.store(session.isRunning ? 1 : 0);
    });
}

- (void)stop
{
    _wanted = NO;
    [[NSNotificationCenter defaultCenter] removeObserver:self];
    AVCaptureSession *session = _session;
    _session = nil;
    if (session) dispatch_sync(_queue, ^{ if (session.isRunning) [session stopRunning]; });
    gRunning.store(0);
    @synchronized (_pictureLock)
    {
        if (_picture) { CVPixelBufferRelease(_picture); _picture = NULL; }
    }
}

- (void)interrupted:(NSNotification *)note { gInterruptions.fetch_add(1); gRunning.store(0); }
- (void)resumed:(NSNotification *)note { [self run]; }
- (void)failed:(NSNotification *)note { gErrors.fetch_add(1); gRunning.store(0); [self run]; }
- (void)foreground:(NSNotification *)note { [self run]; }

- (void)captureOutput:(AVCaptureOutput *)output didDropSampleBuffer:(CMSampleBufferRef)sample fromConnection:(AVCaptureConnection *)connection
{
    gDropped.fetch_add(1);
}

- (void)captureOutput:(AVCaptureOutput *)output didOutputSampleBuffer:(CMSampleBufferRef)sample fromConnection:(AVCaptureConnection *)connection
{
    CVPixelBufferRef pixels = CMSampleBufferGetImageBuffer(sample);
    if (!pixels) return;
    gPictures.fetch_add(1);
    gRunning.store(1);
    @synchronized (_pictureLock)
    {
        // Only the newest picture is kept, for the preview and the hand reader.
        if (_picture) CVPixelBufferRelease(_picture);
        _picture = CVPixelBufferRetain(pixels);
    }

    Result next;
    memset(&next, 0, sizeof(next));
    next.captured = CMTimeGetSeconds(CMSampleBufferGetPresentationTimeStamp(sample));
    double began = HostSeconds();
    @autoreleasepool
    {
        CGImagePropertyOrientation orientation = gTurned.load() ? kCGImagePropertyOrientationDown : kCGImagePropertyOrientationUp;
        VNImageRequestHandler *handler = [[VNImageRequestHandler alloc] initWithCVPixelBuffer:pixels orientation:orientation options:@{}];
        NSError *error = nil;
        if (![handler performRequests:@[ _request ] error:&error]) { gErrors.fetch_add(1); return; }
        // The two people seen best.
        NSArray<VNHumanBodyPoseObservation *> *found = [_request.results sortedArrayUsingComparator:^NSComparisonResult(VNHumanBodyPoseObservation *a, VNHumanBodyPoseObservation *b) {
            return a.confidence > b.confidence ? NSOrderedAscending : a.confidence < b.confidence ? NSOrderedDescending : NSOrderedSame;
        }];
        for (VNHumanBodyPoseObservation *person in found)
        {
            if (next.people >= kMaxPeople) break;
            NSDictionary<VNHumanBodyPoseObservationJointName, VNRecognizedPoint *> *points = [person recognizedPointsForJointsGroupName:VNHumanBodyPoseObservationJointsGroupNameAll error:&error];
            if (!points) continue;
            float *to = next.points + next.people * kPoints * 3;
            for (int i = 0; i < kPoints; i++)
            {
                VNRecognizedPoint *point = points[_names[i]];
                // 0..1, x to the right and y down, as the camera sees it.
                to[i * 3] = point ? (float)point.location.x : 0.0f;
                to[i * 3 + 1] = point ? 1.0f - (float)point.location.y : 0.0f;
                to[i * 3 + 2] = point ? point.confidence : 0.0f;
            }
            next.people++;
        }
    }
    next.processing = (HostSeconds() - began) * 1000.0;

    gSequence.fetch_add(1, std::memory_order_acq_rel);
    std::atomic_thread_fence(std::memory_order_release);
    memcpy(&gResult, &next, sizeof(Result));
    std::atomic_thread_fence(std::memory_order_release);
    gSequence.fetch_add(1, std::memory_order_acq_rel);
}

- (CVPixelBufferRef)copyPicture
{
    @synchronized (_pictureLock) { return _picture ? CVPixelBufferRetain(_picture) : NULL; }
}
@end

static PokretCamera *gCamera = nil;

extern "C"
{
    int pokret_start(int camera)
    {
        if (!gCamera) gCamera = [[PokretCamera alloc] init];
        gRead = gSequence.load();
        return [gCamera startWithCamera:camera] ? 1 : 0;
    }

    void pokret_stop() { [gCamera stop]; }

    /// The phone lies the other way round: pictures are turned by half a turn.
    void pokret_turn(int turned) { gTurned.store(turned != 0); }

    /// People in the newest picture with their points (x, y, confidence), or -1 when there is no new picture.
    /// times: age of the picture and time in Vision, in milliseconds.
    int pokret_latest(float *points, int capacity, float *times)
    {
        if (capacity < kValues) return -1;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            unsigned before = gSequence.load(std::memory_order_acquire);
            if (before == gRead) return -1;
            if (before & 1u) continue;
            Result copy;
            memcpy(&copy, &gResult, sizeof(Result));
            std::atomic_thread_fence(std::memory_order_acquire);
            if (gSequence.load(std::memory_order_acquire) != before) continue;
            gRead = before;
            memcpy(points, copy.points, sizeof(copy.points));
            times[0] = (float)((HostSeconds() - copy.captured) * 1000.0);
            times[1] = (float)copy.processing;
            return copy.people;
        }
        return -1;
    }

    /// Part of the newest picture (shares of its width and height, top left first) as RGBA rows, top row first.
    int pokret_picture(float left, float top, float width, float height, unsigned char *rgba, int outWidth, int outHeight)
    {
        if (!gCamera || outWidth < 2 || outHeight < 2) return 0;
        CVPixelBufferRef pixels = [gCamera copyPicture];
        if (!pixels) return 0;
        int done = 0;
        if (CVPixelBufferGetPlaneCount(pixels) == 2 && CVPixelBufferLockBaseAddress(pixels, kCVPixelBufferLock_ReadOnly) == kCVReturnSuccess)
        {
            const unsigned char *luma = (const unsigned char *)CVPixelBufferGetBaseAddressOfPlane(pixels, 0);
            const unsigned char *chroma = (const unsigned char *)CVPixelBufferGetBaseAddressOfPlane(pixels, 1);
            size_t lumaRow = CVPixelBufferGetBytesPerRowOfPlane(pixels, 0), chromaRow = CVPixelBufferGetBytesPerRowOfPlane(pixels, 1);
            int w = (int)CVPixelBufferGetWidth(pixels), h = (int)CVPixelBufferGetHeight(pixels);
            bool turned = gTurned.load();
            for (int y = 0; y < outHeight; y++)
                for (int x = 0; x < outWidth; x++)
                {
                    int sx = (int)((left + width * (x + 0.5f) / outWidth) * w), sy = (int)((top + height * (y + 0.5f) / outHeight) * h);
                    unsigned char *to = rgba + (y * outWidth + x) * 4;
                    to[3] = 255;
                    if (sx < 0 || sy < 0 || sx >= w || sy >= h) { to[0] = to[1] = to[2] = 0; continue; }
                    if (turned) { sx = w - 1 - sx; sy = h - 1 - sy; }
                    float l = luma[sy * lumaRow + sx];
                    const unsigned char *c = chroma + (sy / 2) * chromaRow + (sx / 2) * 2;
                    float cb = c[0] - 128.0f, cr = c[1] - 128.0f;
                    float rgb[3] = { l + 1.402f * cr, l - 0.344f * cb - 0.714f * cr, l + 1.772f * cb };
                    for (int i = 0; i < 3; i++) to[i] = (unsigned char)(rgb[i] < 0.0f ? 0.0f : rgb[i] > 255.0f ? 255.0f : rgb[i]);
                }
            CVPixelBufferUnlockBaseAddress(pixels, kCVPixelBufferLock_ReadOnly);
            done = 1;
        }
        CVPixelBufferRelease(pixels);
        return done;
    }

    /// Pictures, dropped pictures, interruptions, errors, running.
    void pokret_stats(int *values)
    {
        values[0] = gPictures.load();
        values[1] = gDropped.load();
        values[2] = gInterruptions.load();
        values[3] = gErrors.load();
        values[4] = gRunning.load();
    }
}
