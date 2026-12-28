using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NotchHub;

/// Small pictures of files, made on a separate thread so opening a tab never stalls.
sealed class Thumb : Border
{
    private static readonly ConcurrentDictionary<string, BitmapSource?> cache = new();
    private static readonly BlockingCollection<(string Path, Action<BitmapSource?> Done)> queue = [];
    static Thumb()
    {
        var t = new Thread(() =>
        {
            foreach (var (path, done) in queue.GetConsumingEnumerable())
            {
                if (!cache.TryGetValue(path, out var b))
                {
                    try { b = Make(path); } catch (Exception) { b = null; }   // any broken or vanished file
                    if (cache.Count > 400) cache.Clear();
                    cache[path] = b;
                }
                Ui.Post(() => done(b));
            }
        }) { IsBackground = true, Name = "thumbs" };
        t.SetApartmentState(ApartmentState.STA); t.Start();
    }

    private readonly Image image = new() { Stretch = Stretch.Uniform };
    private string? wanted;
    public Thumb() { CornerRadius = new(6); Child = image; RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality); }

    public string? Path
    {
        set
        {
            if (wanted == value) return;
            wanted = value; image.Source = null; Background = Kit.White(0.08);
            if (value is null) return;
            void Show(BitmapSource? b) { if (wanted != value) return; image.Source = b; if (b is not null) Background = null; }
            if (cache.TryGetValue(value, out var hit)) Show(hit); else queue.Add((value, Show));
        }
    }

    private static BitmapSource Make(string path)
    {
        if (System.IO.Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".tif" or ".tiff")
            try
            {
                using var f = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var b = new BitmapImage();
                b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; b.DecodePixelHeight = 120; b.StreamSource = f; b.EndInit(); b.Freeze();
                return b;
            }
            catch (Exception) { }   // not really a picture: fall back to its icon
        var id = typeof(IShellItemImageFactory).GUID;
        SHCreateItemFromParsingName(path, 0, ref id, out var factory);
        factory.GetImage(new SIZE { W = 96, H = 96 }, 0, out var bitmap);
        try { return Copy(bitmap); } finally { DeleteObject(bitmap); }
    }

    /// WPF's own conversion drops transparency, so the pixels are copied by hand.
    private static BitmapSource Copy(IntPtr bitmap)
    {
        GetObject(bitmap, Marshal.SizeOf<BITMAP>(), out var i);
        var head = new BITMAPINFOHEADER { Size = 40, Width = i.Width, Height = -i.Height, Planes = 1, Bits = 32 };
        var px = new byte[i.Width * i.Height * 4];
        var dc = GetDC(0);
        try { GetDIBits(dc, bitmap, 0, (uint)i.Height, px, ref head, 0); } finally { ReleaseDC(0, dc); }
        var clear = true; for (var k = 3; k < px.Length && clear; k += 4) clear = px[k] == 0;
        var b = BitmapSource.Create(i.Width, i.Height, 96, 96, clear ? PixelFormats.Bgr32 : PixelFormats.Pbgra32, null, px, i.Width * 4);
        b.Freeze();
        return b;
    }

    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential)] private struct BITMAP { public int Type, Width, Height, Stride; public ushort Planes, Bits; public IntPtr Data; }
    [StructLayout(LayoutKind.Sequential)] private struct BITMAPINFOHEADER { public int Size, Width, Height; public ushort Planes, Bits; public uint Compression, ImageSize; public int X, Y; public uint Used, Important, Extra; }
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory { void GetImage(SIZE size, int flags, out IntPtr bitmap); }
    [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = false)] private static extern void SHCreateItemFromParsingName(string path, IntPtr context, ref Guid id, out IShellItemImageFactory item);
    [DllImport("gdi32", EntryPoint = "GetObjectW")] private static extern int GetObject(IntPtr h, int size, out BITMAP b);
    [DllImport("gdi32")] private static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32")] private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER info, uint usage);
    [DllImport("user32")] private static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
}

/// Can be clicked or dragged out. Drags always copy, so the original never moves.
class DragCell : Border
{
    public static bool Dragging { get; private set; }
    public Func<DataObject?>? Give; public Action<int>? Clicked;
    private Point? down; private int clicks;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { down = e.GetPosition(this); clicks = e.ClickCount; }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (down is not null) Clicked?.Invoke(clicks); down = null; }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); if (e.LeftButton == MouseButtonState.Pressed) Begin(); down = null; }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (down is { } d && e.LeftButton == MouseButtonState.Pressed && (e.GetPosition(this) - d).Length > 5) Begin();
    }
    private void Begin()
    {
        if (down is null || Dragging) return;
        down = null;
        if (Give?.Invoke() is not { } data) return;
        Dragging = true;
        try { DragDrop.DoDragDrop(this, data, DragDropEffects.Copy); }
        catch (COMException e) { Log.Write(e); }
        finally { Dragging = false; }
    }
}
