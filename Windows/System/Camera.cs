using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;

namespace NotchHub;

/// Live camera picture for the mirror. Runs only between Start and Stop.
static class Camera
{
    public static WriteableBitmap? Picture { get; private set; }
    public static string? Problem { get; private set; }
    public static bool Starting { get; private set; }
    public static event Action? Changed;
    private static MediaCapture? capture;
    private static MediaFrameReader? reader;
    private static int turn, drawing;
    private static byte[] pixels = [];

    public static async void Start()
    {
        if (capture is not null || Starting) return;
        var mine = ++turn;
        Problem = null; Starting = true; Changed?.Invoke();
        MediaCapture? c = null; MediaFrameReader? r = null;
        try
        {
            c = new MediaCapture();
            await c.InitializeAsync(new MediaCaptureInitializationSettings { StreamingCaptureMode = StreamingCaptureMode.Video, MemoryPreference = MediaCaptureMemoryPreference.Cpu });
            var source = c.FrameSources.Values.FirstOrDefault(s => s.Info.SourceKind == MediaFrameSourceKind.Color)
                ?? throw new InvalidOperationException("no colour source");
            // Small and smooth is plenty for a mirror, and keeps the processor cool.
            var format = source.SupportedFormats.Where(f => f.VideoFormat.Width is >= 640 and <= 1280)
                .OrderBy(f => Math.Abs((int)f.VideoFormat.Width - 960)).ThenByDescending(f => (double)f.FrameRate.Numerator / f.FrameRate.Denominator).FirstOrDefault();
            if (format is not null) await source.SetFormatAsync(format);
            r = await c.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Bgra8);
            r.FrameArrived += (s, _) => OnFrame(s, mine);
            await r.StartAsync();
        }
        catch (Exception e)
        {
            Problem = e is UnauthorizedAccessException ? "Kameraga ruxsat yo'q. Sozlamalar › Maxfiylik › Kamera bo'limida yoqing" : "Kamera topilmadi yoki band";
            if (e is not UnauthorizedAccessException) Log.Write(e);
        }
        if (mine == turn) Starting = false;
        // The tab may have been closed while the camera was waking up.
        if (mine != turn || Problem is not null) Release(c, r); else { capture = c; reader = r; }
        Changed?.Invoke();
    }

    public static void Stop()
    {
        turn++;
        Release(capture, reader);
        capture = null; reader = null; Picture = null; Problem = null; Starting = false;
        Changed?.Invoke();
    }

    private static async void Release(MediaCapture? c, MediaFrameReader? r)
    {
        try { if (r is not null) { await r.StopAsync(); r.Dispose(); } c?.Dispose(); } catch (Exception e) { Log.Write(e); }
    }

    private static void OnFrame(MediaFrameReader r, int mine)
    {
        // Skip frames while the last one is still on its way to the screen.
        if (Interlocked.CompareExchange(ref drawing, 1, 0) != 0) return;
        var posted = false;
        try
        {
            using var frame = r.TryAcquireLatestFrame();
            using var raw = frame?.VideoMediaFrame?.SoftwareBitmap;
            if (raw is null) return;
            using var bgra = SoftwareBitmap.Convert(raw, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore);
            int w = bgra.PixelWidth, h = bgra.PixelHeight;
            if (pixels.Length != w * h * 4) pixels = new byte[w * h * 4];
            bgra.CopyToBuffer(pixels.AsBuffer());
            posted = true;
            Ui.Post(() =>
            {
                try
                {
                    if (mine != turn) return;
                    var fresh = Picture is null || Picture.PixelWidth != w || Picture.PixelHeight != h;
                    if (fresh) Picture = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
                    Picture!.WritePixels(new(0, 0, w, h), pixels, w * 4, 0);
                    if (fresh) Changed?.Invoke();
                }
                finally { Volatile.Write(ref drawing, 0); }
            });
        }
        catch (Exception e) { Log.Write(e); }
        finally { if (!posted) Volatile.Write(ref drawing, 0); }
    }
}
