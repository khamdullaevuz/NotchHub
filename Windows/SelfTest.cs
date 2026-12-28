#if DEBUG
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NotchHub;

/// Drives the real app with a real pointer, keyboard and clipboard: NotchHub.exe --selftest <folder>
/// It takes over all three, so it runs only on a build machine (where CI is set).
static class SelfTest
{
    [DllImport("user32")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32")] private static extern void mouse_event(uint flags, int x, int y, int data, IntPtr extra);
    [DllImport("user32")] private static extern void keybd_event(byte key, byte scan, uint flags, IntPtr extra);
    [DllImport("user32")] private static extern IntPtr WindowFromPoint(Native.POINT p);
    [DllImport("user32")] private static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32")] private static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint op);
    [DllImport("gdi32")] private static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32")] private static extern bool DeleteDC(IntPtr dc);

    private static readonly StringBuilder log = new();
    private static string folder = "";
    private static int failed;
    private static Panel P => App.Panels[0];
    private static int mid, top;

    private static void Check(string name, bool ok, string more = "") { log.AppendLine($"{(ok ? "OK    " : "XATO  ")}{name}{(more.Length > 0 ? "  [" + more + "]" : "")}"); if (!ok) failed++; }
    private static void Say(string s) => log.AppendLine("      " + s);

    public static int Run(string dir)
    {
        if (Environment.GetEnvironmentVariable("CI") is null) return 2;
        folder = Directory.CreateDirectory(dir).FullName;
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            try { await Everything(app); } catch (Exception e) { Check("sinov oxirigacha yurdi", false, e.ToString()); }
            File.WriteAllText(Path.Combine(folder, "results.txt"), log + (failed == 0 ? "Hammasi o'tdi" : $"{failed} ta xato") + "\n");
            app.Shutdown(failed == 0 ? 0 : 1);
        };
        return app.Run();
    }

    private static async Task Everything(App app)
    {
        var data = Path.Combine(folder, "data"); if (Directory.Exists(data)) Directory.Delete(data, true);
        Store.Init(data);
        SetCursorPos(30, 500);
        app.Begin(); ClipWatcher.Start(); Weather.Start(); Media.Start();
        var s = P.Screen; mid = (s.Full.Left + s.Full.Right) / 2; top = s.Full.Top;
        Say($"ekran {s.Full.Width}x{s.Full.Height}, masshtab {s.Scale}, ish maydoni tepasi {s.Work.Top}");

        // An ordinary window underneath, standing in for the user's program.
        var behind = new Window { Title = "Pastdagi ilova", Left = 0, Top = 0, Width = 1000, Height = 600, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Background = Brushes.SteelBlue, Content = new TextBox { Margin = new(20, 400, 20, 20), Text = "yozuv" } };
        var clicks = 0; behind.PreviewMouseDown += (_, _) => clicks++;
        behind.Show(); behind.Activate(); await Task.Delay(2500);
        var under = new WindowInteropHelper(behind).Handle; var ours = new WindowInteropHelper(P).Handle;
        IntPtr At(int x, int y) => WindowFromPoint(new() { X = x, Y = y });
        int Px(double v) => (int)(v * s.Scale);

        Check("yopiq holatda hech narsani yopmaydi", !P.IsVisible && At(mid, top + 1) == under);
        Native.SetForegroundWindow(under);

        // Clicking at the top edge belongs to the program below.
        await Move(mid, top); Click(); await Task.Delay(900);
        Check("tepadagi bosish pastdagi ilovaga o'tadi, panel ochilmaydi", clicks == 1 && !P.IsOpen, $"{clicks} {P.IsOpen}");
        await Move(mid, top + 300); await Task.Delay(250);
        SetCursorPos(mid, top); await Task.Delay(130); SetCursorPos(mid, top + 300); await Task.Delay(400);
        Check("tez o'tib ketganda ochilmaydi", !P.IsOpen);

        await Move(mid, top);
        for (var i = 0; i < 40 && !P.IsOpen; i++) await Task.Delay(15);
        for (var i = 0; i < 6; i++) { Shot($"ochilish-{i}"); await Task.Delay(35); }
        await Task.Delay(400);
        Check("sichqoncha borganda ochiladi", P.IsOpen && At(mid, top + Px(100)) == ours);
        Check("klaviatura foydalanuvchi ilovasida qoladi", Native.GetForegroundWindow() == under);
        Check("panel tashqarisi bosiladigan", At(mid - Px(350), top + Px(60)) == under && At(mid, top + Px(P.OpenHeight + 6)) == under);
        await Move(mid, top + Px(80)); await Task.Delay(700); Check("ustida turganda yopilmaydi", P.IsOpen);

        // Clipboard, still open so the list is seen updating
        P.Select(Tab.Clipboard);
        var file = Path.Combine(folder, "Hisobot.txt"); File.WriteAllText(file, "salom");
        Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, "Birinchi matn"), true); await Task.Delay(500);
        Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, "https://example.com/sahifa"), true); await Task.Delay(500);
        var pic = new WriteableBitmap(60, 40, 96, 96, PixelFormats.Bgr32, null); pic.WritePixels(new(0, 0, 60, 40), Enumerable.Repeat(0x35C0D0, 2400).ToArray(), 240, 0);
        Clipboard.SetImage(pic); await Task.Delay(700);
        var secret = new DataObject(DataFormats.UnicodeText, "parol123"); secret.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4])); Clipboard.SetDataObject(secret, true); await Task.Delay(500);
        var quiet = new DataObject(DataFormats.UnicodeText, "parol456"); quiet.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4])); Clipboard.SetDataObject(quiet, true); await Task.Delay(500);
        var files = new DataObject(); files.SetFileDropList([file, folder]); Clipboard.SetDataObject(files, true); await Task.Delay(500);
        var items = ClipStore.Items;
        Check("matn, havola, rasm va fayl yozildi", items.Count == 4 && items[0].Kind == ClipKind.Files && items[1].Kind == ClipKind.Image && items[2].IsLink, string.Join(" | ", items.Select(i => i.Preview)));
        Check("maxfiy nusxalar yozilmadi", !items.Any(i => i.Text.StartsWith("parol")));
        Check("rasm saqlandi", items.Any(i => i.ImagePath is { } p && new FileInfo(p).Length > 50));
        foreach (var kind in new[] { ClipKind.Text, ClipKind.Image, ClipKind.Files })
        {
            var item = ClipStore.Items.Last(i => i.Kind == kind); var done = new TaskCompletionSource<bool>(); ClipWatcher.Copy(item, done.SetResult);
            var ok = await done.Task; await Task.Delay(400);
            var back = kind switch { ClipKind.Text => Clipboard.GetText() == item.Text, ClipKind.Image => Clipboard.GetImage()?.PixelWidth == 60, _ => Clipboard.GetFileDropList().Count == 2 };
            Check($"qayta nusxalash: {kind}", ok && back && ClipStore.Items.Count == 4 && ClipStore.Items[0].Id == item.Id, $"{ok} {back} {ClipStore.Items.Count}");
        }
        ClipStore.TogglePin(ClipStore.Items[0]);

        // Every tab, on screen
        for (var i = 0; i < 225 && Weather.Now is null; i++) await Task.Delay(200);
        ShelfStore.Add([file, folder, Environment.ProcessPath!]);
        foreach (var t in Enum.GetValues<Tab>())
        {
            P.Select(t); await Move(mid + 5, top + Px(20)); await Task.Delay(t is Tab.System ? 3000 : 700);
            Save(P.Snapshot(), $"tab-{t}"); Shot($"ekran-{t}");
            Check($"bo'lim ochiladi: {t}", P.Current == t && P.IsOpen);
        }
        Check("CPU, xotira va disk o'qildi", Machine.Memory is > 0 and < 1 && Machine.Disk is > 0 and < 1, $"{Machine.Cpu:0.00} {Machine.Memory:0.00} {Machine.Disk:0.00} ovoz {Machine.Volume} {Machine.Outputs.Count}");
        Check("ob-havo yuklandi", Weather.Now is not null, Weather.Problem);

        await Move(mid, top + Px(450)); await Task.Delay(1000);
        Check("sichqoncha ketganda yopiladi", !P.IsOpen && !P.IsVisible && At(mid, top + 1) == under);

        // Keyboard
        Native.SetForegroundWindow(under); await Task.Delay(200);
        Keys(0x11, 0x12, 'V'); await Task.Delay(900);
        Check("Ctrl+Alt+V clipboardni ochadi", P.IsOpen && P.Current == Tab.Clipboard && P.IsActive);
        Keys('B'); Keys('I'); Keys('R'); await Task.Delay(400); Save(P.Snapshot(), "qidiruv"); Shot("ekran-qidiruv");
        Keys(0x0D); await Task.Delay(1300);
        Check("yozib qidirish va Enter nusxalaydi", !P.IsOpen && Clipboard.GetText() == "Birinchi matn", Clipboard.GetText());
        Check("klaviatura oldingi ilovaga qaytadi", Native.GetForegroundWindow() == under);
        Keys(0x11, 0x12, 'N'); await Task.Delay(700); var opened = P.IsOpen; Keys(0x1B); await Task.Delay(500);
        Check("Ctrl+Alt+N ochadi, Esc yopadi", opened && !P.IsOpen);
        Keys(0x11, 0x12, 'N'); await Task.Delay(500); await Move(mid, top + Px(500)); Click(); await Task.Delay(500);
        Check("tashqarini bosish yopadi", !P.IsOpen);

        // Dragging a file in, from another window
        ShelfStore.Clear();
        var source = new Border { Background = Brushes.Orange, Width = 80, Height = 80, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };
        behind.Content = source; await Task.Delay(300);
        source.MouseLeftButtonDown += (_, _) => { var d = new DataObject(); d.SetFileDropList([file]); DragDrop.DoDragDrop(source, d, DragDropEffects.Copy | DragDropEffects.Move); };
        var from = source.PointToScreen(new(40, 40));
        await Drag((int)from.X, (int)from.Y, mid, top + 2, hold: 1200, then: (mid, top + Px(110)));
        Shot("fayl-tashlandi");
        Check("fayl tepaga sudralganda panel ochilib qabul qiladi", ShelfStore.Items.SequenceEqual([file]) && P.Current == Tab.Files, $"{ShelfStore.Items.Count} {P.Current}");

        // and out again
        string[] got = []; var effect = DragDropEffects.None; behind.AllowDrop = true;
        behind.Drop += (_, e) => { got = (string[])e.Data.GetData(DataFormats.FileDrop); effect = e.AllowedEffects; };
        P.Open(Tab.Files, stay: true); await Task.Delay(600);
        await Drag(mid - Px(320 - 18 - 10 - 41), top + Px(38 + 6 + 30 + 40), mid - Px(200), top + Px(330), hold: 300, then: null);
        Check("fayl paneldan boshqa ilovaga chiqadi", got.SequenceEqual([file]) && effect == DragDropEffects.Copy && File.Exists(file), $"{got.Length} {effect}");
        P.CloseDrawer(); await Move(mid, top + Px(450)); await Task.Delay(500);

        // Timer
        TimerModel.SetSeconds(2); TimerModel.Toggle(); await Task.Delay(900);
        Shot("chiziq"); Check("taymer chizig'i bosishni to'smaydi", At(mid, top + 1) == under);
        await Task.Delay(1900); Check("taymer tugaganda panel ochiladi", P.IsOpen && P.Current == Tab.Timer && TimerModel.Finished);
        P.CloseDrawer(); await Task.Delay(400);

        // Full screen
        behind.Left = 0; behind.Top = 0; Native.SetWindowPos(under, 0, s.Full.Left, s.Full.Top, s.Full.Width, s.Full.Height, 0);
        Native.SetForegroundWindow(under); await Move(mid, top + 300); await Task.Delay(300); await Move(mid, top); await Task.Delay(900);
        Check("to'liq ekranli ilovada ochilmaydi", !P.IsOpen); await Move(mid, top + 300);

        var was = Login.Enabled; Login.Set(true); var on = Login.Enabled; Login.Set(was); Check("Windows bilan ishga tushish", on && Login.Enabled == was);

        // Load while closed
        await Task.Delay(1500);
        var me = Process.GetCurrentProcess(); var start = me.TotalProcessorTime; await Task.Delay(6000); me.Refresh();
        var load = (me.TotalProcessorTime - start).TotalSeconds / 6 * 100;
        Check("yopiq holatda yuklama 3% dan kam (bitta yadro)", load < 3, $"{load:0.00}%, xotira {me.WorkingSet64 / 1048576} MB");
        var slow = Stopwatch.StartNew(); P.Open(Tab.Clipboard, stay: true); await P.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        Check("ochilish 150 ms dan tez", slow.ElapsedMilliseconds < 150, $"{slow.ElapsedMilliseconds} ms");
        P.CloseDrawer(); await Task.Delay(400);
        var errors = Store.At("error.log"); Check("xatolar jurnali bo'sh", !File.Exists(errors), File.Exists(errors) ? File.ReadAllText(errors) : "");
    }

    private static async Task Move(int x, int y) { SetCursorPos(x, y); await Task.Delay(60); }
    private static void Click() { mouse_event(2, 0, 0, 0, 0); mouse_event(4, 0, 0, 0, 0); }
    private static void Keys(params int[] k) { foreach (var x in k) keybd_event((byte)x, 0, 0, 0); foreach (var x in k.Reverse()) keybd_event((byte)x, 0, 2, 0); }

    /// On a worker, because a drag blocks the thread that started it.
    private static async Task Drag(int x, int y, int tx, int ty, int hold, (int X, int Y)? then)
    {
        await Task.Run(async () =>
        {
            SetCursorPos(x, y); await Task.Delay(200); mouse_event(2, 0, 0, 0, 0); await Task.Delay(200);
            async Task Go(int ax, int ay, int bx, int by) { for (var i = 1; i <= 20; i++) { SetCursorPos(ax + (bx - ax) * i / 20, ay + (by - ay) * i / 20); mouse_event(1, 0, 0, 0, 0); await Task.Delay(20); } }
            await Go(x, y, tx, ty);
            for (var i = 0; i < hold / 50; i++) { mouse_event(1, i % 2 == 0 ? 1 : -1, 0, 0, 0); await Task.Delay(50); }
            if (then is { } t) await Go(tx, ty, t.X, t.Y);
            await Task.Delay(200); mouse_event(4, 0, 0, 0, 0);
        });
        await Task.Delay(700);
    }

    private static void Save(BitmapSource b, string name) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var f = File.Create(Path.Combine(folder, name + ".png")); e.Save(f); }
    private static void Shot(string name)
    {
        int w = (int)(760 * P.Screen.Scale), h = (int)(380 * P.Screen.Scale);
        var dc = GetDC(0); var m = CreateCompatibleDC(dc); var b = CreateCompatibleBitmap(dc, w, h); var old = SelectObject(m, b);
        BitBlt(m, 0, 0, w, h, dc, mid - w / 2, top, 0x40CC0020);   // SRCCOPY with layered windows
        SelectObject(m, old);
        Save(Imaging.CreateBitmapSourceFromHBitmap(b, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), name);
        DeleteObject(b); DeleteDC(m); ReleaseDC(0, dc);
    }
}
#endif
