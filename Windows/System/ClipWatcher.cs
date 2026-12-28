using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NotchHub;

/// Reads and writes the clipboard on its own thread: the program that owns the data may answer slowly,
/// and the panel must not wait for it.
static class ClipWatcher
{
    private const string Mark = "NotchHub.Item";   // on what we copied ourselves; holds the item's key
    private static Dispatcher? worker;
    private static HwndSource? window;
    private static uint concealed, ignore;

    public static void Start()
    {
        var ready = new ManualResetEventSlim();
        var t = new Thread(() =>
        {
            worker = Dispatcher.CurrentDispatcher;
            // Password managers put these on secrets; never record them.
            concealed = Native.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
            ignore = Native.RegisterClipboardFormat("Clipboard Viewer Ignore");
            window = new HwndSource(new HwndSourceParameters("NotchHub clipboard") { ParentWindow = -3, WindowStyle = 0 });
            window.AddHook(Hook);
            Native.AddClipboardFormatListener(window.Handle);
            ready.Set();
            Dispatcher.Run();
        }) { IsBackground = true, Name = "clipboard" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        ready.Wait();
    }

    private static IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x31D)   // WM_CLIPBOARDUPDATE
        {
            var app = Native.AppName(Native.GetForegroundWindow());
            // One copy often sends several messages; read once, after the last.
            pending?.Stop();
            pending = new DispatcherTimer(TimeSpan.FromMilliseconds(80), DispatcherPriority.Normal, (s, _) => { ((DispatcherTimer)s!).Stop(); Read(app, 5); }, worker!);
        }
        return 0;
    }
    private static DispatcherTimer? pending;

    private static void Read(string app, int tries)
    {
        if (!Settings.Current.RecordClipboard) return;
        if (Native.IsClipboardFormatAvailable(concealed) || Native.IsClipboardFormatAvailable(ignore)) return;
        try
        {
            var d = Clipboard.GetDataObject();
            if (d is null) return;
            if (Bytes(d, "CanIncludeInClipboardHistory") is { Length: >= 4 } b && BitConverter.ToInt32(b) == 0) return;
            if (Bytes(d, Mark) is { } mine) { var key = Encoding.UTF8.GetString(mine); Ui.Post(() => ClipStore.Reuse(key)); return; }

            if (d.GetDataPresent(DataFormats.FileDrop) && d.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
                Add(ClipItem.OfFiles(files, app));
            else if (d.GetDataPresent(DataFormats.UnicodeText) && d.GetData(DataFormats.UnicodeText) is string s && !string.IsNullOrWhiteSpace(s))
            {
                if (s.Length < 1_000_000) Add(ClipItem.OfText(s, app));
            }
            else if (Bytes(d, "PNG") is { Length: > 0 } png) AddImage(png, app);
            else if (d.GetDataPresent(DataFormats.Bitmap) && Clipboard.GetImage() is { } image)
            {
                // Plain bitmaps carry no usable transparency; keeping it can turn the whole picture invisible.
                AddImage(Encode(new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0)), app);
            }
        }
        catch (Exception e) when (e is COMException or ExternalException or OutOfMemoryException or NotSupportedException or IOException or ArgumentException)
        {
            // Another program holds the clipboard open for a moment.
            if (tries > 0)
            {
                pending?.Stop();
                pending = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Normal, (s, _) => { ((DispatcherTimer)s!).Stop(); Read(app, tries - 1); }, worker!);
            }
        }
    }

    private static byte[]? Bytes(IDataObject d, string format)
    {
        if (!d.GetDataPresent(format, false) || d.GetData(format, false) is not Stream s) return null;
        using var m = new MemoryStream(); s.Position = 0; s.CopyTo(m);
        return m.ToArray();
    }

    private static byte[] Encode(BitmapSource image)
    {
        var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(image));
        using var m = new MemoryStream(); e.Save(m);
        return m.ToArray();
    }

    private static void Add(ClipItem i) => Ui.Post(() => ClipStore.Add(i));

    private static void AddImage(byte[] png, string app)
    {
        var hash = Convert.ToHexString(SHA256.HashData(png)).ToLowerInvariant();
        var name = hash[..24] + ".png";
        File.WriteAllBytes(Path.Combine(ClipStore.ImageFolder, name), png);
        Add(ClipItem.OfImage(name, hash, app));
    }

    /// Calls back with false when there is nothing left to copy, for example because the files are gone.
    public static void Copy(ClipItem i, Action<bool> done) => Put(() => Data(i), i.Key, done);
    public static void CopyFiles(IEnumerable<string> paths, Action<bool> done) { var i = ClipItem.OfFiles(paths); Put(() => Data(i), null, done); }

    private static void Put(Func<DataObject?> make, string? key, Action<bool> done) => worker!.BeginInvoke(() =>
    {
        var ok = false;
        try
        {
            if (make() is { } d)
            {
                if (key is not null) d.SetData(Mark, new MemoryStream(Encoding.UTF8.GetBytes(key)));
                Clipboard.SetDataObject(d, true);
                ok = true;
            }
        }
        catch (Exception e) when (e is COMException or ExternalException or IOException or UnauthorizedAccessException or NotSupportedException) { }
        Ui.Post(() => done(ok));
    });

    /// What an item becomes when copied or dragged out.
    public static DataObject? Data(ClipItem i, bool drag = false)
    {
        var d = new DataObject();
        switch (i.Kind)
        {
            case ClipKind.Text: d.SetText(i.Text, TextDataFormat.UnicodeText); return d;
            case ClipKind.Files: return Files(d, i.Paths);
            default:
                if (i.ImagePath is not { } p || !File.Exists(p)) return null;
                if (drag) return Files(d, [p]);
                var png = File.ReadAllBytes(p);
                d.SetData("PNG", new MemoryStream(png));
                d.SetImage(BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
                return d;
        }
    }

    public static DataObject? Files(DataObject d, IEnumerable<string> paths)
    {
        var list = new StringCollection();
        list.AddRange(paths.Where(ShelfStore.Exists).ToArray());
        if (list.Count == 0) return null;
        d.SetFileDropList(list);
        return d;
    }
}
