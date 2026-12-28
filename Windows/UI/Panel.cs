using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace NotchHub;

enum Tab { Home, Files, Clipboard, Calendar, Timer, Weather, Notes, System, Mirror, Settings }

/// One tab. It listens to its data only while it is on screen.
abstract class Page : Grid
{
    public Panel Host = null!;
    public virtual void Shown() { }
    public virtual void Hidden() { }
}

/// The drawer that comes down from the top edge of one screen. Hidden while closed, so it covers nothing.
sealed class Panel : Window
{
    public const double W = 640, Header = 38, Tallest = Header + 270, Corner = 26;
    /// Width of the spot at the top edge that opens the panel.
    public const double Spot = 170;

    private static readonly (Tab Tab, string Icon, string Name, double Height)[] tabs =
    [
        (Tab.Home, "\uE80F", "Bosh sahifa", 150), (Tab.Files, "\uE8B7", "Fayllar", 170), (Tab.Clipboard, "\uE77F", "Clipboard", 270),
        (Tab.Calendar, "\uE787", "Kalendar", 206), (Tab.Timer, "\uE916", "Taymer", 150), (Tab.Weather, "\uE753", "Ob-havo", 172),
        (Tab.Notes, "\uE70B", "Eslatma", 190), (Tab.System, "\uE9E9", "Tizim", 178), (Tab.Mirror, "\uE960", "Ko'zgu", 250), (Tab.Settings, "\uE713", "Sozlamalar", 236),
    ];

    public Native.Screen Screen { get; private set; }
    public bool IsOpen { get; private set; }
    public Tab Current { get; private set; } = Tab.Home;
    public bool ViaKeyboard { get; private set; }
    /// A file dialog or share sheet is up; stay open behind it.
    public bool Busy;
    /// Same, for sheets that do not say when they are done.
    public DateTime HoldUntil;
    public double OpenHeight => Header + tabs[(int)Current].Height;

    private readonly Grid drawer = new() { Width = W, Height = Tallest, Background = Brushes.Black, VerticalAlignment = VerticalAlignment.Top, AllowDrop = true };
    private readonly TranslateTransform slide = new(0, -Tallest);
    private readonly RectangleGeometry shape = new(new Rect(0, -Corner, W, Corner), Corner, Corner);
    private readonly Border page = new() { Margin = new(18, 6, 18, 0), VerticalAlignment = VerticalAlignment.Top };
    private readonly Dictionary<Tab, Page> pages = [];
    private readonly Dictionary<Tab, (Border Back, TextBlock Icon)> buttons = [];
    private readonly Border badge = new() { Background = Kit.Blue, CornerRadius = new(6.5), MinWidth = 13, Height = 13, Padding = new(3, 0, 3, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    private readonly Strip strip;
    private readonly Catcher catcher;
    private IntPtr handle, before;
    private bool sticky, blocked;
    private DateTime? hoverSince, awaySince;
    private Native.POINT pressedAt;
    private bool wasDown, pressedInside;

    public Panel(Native.Screen screen)
    {
        Screen = screen;
        Title = "NotchHub"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; Width = W; Height = Tallest; WindowStartupLocation = WindowStartupLocation.Manual;
        UseLayoutRounding = true; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        drawer.RenderTransform = slide; drawer.Clip = shape;
        drawer.RowDefinitions.Add(new() { Height = new(Header) }); drawer.RowDefinitions.Add(new());
        var left = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(14, 0, 0, 0) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 0, 14, 0) };
        foreach (var t in tabs) (t.Tab >= Tab.System ? right : left).Children.Add(TabButton(t.Tab, t.Icon, t.Name));
        drawer.Children.Add(left); drawer.Children.Add(right);
        Grid.SetRow(page, 1); drawer.Children.Add(page);
        Content = new Grid { Children = { drawer } };

        drawer.DragEnter += (_, e) => { if (Incoming.Wants(e)) { ShelfTarget(true); Open(Tab.Files); } };
        drawer.DragOver += (_, e) => { e.Effects = Incoming.Wants(e) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        drawer.DragLeave += (_, _) => ShelfTarget(false);
        drawer.Drop += (_, e) => { ShelfTarget(false); if (Incoming.Wants(e)) Incoming.Accept(e); e.Handled = true; };
        PreviewKeyDown += OnKey;

        handle = new WindowInteropHelper(this).EnsureHandle();
        Native.AddExStyle(handle, Native.WS_EX_TOOLWINDOW);
        HwndSource.FromHwnd(handle).AddHook(Hook);
        strip = new(this); catcher = new(this);
        ShelfStore.Changed += Badge; TimerModel.Changed += Live; Media.Changed += Live; Settings.Changed += Live;
        Select(Tab.Home); Badge(); Live();
    }

    /// Alt+F4 only puts the drawer away.
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e) { if (!leaving) { e.Cancel = true; CloseDrawer(); } }
    private bool leaving;

    public void TearDown()
    {
        leaving = true;
        ShelfStore.Changed -= Badge; TimerModel.Changed -= Live; Media.Changed -= Live; Settings.Changed -= Live;
        if (IsOpen) pages[Current].Hidden();
        IsOpen = false;
        strip.Quit(); catcher.Close(); Close();
    }

    private static IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x21) { handled = true; return 3; }   // WM_MOUSEACTIVATE: a click does not take the keyboard
        return 0;
    }

    private UIElement TabButton(Tab t, string icon, string name)
    {
        var i = Kit.Icon(icon, 14, 0.65); var back = new Border { Width = 26, Height = 26, CornerRadius = new(13), Child = i };
        var g = new Grid { Width = 30, Height = 28, Background = Brushes.Transparent, Children = { back } };
        if (t == Tab.Files) g.Children.Add(badge);
        buttons[t] = (back, i);
        return Kit.Press(g, name, () => Select(t));
    }

    private void Badge()
    {
        var n = ShelfStore.Items.Count;
        badge.Visibility = n == 0 ? Visibility.Collapsed : Visibility.Visible;
        badge.Child = Kit.Label(Math.Min(n, 99).ToString(), 8, 1, FontWeights.Bold).Do(Kit.Center);
    }
    private void ShelfTarget(bool on) => ((FilesPage)PageFor(Tab.Files)).Targeted = on;

    private Page PageFor(Tab t)
    {
        if (pages.TryGetValue(t, out var p)) return p;
        p = t switch
        {
            Tab.Home => new HomePage(), Tab.Files => new FilesPage(), Tab.Clipboard => new ClipboardPage(), Tab.Calendar => new CalendarPage(), Tab.Timer => new TimerPage(),
            Tab.Weather => new WeatherPage(), Tab.Notes => new NotesPage(), Tab.System => new SystemPage(), Tab.Mirror => new MirrorPage(), _ => new SettingsPage(),
        };
        p.Host = this;
        return pages[t] = p;
    }

    // MARK: Position

    /// Asks Windows again each time: screens, scaling and the taskbar all change while the app runs.
    private void Place()
    {
        if (Native.Read(Screen.Handle) is { } s) Screen = s;
        int w = (int)Math.Round(W * Screen.Scale), h = (int)Math.Round(Tallest * Screen.Scale);
        // Below a taskbar that sits on top, never over it.
        Native.SetWindowPos(handle, Native.Topmost, (Screen.Full.Left + Screen.Full.Right - w) / 2, Screen.Work.Top, w, h, Native.SWP_NOACTIVATE);
    }

    private double Mid => (Screen.Full.Left + Screen.Full.Right) / 2.0;
    private bool OnSpot(Native.POINT p, double margin = 0) =>
        Math.Abs(p.X - Mid) <= (Spot / 2 + margin) * Screen.Scale && p.Y >= Screen.Full.Top && p.Y <= Screen.Full.Top + 1 + margin * Screen.Scale;
    private bool OnDrawer(Native.POINT p, double margin) =>
        Math.Abs(p.X - Mid) <= (W / 2 + margin) * Screen.Scale && p.Y >= Screen.Full.Top - 1 && p.Y <= Screen.Work.Top + (OpenHeight + margin) * Screen.Scale;
    public bool Has(Native.POINT p) => p.X >= Screen.Full.Left && p.X < Screen.Full.Right && p.Y >= Screen.Full.Top && p.Y < Screen.Full.Bottom;

    // MARK: Open and close

    public void Select(Tab t)
    {
        var moved = t != Current || page.Child is null;
        if (moved)
        {
            if (IsOpen) pages[Current].Hidden();
            Current = t;
            var p = PageFor(t); p.Height = tabs[(int)t].Height - 22;
            page.Child = p;
            foreach (var (k, b) in buttons)
            {
                b.Back.Background = k == t ? Kit.Solid(Color.FromArgb(90, 255, 55, 95)) : null;
                b.Icon.Foreground = Kit.White(k == t ? 1 : 0.65);
            }
            if (IsOpen) p.Shown();
        }
        var target = new Rect(0, -Corner, W, OpenHeight + Corner);
        // Only the outline moves; the page itself is laid out once.
        if (IsOpen) shape.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(target, TimeSpan.FromMilliseconds(220)) { EasingFunction = Ease });
        else { shape.BeginAnimation(RectangleGeometry.RectProperty, null); shape.Rect = target; }
    }
    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

    public void Open(Tab? tab = null, bool keyboard = false, bool stay = false)
    {
        hoverSince = awaySince = null;
        sticky = keyboard || stay; ViaKeyboard = keyboard;
        catcher.Off();
        if (!IsOpen)
        {
            if (tab is { } first) Select(first);
            IsOpen = true;
            strip.Update(false);
            Place();
            if (!IsVisible) { slide.BeginAnimation(TranslateTransform.YProperty, null); slide.Y = -OpenHeight; Show(); Place(); }
            Slide(0, 260, null);
            if (keyboard) TakeKeyboard();
            pages[Current].Shown();
        }
        else { if (tab is { } t) Select(t); if (keyboard) TakeKeyboard(); }
    }

    public void CloseDrawer()
    {
        if (!IsOpen) return;
        IsOpen = false; sticky = false; awaySince = null; blocked = true; HoldUntil = default;
        pages[Current].Hidden();
        if (IsActive) { Keyboard.ClearFocus(); if (before != 0) Native.SetForegroundWindow(before); }
        before = 0;
        Slide(-OpenHeight, 190, () => { if (!IsOpen) { Hide(); Live(); } });
    }

    private void Slide(double to, int ms, Action? done)
    {
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Ease };
        if (done is not null) a.Completed += (_, _) => done();
        slide.BeginAnimation(TranslateTransform.YProperty, a);
    }

    public void Toggle(Tab t) { if (IsOpen && Current == t) CloseDrawer(); else Open(t, keyboard: true); }

    /// Copies a history item, says so for a moment, then closes and gives the keyboard back.
    public void Use(ClipItem i) => ClipWatcher.Copy(i, ok =>
    {
        if (!ok) { System.Media.SystemSounds.Beep.Play(); return; }
        ClipRow.Copied = i.Id; ((ClipboardPage)PageFor(Tab.Clipboard)).Draw();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        t.Tick += (_, _) => { t.Stop(); ClipRow.Copied = Guid.Empty; CloseDrawer(); };
        t.Start();
    });

    /// Remembers who had the keyboard, so it can be handed back on closing.
    public void TakeKeyboard()
    {
        if (IsActive) return;
        var h = Native.GetForegroundWindow(); if (h != handle) before = h;
        Activate();
    }

    private void OnKey(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { CloseDrawer(); e.Handled = true; }
        else if (e.Key == Key.Tab && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? tabs.Length - 1 : 1;
            Select((Tab)(((int)Current + step) % tabs.Length)); e.Handled = true;
        }
    }

    // MARK: Pointer, looked at ten times a second

    public void Pointer(Native.POINT p, bool down, bool clicked)
    {
        // A quick tap is over before the next look; `clicked` still tells that it happened.
        var fresh = (down || clicked) && !wasDown; wasDown = down;
        if (fresh) { pressedAt = p; pressedInside = IsOpen && OnDrawer(p, 0); }
        var now = DateTime.UtcNow;

        if (IsOpen)
        {
            var inside = OnDrawer(p, 8);
            if (inside) sticky = false;
            if (Busy || now < HoldUntil || DragCell.Dragging) { awaySince = null; return; }
            if (fresh && !inside && !pressedInside) { CloseDrawer(); return; }
            var editing = IsActive && Keyboard.FocusedElement is TextBox;
            if (inside || sticky || editing || down) awaySince = null;
            else if (awaySince is null) awaySince = now;
            else if (now - awaySince >= TimeSpan.FromMilliseconds(250)) CloseDrawer();
            return;
        }

        // A drag that began elsewhere and comes near the spot: put a drop target there. It is not there for
        // ordinary clicks, so buttons of the program below keep working.
        double dx = p.X - pressedAt.X, dy = p.Y - pressedAt.Y;
        if (down && !DragCell.Dragging && Math.Sqrt(dx * dx + dy * dy) > 60 * Screen.Scale && OnSpot(p, 40)) catcher.On(Screen); else catcher.Off();

        if (!OnSpot(p)) { hoverSince = null; blocked = false; }
        // A click here is meant for the window below, such as a browser tab. Wait until the pointer leaves and returns.
        else if (down || clicked) { hoverSince = null; blocked = true; }
        else if (!blocked && Settings.Current.OpenOnHover)
        {
            hoverSince ??= now;
            if (now - hoverSince < TimeSpan.FromMilliseconds(250)) return;
            hoverSince = null;
            if (Native.FullScreenOn(Screen.Full)) blocked = true; else Open();
        }
    }

    /// Turns the thin progress line on or off.
    private void Live() => strip.Update(!IsOpen && !IsVisible && Settings.Current.LiveActivity && (TimerModel.Started || (Media.Playing && Media.HasTrack)));

    /// Builds every tab in quiet moments after launch, so the first opening is as quick as the next ones.
    public void Warm(int n = 0)
    {
        if (n >= tabs.Length || IsOpen) return;
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
        {
            if (!IsLoaded && PresentationSource.FromVisual(this) is null) return;
            var p = PageFor(tabs[n].Tab);
            if (p.Parent is null) { p.Height = tabs[n].Height - 22; p.Measure(new(W - 36, p.Height)); p.Arrange(new(0, 0, W - 36, p.Height)); }
            Warm(n + 1);
        });
    }

    /// For the self-test: the drawer as a picture, at twice the size.
    public System.Windows.Media.Imaging.BitmapSource Snapshot()
    {
        UpdateLayout();
        var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)W * 2, (int)OpenHeight * 2, 192, 192, PixelFormats.Pbgra32);
        b.Render((Visual)Content);
        return b;
    }
}

/// Thin progress line at the very top while music or a timer runs. Clicks go straight through it.
sealed class Strip : Window
{
    private readonly Bar bar = new() { Line = 3, Height = 3 };
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Panel panel; private readonly IntPtr handle;
    private bool wanted, gone;

    public Strip(Panel p)
    {
        panel = p; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Kit.Solid(Color.FromArgb(150, 0, 0, 0)); ResizeMode = ResizeMode.NoResize;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; Width = Panel.Spot; Height = 3; Content = bar; Title = "NotchHub";
        handle = new WindowInteropHelper(this).EnsureHandle();
        Native.AddExStyle(handle, Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TRANSPARENT);
        tick.Tick += (_, _) => Draw();
    }
    public void Quit() { gone = true; tick.Stop(); Close(); }

    public void Update(bool on)
    {
        if (gone) return;
        if (on == wanted) { if (on) Draw(); return; }
        wanted = on;
        if (on) { Draw(); tick.Start(); } else { tick.Stop(); Hide(); }
    }

    private void Draw()
    {
        bar.Fill = TimerModel.Started ? Kit.Orange : Kit.Solid(Media.Tint);
        bar.Part = TimerModel.Started ? TimerModel.Remaining / Math.Max(1, TimerModel.Total) : Media.Duration > 0 ? Media.Elapsed / Media.Duration : 1;
        if (Native.Read(panel.Screen.Handle) is not { } s || Native.FullScreenOn(s.Full)) { Hide(); return; }
        int w = (int)(Panel.Spot * s.Scale), h = Math.Max(2, (int)(3 * s.Scale));
        if (!IsVisible) Show();
        Native.SetWindowPos(handle, Native.Topmost, (s.Full.Left + s.Full.Right - w) / 2, s.Work.Top, w, h, Native.SWP_NOACTIVATE);
    }
}

/// An almost invisible drop target, shown only while something is being dragged near the top edge.
sealed class Catcher : Window
{
    private readonly IntPtr handle;
    public Catcher(Panel panel)
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Kit.Solid(Color.FromArgb(1, 0, 0, 0)); ResizeMode = ResizeMode.NoResize;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; AllowDrop = true; Width = 250; Height = 40; Title = "NotchHub";
        handle = new WindowInteropHelper(this).EnsureHandle();
        Native.AddExStyle(handle, Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
        DragEnter += (_, e) => { if (Incoming.Wants(e)) Dispatcher.BeginInvoke(() => panel.Open(Tab.Files)); };
        DragOver += (_, e) => { e.Effects = Incoming.Wants(e) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        Drop += (_, e) => { if (Incoming.Wants(e)) Incoming.Accept(e); e.Handled = true; };
    }
    public void On(Native.Screen s)
    {
        if (IsVisible) return;
        Show();
        int w = (int)(250 * s.Scale), h = (int)(40 * s.Scale);
        Native.SetWindowPos(handle, Native.Topmost, (s.Full.Left + s.Full.Right - w) / 2, s.Full.Top, w, h, Native.SWP_NOACTIVATE);
    }
    public void Off() { if (IsVisible) Hide(); }
}

/// What can be dropped on the panel: files, pictures from a browser, and text.
static class Incoming
{
    public static bool Wants(DragEventArgs e) => !DragCell.Dragging && (e.AllowedEffects & DragDropEffects.Copy) != 0
        && (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent("FileGroupDescriptorW") || e.Data.GetDataPresent(DataFormats.UnicodeText));

    public static void Accept(DragEventArgs e)
    {
        try
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) ShelfStore.Add(files);
            else if (Picture(e.Data) is { } p) ShelfStore.Add([p]);
            else if (e.Data.GetData(DataFormats.UnicodeText) is string s && !string.IsNullOrWhiteSpace(s)) ClipStore.Add(ClipItem.OfText(s));
        }
        catch (Exception x) when (x is COMException or IOException or UnauthorizedAccessException or OutOfMemoryException or NotSupportedException) { Log.Write(x); }
    }

    /// A picture that is not a file yet: the source hands over its name and bytes.
    private static string? Picture(IDataObject d)
    {
        if (!d.GetDataPresent("FileGroupDescriptorW") || d.GetData("FileGroupDescriptorW") is not Stream s) return null;
        using var m = new MemoryStream(); s.CopyTo(m); var b = m.ToArray();
        const int name = 4 + 72;   // count, then the fixed part of the first FILEDESCRIPTORW
        if (b.Length < name + 520) return null;
        var path = ShelfStore.PathForPicture(System.Text.Encoding.Unicode.GetString(b, name, 520).Split('\0')[0]);
        if (path is null || d.GetData("FileContents") is not Stream body) return null;
        using var f = File.Create(path); body.CopyTo(f);
        return path;
    }
}
