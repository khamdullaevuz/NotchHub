using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace NotchHub;

/// What is playing, from the same Windows service that feeds the volume flyout.
static class Media
{
    public static string Title { get; private set; } = "";
    public static string Artist { get; private set; } = "";
    public static string App { get; private set; } = "";
    public static bool Playing { get; private set; }
    public static double Duration { get; private set; }
    public static BitmapSource? Art { get; private set; }
    public static Color Tint { get; private set; } = Colors.White;
    public static bool HasTrack => Title.Length > 0;
    public static event Action? Changed;

    private static Manager? manager;
    private static Session? session;
    private static double position, rate = 1;
    private static DateTimeOffset stamp;
    private static int turn;

    public static double Elapsed => Math.Clamp(position + (Playing ? (DateTimeOffset.Now - stamp).TotalSeconds * rate : 0), 0, Duration > 0 ? Duration : double.MaxValue);

    public static async void Start()
    {
        try
        {
            manager = await Manager.RequestAsync();
            manager.CurrentSessionChanged += (_, _) => Ui.Post(Attach);
            Attach();
        }
        catch (Exception e) { Log.Write(e); }   // some Windows editions ship without the media service
    }

    private static void Attach()
    {
        try
        {
            if (session is not null)
            {
                session.MediaPropertiesChanged -= OnTrack; session.PlaybackInfoChanged -= OnState; session.TimelinePropertiesChanged -= OnTime;
            }
            session = manager?.GetCurrentSession();
            if (session is null) { turn++; Title = Artist = App = ""; Art = null; Playing = false; Duration = 0; Changed?.Invoke(); return; }
            session.MediaPropertiesChanged += OnTrack; session.PlaybackInfoChanged += OnState; session.TimelinePropertiesChanged += OnTime;
            App = NameOf(session.SourceAppUserModelId);
            ReadState(); ReadTime(); ReadTrack();
        }
        catch (Exception e) { Log.Write(e); }   // the player may quit at any moment
    }

    private static void OnTrack(Session s, MediaPropertiesChangedEventArgs e) => Ui.Post(ReadTrack);
    private static void OnState(Session s, PlaybackInfoChangedEventArgs e) => Ui.Post(() => { ReadState(); ReadTime(); });
    private static void OnTime(Session s, TimelinePropertiesChangedEventArgs e) => Ui.Post(ReadTime);

    private static void ReadState()
    {
        try
        {
            if (session?.GetPlaybackInfo() is not { } p) return;
            Playing = p.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            rate = p.PlaybackRate is > 0 and var r ? r : 1;
        }
        catch (Exception e) { Log.Write(e); }
        Changed?.Invoke();
    }

    private static void ReadTime()
    {
        try
        {
            if (session?.GetTimelineProperties() is not { } t) return;
            position = (t.Position - t.StartTime).TotalSeconds;
            Duration = Math.Max(0, (t.EndTime - t.StartTime).TotalSeconds);
            // Players that never report a time leave the year 1601 here.
            stamp = t.LastUpdatedTime.Year > 2000 ? t.LastUpdatedTime : DateTimeOffset.Now;
        }
        catch (Exception e) { Log.Write(e); }
        Changed?.Invoke();
    }

    private static async void ReadTrack()
    {
        var mine = ++turn;
        try
        {
            if (session is not { } s) return;
            var p = await s.TryGetMediaPropertiesAsync();
            if (mine != turn || p is null) return;
            Title = p.Title ?? ""; Artist = p.Artist ?? "";
            Changed?.Invoke();
            BitmapSource? art = null; var tint = Colors.White;
            if (p.Thumbnail is { } file)
            {
                using var stream = (await file.OpenReadAsync()).AsStreamForRead();
                var m = new MemoryStream(); await stream.CopyToAsync(m);
                (art, tint) = await Task.Run(() => Decode(m));
            }
            if (mine != turn) return;
            Art = art; Tint = tint;
        }
        catch (Exception e) { Log.Write(e); }
        if (mine == turn) Changed?.Invoke();
    }

    private static (BitmapSource?, Color) Decode(MemoryStream m)
    {
        if (m.Length == 0) return (null, Colors.White);
        m.Position = 0;
        var b = new BitmapImage();
        b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelHeight = 320; b.StreamSource = m; b.EndInit(); b.Freeze();
        // Average colour, lifted so it stays visible on black.
        var small = new FormatConvertedBitmap(new TransformedBitmap(b, new ScaleTransform(12.0 / b.PixelWidth, 12.0 / b.PixelHeight)), PixelFormats.Bgr32, null, 0);
        var px = new byte[small.PixelWidth * small.PixelHeight * 4]; small.CopyPixels(px, small.PixelWidth * 4, 0);
        double r = 0, g = 0, l = 0; for (var i = 0; i < px.Length; i += 4) { l += px[i]; g += px[i + 1]; r += px[i + 2]; }
        var k = 220 / Math.Max(1, Math.Max(r, Math.Max(g, l)) / (px.Length / 4)) / (px.Length / 4);
        return (b, Color.FromRgb((byte)Math.Min(255, r * k), (byte)Math.Min(255, g * k), (byte)Math.Min(255, l * k)));
    }

    /// "Spotify.exe" → "Spotify"; store apps are asked for their display name.
    private static string NameOf(string id)
    {
        if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            var n = Path.GetFileNameWithoutExtension(id);
            return n.ToLowerInvariant() switch { "chrome" => "Google Chrome", "msedge" => "Microsoft Edge", "vlc" => "VLC", _ => n.Length > 1 ? char.ToUpper(n[0]) + n[1..] : n };
        }
        try { if (Windows.ApplicationModel.AppInfo.GetFromAppUserModelId(id)?.DisplayInfo.DisplayName is { Length: > 0 } n) return n; } catch (Exception) { }
        return id.Split('!')[^1].Split('.')[0];
    }

    private static async void Send(Func<Session, Task> act) { try { if (session is { } s) await act(s); } catch (Exception e) { Log.Write(e); } }
    public static void Toggle() => Send(async s => await s.TryTogglePlayPauseAsync());
    public static void Next() => Send(async s => await s.TrySkipNextAsync());
    public static void Previous() => Send(async s => await s.TrySkipPreviousAsync());
    public static void Seek(double t)
    {
        position = t; stamp = DateTimeOffset.Now; Changed?.Invoke();
        Send(async s => await s.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(t).Ticks));
    }

    public static void OpenApp() => Send(s =>
    {
        var id = s.SourceAppUserModelId;
        if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !id.Contains('!'))
        {
            var name = Path.GetFileNameWithoutExtension(id);
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    if (p.MainWindowHandle == 0 || !name.StartsWith(p.ProcessName, StringComparison.OrdinalIgnoreCase)) continue;
                    if (Native.IsIconic(p.MainWindowHandle)) Native.ShowWindow(p.MainWindowHandle, 9);
                    Native.SetForegroundWindow(p.MainWindowHandle);
                    break;
                }
        }
        else Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { @"shell:AppsFolder\" + id } });
        return Task.CompletedTask;
    });
}

static class Log
{
    /// Last problems only, for bug reports. Never holds clipboard content.
    public static void Write(Exception e)
    {
        try
        {
            var f = new FileInfo(Store.At("error.log"));
            if (f.Exists && f.Length > 200_000) f.Delete();
            File.AppendAllText(f.FullName, $"{DateTime.Now:s} {e}\n\n");
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }
}
