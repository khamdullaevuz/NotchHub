using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace NotchHub;

// MARK: Home

sealed class HomePage : Page
{
    private readonly ImageBrush art = new() { Stretch = Stretch.UniformToFill };
    private readonly Border cover = new() { Width = 128, Height = 128, CornerRadius = new(18) };
    private readonly TextBlock note = Kit.Icon("\uE8D6", 46, 0.5), app = Kit.Label("", 11, 1, FontWeights.Medium), title = Kit.Label("", 16, 1, FontWeights.Bold), artist = Kit.Label("", 12, 0.6),
        now = Kit.Label("", 10, 0.6), left = Kit.Label("", 10, 0.6), play = Kit.Icon("\uE768", 22);
    private readonly Border appPill;
    private readonly Equalizer eq = new() { HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Bar bar = new() { Height = 12 };
    private readonly Grid player = new(); private readonly UIElement empty = Kit.Empty("\uE8D6", "Hozir hech narsa ijro etilmayapti", "Istalgan pleyer yoki brauzerda musiqa yoqing");
    private readonly TextBlock city = Kit.Label("", 12, 1, FontWeights.SemiBold), temp = Kit.Label("", 34, 1, FontWeights.Light), range = Kit.Label("", 11, 1, FontWeights.Medium);
    private readonly SkyIcon sky = new(22) { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(0.5) };

    public HomePage()
    {
        ColumnDefinitions.Add(new() { Width = GridLength.Auto }); ColumnDefinitions.Add(new()); ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        cover.Child = note;
        Children.Add(Kit.Press(cover, "Pleyerni ochish", Media.OpenApp));

        appPill = new Border { Height = 22, CornerRadius = new(11), Background = Kit.White(0.12), Padding = new(10, 0, 10, 0), Child = app };
        var top = new Grid { Height = 22, Children = { Kit.Press(appPill, "Pleyerni ochish", Media.OpenApp).Do(b => b.HorizontalAlignment = HorizontalAlignment.Left), eq } };
        left.HorizontalAlignment = HorizontalAlignment.Right;
        var controls = Kit.Row(Control(Kit.Icon("\uE892", 15), "Oldingi", Media.Previous), Control(play, "Ijro yoki pauza", Media.Toggle), Control(Kit.Icon("\uE893", 15), "Keyingi", Media.Next))
            .Do(r => r.HorizontalAlignment = HorizontalAlignment.Center);
        var bottom = Kit.Column(bar, new Grid { Children = { now, left } }, controls).Do(c => c.VerticalAlignment = VerticalAlignment.Bottom);
        player.Children.Add(Kit.Column(top, title.With(t: 5), artist.With(t: 1))); player.Children.Add(bottom);
        player.Height = 128;
        var middle = new Grid { Margin = new(16, 0, 16, 0), Children = { player, empty } };
        SetColumn(middle, 1); Children.Add(middle);
        bar.Dragged = p => now.Text = TimerModel.Format(p * Media.Duration, false);
        bar.Released = p => { if (Media.Duration > 0) Media.Seek(p * Media.Duration); };

        var card = new Border { Width = 100, Height = 128, CornerRadius = new(18), Padding = new(11), Background = new LinearGradientBrush(Color.FromRgb(33, 82, 153), Color.FromRgb(77, 140, 209), 90),
            Child = new Grid { Children = { Kit.Column(city, temp.With(t: -2)), Kit.Column(sky.With(b: 7), range).Do(c => c.VerticalAlignment = VerticalAlignment.Bottom) } } };
        var weather = Kit.Press(card, "Ob-havo", () => Host.Select(Tab.Weather)); SetColumn(weather, 2); Children.Add(weather);
        tick.Tick += (_, _) => Time();
    }
    private static Button Control(TextBlock icon, string label, Action act) => Kit.Press(new Border { Width = 34, Height = 28, Background = Brushes.Transparent, Child = icon }, label, act).With(l: 15, r: 15);

    public override void Shown() { Media.Changed += Draw; Weather.Changed += Sky; Draw(); Sky(); }
    public override void Hidden() { Media.Changed -= Draw; Weather.Changed -= Sky; tick.Stop(); eq.Set(false, Media.Tint); }

    private void Draw()
    {
        var on = Media.HasTrack;
        player.Visibility = on ? Visibility.Visible : Visibility.Collapsed; empty.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        if (art.ImageSource != Media.Art) art.ImageSource = Media.Art;
        cover.Background = Media.Art is null ? Kit.White(0.1) : art; note.Visibility = Media.Art is null ? Visibility.Visible : Visibility.Hidden;
        title.Text = Media.Title; artist.Text = Media.Artist; app.Text = Media.App; appPill.Visibility = Media.App.Length > 0 ? Visibility.Visible : Visibility.Hidden;
        play.Text = Media.Playing ? "\uE769" : "\uE768";
        eq.Set(on && Media.Playing, Media.Tint);
        if (on && Media.Playing) tick.Start(); else tick.Stop();
        Time();
    }
    private void Time()
    {
        if (bar.Held) return;
        double e = Media.Elapsed, d = Media.Duration;
        bar.Part = d > 0 ? e / d : 0; now.Text = TimerModel.Format(e, false); left.Text = d > 0 ? "−" + TimerModel.Format(Math.Max(0, d - e), false) : "";
    }
    private void Sky()
    {
        city.Text = Settings.Current.City.Name; var w = Weather.Now;
        temp.Text = w is null ? "—" : w.Temp + "°"; range.Text = w is null ? "" : $"↑{w.High}°  ↓{w.Low}°"; sky.Sky = w?.Sky ?? NotchHub.Sky.Cloud;
    }
}

// MARK: Files

sealed class FilesPage : Page
{
    private readonly System.Windows.Shapes.Rectangle frame = new() { RadiusX = 16, RadiusY = 16, StrokeThickness = 1.5, StrokeDashArray = [4, 3.3] };
    private readonly UIElement empty = Kit.Empty("\uE8B7", "Fayllarni shu yerga tashlang", "Keyin istalgan joyga sudrab olib chiqasiz");
    private readonly StackPanel cells = new() { Orientation = Orientation.Horizontal, Margin = new(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel extra;
    private readonly Pill copy;

    public FilesPage()
    {
        RowDefinitions.Add(new() { Height = new(30) }); RowDefinitions.Add(new());
        copy = new Pill("Nusxalash", "\uE8C8", () => ClipWatcher.CopyFiles(ShelfStore.Items, _ => { }));
        extra = Kit.Row(new Pill("Ulashish", "\uE72D", ShareAll, "Yaqin qurilmaga yoki boshqa ilovaga yuborish"), copy, new Pill("Tozalash", "\uE711", ShelfStore.Clear, "Faqat ro'yxatdan olib tashlaydi, fayllar joyida qoladi"));
        Children.Add(Kit.Label("Fayllar", 13, 1, FontWeights.SemiBold).Do(l => l.VerticalAlignment = VerticalAlignment.Center).With(b: 8));
        Children.Add(Kit.Row(new Pill("Qo'shish", "\uE710", Pick), extra).Do(r => r.HorizontalAlignment = HorizontalAlignment.Right).With(b: 8));
        var area = new Grid { Children = { frame, empty, Kit.Scroll(cells, sideways: true) } };
        SetRow(area, 1); Children.Add(area);
        Targeted = false;
    }
    public bool Targeted { set { frame.Fill = Kit.White(value ? 0.14 : 0.05); frame.Stroke = value ? Kit.Blue : Kit.White(0.2); } }

    public override void Shown() { ShelfStore.Changed += Draw; Draw(); }
    public override void Hidden() { ShelfStore.Changed -= Draw; Targeted = false; }

    private void Draw()
    {
        var some = ShelfStore.Items.Count > 0;
        empty.Visibility = some ? Visibility.Collapsed : Visibility.Visible; extra.Visibility = some ? Visibility.Visible : Visibility.Collapsed;
        cells.Children.Clear();
        foreach (var p in ShelfStore.Items) cells.Children.Add(Cell(p));
    }

    private static UIElement Cell(string path)
    {
        var name = Kit.Label(ClipItem.NameOf(path), 10).Do(t => { t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.Height = 27; t.VerticalAlignment = VerticalAlignment.Top; }).With(t: 4);
        var tools = Kit.Row(Kit.Mini("\uE838", "Papkada ko'rsatish", () => Reveal(path)), Kit.Mini("\uE711", "Ro'yxatdan olib tashlash", () => ShelfStore.Remove(path)))
            .Do(r => { r.HorizontalAlignment = HorizontalAlignment.Right; r.VerticalAlignment = VerticalAlignment.Top; r.Visibility = Visibility.Hidden; });
        var cell = new DragCell { CornerRadius = new(10), Background = Brushes.Transparent, Padding = new(5), Child = Kit.Column(new Thumb { Path = path, Width = 56, Height = 46 }, name),
            Give = () => ClipWatcher.Files(new DataObject(), [path]), Clicked = n => { if (n == 2) Launch(path); } };
        var g = new Grid { Width = 82, Margin = new(0, 0, 6, 0), ToolTip = path, Children = { cell, tools } };
        g.MouseEnter += (_, _) => { cell.Background = Kit.White(0.12); tools.Visibility = Visibility.Visible; };
        g.MouseLeave += (_, _) => { cell.Background = Brushes.Transparent; tools.Visibility = Visibility.Hidden; };
        return g;
    }
    private static void Launch(string path) { try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or FileNotFoundException) { } }
    private static void Reveal(string path) => Process.Start("explorer.exe", $"/select,\"{path}\"");

    private void Pick()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Fayl qo'shish", CheckFileExists = true };
        Host.Busy = true; Host.TakeKeyboard();
        try { if (d.ShowDialog(Host) == true) ShelfStore.Add(d.FileNames); } finally { Host.Busy = false; }
    }
    private void ShareAll()
    {
        Host.TakeKeyboard();
        var files = ShelfStore.Items.Where(ShelfStore.Exists).ToList();
        if (files.Count > 0 && Share.Files(new System.Windows.Interop.WindowInteropHelper(Host).Handle, files)) Host.HoldUntil = DateTime.UtcNow.AddSeconds(20);
        else System.Media.SystemSounds.Beep.Play();
    }
}

// MARK: Clipboard

sealed class ClipPair(ClipItem a, ClipItem? b) { public ClipItem A = a; public ClipItem? B = b; }

/// Two items side by side. The list makes only the rows that are visible and reuses them while scrolling.
sealed class ClipRow : UniformGrid
{
    public static Guid Copied;
    private readonly ClipCell a = new(), b = new();
    public ClipRow()
    {
        Columns = 2; Height = 64; Children.Add(a.With(r: 4, b: 8)); Children.Add(b.With(l: 4, b: 8));
        DataContextChanged += (_, _) => { if (DataContext is ClipPair p) { a.Show(p.A); b.Show(p.B); } };
    }
}

sealed class ClipCell : Grid
{
    private readonly DragCell box = new() { CornerRadius = new(12), Padding = new(8, 0, 8, 0) };
    private readonly Thumb thumb = new() { Width = 36, Height = 36 };
    private readonly Border glyphBox; private readonly TextBlock glyph = Kit.Icon("", 14, 0.7), text = Kit.Label("", 11.5), pin = Kit.Icon("\uE718", 9), info = Kit.Label("", 9.5, 0.45);
    private readonly StackPanel tools = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(4), Visibility = Visibility.Hidden };
    private ClipItem? item;

    public ClipCell()
    {
        text.TextWrapping = TextWrapping.Wrap; text.MaxHeight = 32; pin.Foreground = Kit.Yellow; pin.Margin = new(0, 0, 4, 0);
        glyphBox = new Border { Width = 34, Height = 34, CornerRadius = new(8), Background = Kit.White(0.1), Child = glyph };
        var picture = new Grid { Width = 36, Margin = new(0, 0, 9, 0), Children = { thumb, glyphBox } };
        box.Child = Kit.Dock(Dock.Left, picture, Kit.Column(text, Kit.Row(pin, info).With(t: 2)).Do(c => c.VerticalAlignment = VerticalAlignment.Center));
        box.Background = Kit.White(0.08);
        box.Give = () => item is null ? null : ClipWatcher.Data(item, drag: true);
        box.Clicked = n => { if (n == 1 && item is { } i) (Window.GetWindow(this) as Panel)?.Use(i); };
        Children.Add(box); Children.Add(tools);
        MouseEnter += (_, _) => { box.Background = Kit.White(0.16); Tools(); tools.Visibility = Visibility.Visible; };
        MouseLeave += (_, _) => { box.Background = Kit.White(0.08); tools.Visibility = Visibility.Hidden; };
    }

    public void Show(ClipItem? i)
    {
        item = i; Visibility = i is null ? Visibility.Hidden : Visibility.Visible;
        if (i is null) return;
        thumb.Path = i.Picture; thumb.Visibility = i.Picture is null ? Visibility.Hidden : Visibility.Visible;
        glyphBox.Visibility = i.Picture is null ? Visibility.Visible : Visibility.Hidden; glyph.Text = i.IsLink ? "\uE71B" : "\uE8E4";
        text.Text = i.Preview; pin.Visibility = i.Pinned ? Visibility.Visible : Visibility.Collapsed;
        var copied = ClipRow.Copied == i.Id;
        info.Text = copied ? "Nusxalandi" : i.App.Length > 0 ? $"{i.App} · {i.Date:HH:mm}" : $"{i.Date:HH:mm}";
        info.Foreground = copied ? Kit.Green : Kit.White(0.45);
        if (IsMouseOver) Tools();
    }
    private void Tools()
    {
        tools.Children.Clear();
        if (item is not { } i) return;
        if (i.Kind == ClipKind.Files) tools.Children.Add(Kit.Mini("\uE8B7", "Fayllar bo'limiga qo'shish", () => ShelfStore.Add(i.Paths)));
        tools.Children.Add(Kit.Mini(i.Pinned ? "\uE77A" : "\uE718", i.Pinned ? "Qadashni bekor qilish" : "Qadab qo'yish", () => ClipStore.TogglePin(i), i.Pinned));
        tools.Children.Add(Kit.Mini("\uE711", "O'chirish", () => ClipStore.Remove(i)));
    }
}

sealed class ClipboardPage : Page
{
    private readonly Field search = new("Qidirish");
    private readonly ItemsControl list = new() { Focusable = false };
    private readonly Border none = new();
    private readonly Pill[] kinds;
    private ClipKind? kind;

    public ClipboardPage()
    {
        RowDefinitions.Add(new() { Height = new(32) }); RowDefinitions.Add(new());
        kinds = [new("Hammasi", null, () => Pick(null)), new("Matn", null, () => Pick(ClipKind.Text)), new("Rasm", null, () => Pick(ClipKind.Image)), new("Fayl", null, () => Pick(ClipKind.Files))];
        var clear = new Pill("Tozalash", "\uE74D", ClipStore.Clear, "Qadalganlardan tashqari hammasini o'chirish");
        var box = new Border { Height = 24, CornerRadius = new(12), Background = Kit.White(0.1), Padding = new(9, 0, 9, 0), Child = Kit.Dock(Dock.Left, Kit.Icon("\uE721", 11, 0.5).With(r: 4), search) };
        var pills = Kit.Row([.. kinds, clear]); DockPanel.SetDock(pills, Dock.Right);
        Children.Add(new DockPanel { Margin = new(0, 0, 0, 8), Children = { pills, box } });

        list.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ItemsControl'>" +
            "<ScrollViewer CanContentScroll='True' Focusable='False' VerticalScrollBarVisibility='Hidden' HorizontalScrollBarVisibility='Disabled'><ItemsPresenter/></ScrollViewer></ControlTemplate>");
        list.ItemsPanel = new(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
        list.ItemTemplate = new() { VisualTree = new FrameworkElementFactory(typeof(ClipRow)) };
        VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling); VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
        SetRow(list, 1); SetRow(none, 1); Children.Add(list); Children.Add(none);

        search.Box.TextChanged += (_, _) => Draw();
        search.Box.KeyDown += (_, e) => { if (e.Key == Key.Enter && ClipStore.Find(search.Box.Text, kind).FirstOrDefault() is { } i) { Host.Use(i); e.Handled = true; } };
        Pick(null);
    }
    private void Pick(ClipKind? k)
    {
        kind = k; kinds[0].On = k is null; kinds[1].On = k == ClipKind.Text; kinds[2].On = k == ClipKind.Image; kinds[3].On = k == ClipKind.Files;
        Draw();
    }
    public override void Shown()
    {
        ClipStore.Changed -= Draw; ClipStore.Changed += Draw; Draw();
        if (Host.ViaKeyboard) Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Field.Focus(search.Box));
    }
    public override void Hidden() { ClipStore.Changed -= Draw; search.Box.Text = ""; Pick(null); }

    public void Draw()
    {
        var found = ClipStore.Find(search.Box.Text, kind);
        list.ItemsSource = found.Chunk(2).Select(c => new ClipPair(c[0], c.Length > 1 ? c[1] : null)).ToList();
        list.Visibility = found.Count > 0 ? Visibility.Visible : Visibility.Hidden; none.Visibility = found.Count > 0 ? Visibility.Hidden : Visibility.Visible;
        if (found.Count == 0) none.Child = Kit.Empty("\uE77F", search.Box.Text.Length == 0 ? "Hozircha bo'sh" : "Topilmadi",
            Settings.Current.RecordClipboard ? "Nusxalangan matn, rasm va fayllar shu yerda chiqadi" : "Yozib borish sozlamalarda o'chirilgan");
    }
}

// MARK: Calendar

/// Windows gives calendar events only to store apps, so this one shows dates and opens the calendar app for the rest.
sealed class CalendarPage : Page
{
    private static readonly string[] months = ["Yanvar", "Fevral", "Mart", "Aprel", "May", "Iyun", "Iyul", "Avgust", "Sentabr", "Oktabr", "Noyabr", "Dekabr"],
        names = ["Yakshanba", "Dushanba", "Seshanba", "Chorshanba", "Payshanba", "Juma", "Shanba"];
    private DateTime month = DateTime.Today, day = DateTime.Today;
    private readonly TextBlock head = Kit.Label("", 13, 1, FontWeights.SemiBold), big = Kit.Label("", 54, 1, FontWeights.Light), week = Kit.Label("", 14, 1, FontWeights.SemiBold), info = Kit.Label("", 11, 0.6);
    private readonly UniformGrid grid = new() { Columns = 7 };

    public CalendarPage()
    {
        ColumnDefinitions.Add(new() { Width = new(250) }); ColumnDefinitions.Add(new());
        var tools = Kit.Row(Kit.Mini("\uE76B", "Oldingi oy", () => Move(-1)), Kit.Mini("\uE915", "Bugun", () => { month = day = DateTime.Today; Draw(); }), Kit.Mini("\uE76C", "Keyingi oy", () => Move(1)));
        Children.Add(Kit.Column(Kit.Dock(Dock.Right, tools, head).With(b: 4), grid));
        var side = Kit.Column(big, week, info.With(t: 3), new Pill("Kalendar ilovasini ochish", "\uE787", OpenApp).With(t: 14).Do(p => p.HorizontalAlignment = HorizontalAlignment.Left));
        side.Margin = new(34, 0, 0, 0); SetColumn(side, 1); Children.Add(side);
        MouseWheel += (_, e) => Move(e.Delta > 0 ? -1 : 1);
        Draw();
    }
    public override void Shown() { month = day = DateTime.Today; Draw(); }
    private void Move(int n) { month = month.AddMonths(n); Draw(); }

    private void Draw()
    {
        head.Text = $"{months[month.Month - 1]} {month.Year}";
        grid.Children.Clear();
        foreach (var n in new[] { "Du", "Se", "Cho", "Pay", "Ju", "Sha", "Yak" }) grid.Children.Add(Kit.Label(n, 9, 0.45, FontWeights.Medium).Do(Kit.Center).With(b: 2));
        var first = new DateTime(month.Year, month.Month, 1); first = first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
        for (var i = 0; i < 42; i++)
        {
            var d = first.AddDays(i); var today = d == DateTime.Today;
            var box = new Border { Width = 28, Height = 21, CornerRadius = new(10.5), Background = today ? Kit.Pink : d == day ? Kit.White(0.22) : Brushes.Transparent,
                Child = Kit.Label(d.Day.ToString(), 11, d.Month == month.Month ? 1 : 0.3, today ? FontWeights.Bold : FontWeights.Normal).Do(Kit.Center) };
            grid.Children.Add(Kit.Press(box, "", () => { day = d; Draw(); }).With(b: 1));
        }
        big.Text = day.Day.ToString(); week.Text = $"{names[(int)day.DayOfWeek]}, {months[day.Month - 1].ToLowerInvariant()} {day.Year}";
        var gap = (day - DateTime.Today).Days;
        info.Text = $"{ISOWeek.GetWeekOfYear(day)}-hafta · " + gap switch { 0 => "bugun", 1 => "ertaga", -1 => "kecha", > 0 => $"{gap} kundan keyin", _ => $"{-gap} kun oldin" };
    }
    private void OpenApp()
    {
        try { Process.Start(new ProcessStartInfo("outlookcal:") { UseShellExecute = true }); Host.CloseDrawer(); }
        catch (System.ComponentModel.Win32Exception) { info.Text = "Kalendar ilovasi topilmadi"; }
    }
}

// MARK: Timer

sealed class TimerPage : Page
{
    private readonly Pill down, watch; private readonly (int Minutes, Pill Pill)[] presets;
    private readonly StackPanel presetRow = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Ring ring = new() { Width = 70, Height = 70, Margin = new(0, 0, 16, 0) };
    private readonly TextBlock time = Kit.Label("", 42, 1, FontWeights.Light), over = Kit.Label("Vaqt tugadi!", 12, 1, FontWeights.SemiBold).Do(t => t.Foreground = Kit.Orange), go;
    private readonly Button less, more;
    private readonly DispatcherTimer tick = new(DispatcherPriority.Render);

    public TimerPage()
    {
        RowDefinitions.Add(new() { Height = GridLength.Auto }); RowDefinitions.Add(new());
        down = new("Taymer", "\uE823", () => TimerModel.SetMode(false)); watch = new("Sekundomer", "\uE916", () => TimerModel.SetMode(true)); down.Margin = new(0);
        presets = new[] { 1, 5, 10, 15, 25, 45 }.Select(m => (m, new Pill($"{m} daq", null, () => TimerModel.SetMinutes(m)))).ToArray();
        foreach (var (_, p) in presets) presetRow.Children.Add(p);
        Children.Add(Kit.Row(down, watch)); Children.Add(presetRow);

        System.Windows.Documents.Typography.SetNumeralAlignment(time, FontNumeralAlignment.Tabular);
        var face = Kit.Row(ring, Kit.Column(time, over).Do(c => c.VerticalAlignment = VerticalAlignment.Center));
        less = Kit.Round("\uE738", "Bir daqiqa kamaytirish", Kit.White(0.14), () => TimerModel.SetMinutes(TimerModel.Total / 60 - 1));
        more = Kit.Round("\uE710", "Bir daqiqa qo'shish", Kit.White(0.14), () => TimerModel.SetMinutes(TimerModel.Total / 60 + 1));
        var again = Kit.Round("\uE72C", "Qaytadan", Kit.White(0.14), () => { if (TimerModel.Stopwatch) TimerModel.ResetWatch(); else TimerModel.Reset(); });
        var start = Kit.Round("\uE768", "Boshlash yoki pauza", Kit.Orange, () => { if (TimerModel.Stopwatch) TimerModel.ToggleWatch(); else TimerModel.Toggle(); });
        go = (TextBlock)((Border)start.Content).Child;
        var body = new Grid { Children = { face, Kit.Row(less, more, again, start).Do(r => { r.HorizontalAlignment = HorizontalAlignment.Right; r.VerticalAlignment = VerticalAlignment.Center; }) } };
        SetRow(body, 1); Children.Add(body);
        tick.Tick += (_, _) => Time();
    }
    public override void Shown() { TimerModel.Changed += Draw; Draw(); }
    public override void Hidden() { TimerModel.Changed -= Draw; tick.Stop(); }

    private void Draw()
    {
        var w = TimerModel.Stopwatch; var on = w ? TimerModel.WatchRunning : TimerModel.Running;
        down.On = !w; watch.On = w; foreach (var (m, p) in presets) p.On = TimerModel.Total == m * 60;
        presetRow.Visibility = ring.Visibility = less.Visibility = more.Visibility = w ? Visibility.Collapsed : Visibility.Visible;
        over.Visibility = !w && TimerModel.Finished ? Visibility.Visible : Visibility.Collapsed;
        go.Text = on ? "\uE769" : "\uE768";
        tick.Interval = TimeSpan.FromMilliseconds(w ? 50 : 250); if (on) tick.Start(); else tick.Stop();
        Time();
    }
    private void Time()
    {
        if (TimerModel.Stopwatch) { var t = TimerModel.Watch; time.Text = $"{TimerModel.Format(t, false)},{(int)(t * 100) % 100:00}"; }
        else { time.Text = TimerModel.Format(TimerModel.Remaining); ring.Part = TimerModel.Remaining / Math.Max(1, TimerModel.Total); }
    }
}

// MARK: Weather

sealed class WeatherPage : Page
{
    public override void Shown() { Weather.Changed += Draw; Draw(); }
    public override void Hidden() => Weather.Changed -= Draw;

    private void Draw()
    {
        Children.Clear(); RowDefinitions.Clear();
        if (Weather.Now is not { } w)
        {
            var c = Kit.Column(Kit.Empty("\uE753", Weather.Failed ? "Ob-havo yuklanmadi" : "Yuklanmoqda…", Weather.Failed ? "Internetni tekshiring" : Settings.Current.City.Name));
            if (Weather.Failed) c.Children.Add(new Pill("Qayta urinish", null, Weather.Refresh).With(t: 8).Do(p => p.HorizontalAlignment = HorizontalAlignment.Center));
            c.VerticalAlignment = VerticalAlignment.Center; Children.Add(c);
            return;
        }
        RowDefinitions.Add(new() { Height = new(50) }); RowDefinitions.Add(new());
        Children.Add(Kit.Row(new SkyIcon(40, w.Sky).With(r: 12), Kit.Label(w.Temp + "°", 42, 1, FontWeights.Light).With(r: 14),
            Kit.Column(Kit.Label(Settings.Current.City.Name, 14, 1, FontWeights.SemiBold), Kit.Label($"{w.Summary} · ↑{w.High}° ↓{w.Low}°", 11, 0.65).With(t: 2)).Do(c => c.VerticalAlignment = VerticalAlignment.Center)));
        Children.Add(Kit.Row(Fact($"{w.Feels}°", "Seziladi"), Fact($"{w.Humidity}%", "Namlik"), Fact($"{w.Wind} m/s", "Shamol")).Do(r => { r.HorizontalAlignment = HorizontalAlignment.Right; r.VerticalAlignment = VerticalAlignment.Center; }));

        var g = new Grid(); g.ColumnDefinitions.Add(new() { Width = new(w.Hours.Count, GridUnitType.Star) }); g.ColumnDefinitions.Add(new() { Width = new(13) }); g.ColumnDefinitions.Add(new() { Width = new(w.Days.Count, GridUnitType.Star) });
        UniformGrid a = new() { Rows = 1 }, b = new() { Rows = 1 };
        foreach (var s in w.Hours) a.Children.Add(Part(s)); foreach (var s in w.Days) b.Children.Add(Part(s));
        var line = new Border { Width = 1, Background = Kit.White(0.15) }; SetColumn(line, 1); SetColumn(b, 2);
        g.Children.Add(a); g.Children.Add(line); g.Children.Add(b);
        var box = new Border { CornerRadius = new(16), Background = Kit.White(0.07), Padding = new(4, 8, 4, 8), Margin = new(0, 8, 0, 0), Child = g }; SetRow(box, 1); Children.Add(box);
    }
    private static UIElement Fact(string v, string l) => Kit.Column(Kit.Label(v, 13, 1, FontWeights.SemiBold).Do(Kit.Center), Kit.Label(l, 9, 0.5).Do(Kit.Center).With(t: 2)).Do(c => c.Width = 58);
    private static UIElement Part(Slot s) => Kit.Column(Kit.Label(s.Label, 10, 0.6).Do(Kit.Center), new SkyIcon(20, s.Sky).With(t: 3, b: 2), Kit.Label(s.High + "°", 11, 1, FontWeights.SemiBold).Do(Kit.Center), Kit.Label(s.Low is { } l ? l + "°" : " ", 10, 0.5).Do(Kit.Center))
        .Do(c => c.VerticalAlignment = VerticalAlignment.Center);
}

// MARK: Notes

sealed class NotesPage : Page
{
    private readonly Field field = new("Tez eslatma yozing. O'zi saqlanadi.", 13, many: true);
    private readonly DispatcherTimer save = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private static string File => Store.At("note.txt");
    private static string text = "";
    private bool loading;

    public NotesPage()
    {
        Children.Add(new Border { CornerRadius = new(16), Background = Kit.White(0.08), Padding = new(12, 10, 12, 10), Child = field });
        try { text = System.IO.File.ReadAllText(File); } catch (IOException) { }
        field.Box.TextChanged += (_, _) => { if (loading) return; text = field.Box.Text; save.Stop(); save.Start(); };
        save.Tick += (_, _) => Write();
    }
    // Another screen's panel may have changed the note.
    public override void Shown() { loading = true; if (field.Box.Text != text) field.Box.Text = text; loading = false; if (Host.ViaKeyboard) Field.Focus(field.Box); }
    public override void Hidden() { if (save.IsEnabled) Write(); }
    private void Write()
    {
        save.Stop();
        try { System.IO.File.WriteAllText(File + ".tmp", text); System.IO.File.Move(File + ".tmp", File, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write(e); }
    }
}

// MARK: System

sealed class SystemPage : Page
{
    private sealed class Gauge : Border
    {
        private readonly TextBlock value = Kit.Label("", 20, 1, FontWeights.SemiBold), icon; private readonly Bar bar = new() { Line = 4, Height = 4 };
        public Gauge(string name, string glyph, Brush tint)
        {
            CornerRadius = new(14); Background = Kit.White(0.07); Padding = new(10, 8, 10, 10);
            icon = Kit.Icon(glyph, 12).With(r: 6); icon.Foreground = tint; bar.Fill = tint;
            Child = Kit.Column(Kit.Row(icon, Kit.Label(name, 11, 0.7)), value.With(t: 2, b: 5), bar);
        }
        public void Set(double v, Brush? tint = null, string? glyph = null)
        {
            value.Text = $"{Math.Round(v * 100)}%"; bar.Part = v;
            if (tint is not null) icon.Foreground = bar.Fill = tint; if (glyph is not null) icon.Text = glyph;
        }
    }
    private readonly Gauge cpu = new("CPU", "\uE950", Kit.Cyan), memory = new("Xotira", "\uE9D9", Kit.Green), disk = new("Disk", "\uEDA2", Kit.Purple), battery = new("Batareya", "\uE83F", Kit.Yellow);
    private readonly Grid gauges = new();
    private readonly TextBlock speaker = Kit.Icon("\uE767", 14), percent = Kit.Label("", 11), none = Kit.Label("Ovoz qurilmasi topilmadi", 11, 0.55);
    private readonly Bar volume = new() { Height = 16, Knob = true };
    private readonly Pill awake; private readonly StackPanel outputs = new() { Orientation = Orientation.Horizontal };
    private List<Machine.Output> drawn = []; private readonly List<Pill> pills = [];
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(2) };

    public SystemPage()
    {
        RowDefinitions.Add(new() { Height = GridLength.Auto }); RowDefinitions.Add(new() { Height = new(42) }); RowDefinitions.Add(new());
        foreach (var g in new[] { cpu, memory, disk, battery }) { gauges.ColumnDefinitions.Add(new()); Grid.SetColumn(g, gauges.Children.Count); gauges.Children.Add(g); g.Margin = new(5, 0, 5, 0); }
        gauges.Margin = new(-5, 0, -5, 0);
        Children.Add(gauges);
        awake = new("Uxlamasin", "\uEC32", Machine.ToggleAwake, "Ekran o'chib qolmasin");
        percent.Width = 36; percent.TextAlignment = TextAlignment.Right; DockPanel.SetDock(awake, Dock.Right); DockPanel.SetDock(percent, Dock.Right);
        var line = new DockPanel { Children = { Kit.Press(new Border { Width = 26, Height = 26, Background = Brushes.Transparent, Child = speaker }, "Ovozni o'chirish", Machine.ToggleMute).With(r: 8), awake, percent, new Grid { Children = { volume, none } } } };
        SetRow(line, 1); Children.Add(line);
        var list = Kit.Scroll(outputs, sideways: true); SetRow(list, 2); Children.Add(list);
        volume.Dragged = p => Machine.SetVolume((float)p);
        tick.Tick += (_, _) => Machine.Refresh();
    }
    public override void Shown() { Machine.Changed += Draw; Draw(); Machine.Refresh(); tick.Start(); }
    public override void Hidden() { Machine.Changed -= Draw; tick.Stop(); }

    private void Draw()
    {
        cpu.Set(Machine.Cpu); memory.Set(Machine.Memory); disk.Set(Machine.Disk);
        battery.Visibility = Machine.Battery is null ? Visibility.Collapsed : Visibility.Visible;
        gauges.ColumnDefinitions[3].Width = Machine.Battery is null ? new(0) : new(1, GridUnitType.Star);
        if (Machine.Battery is { } b) battery.Set(b / 100.0, b < 20 ? Kit.Red : Kit.Yellow, Machine.Charging ? "\uE83E" : "\uE83F");
        var v = Machine.Volume;
        volume.Visibility = v is null ? Visibility.Hidden : Visibility.Visible; none.Visibility = v is null ? Visibility.Visible : Visibility.Hidden;
        volume.Part = v ?? 0; percent.Text = v is { } x ? $"{Math.Round(x * 100)}%" : ""; speaker.Text = Machine.Muted || v == 0 ? "\uE74F" : "\uE767"; awake.On = Machine.Awake;
        if (!drawn.SequenceEqual(Machine.Outputs))
        {
            drawn = Machine.Outputs; outputs.Children.Clear(); pills.Clear();
            foreach (var o in drawn) { var p = new Pill(o.Name, "\uE7F5", () => Machine.Select(o)); if (pills.Count == 0) p.Margin = new(0); pills.Add(p); outputs.Children.Add(p); }
        }
        for (var i = 0; i < pills.Count; i++) pills[i].On = drawn[i].Id == Machine.Current;
    }
}

// MARK: Mirror

sealed class MirrorPage : Page
{
    private readonly ImageBrush live = new() { Stretch = Stretch.UniformToFill, RelativeTransform = new ScaleTransform(-1, 1, 0.5, 0.5) };
    private readonly Border box = new() { CornerRadius = new(18) };
    private readonly TextBlock text = Kit.Label("", 12, 0.65).Do(Kit.Center); private readonly StackPanel idle;
    public MirrorPage()
    {
        idle = Kit.Column(text, new Pill("Kamerani yoqish", "\uE960", Camera.Start).With(t: 10).Do(p => p.HorizontalAlignment = HorizontalAlignment.Center)); idle.VerticalAlignment = VerticalAlignment.Center;
        box.Child = idle; Children.Add(box); Draw();
    }
    public override void Shown() { Camera.Changed += Draw; Draw(); }
    public override void Hidden() { Camera.Changed -= Draw; Camera.Stop(); Draw(); }
    private void Draw()
    {
        live.ImageSource = Camera.Picture; box.Background = Camera.Picture is null ? Kit.White(0.07) : live;
        idle.Visibility = Camera.Picture is null ? Visibility.Visible : Visibility.Hidden;
        text.Text = Camera.Problem ?? (Camera.Starting ? "Kamera yoqilmoqda…" : "Kamera faqat shu bo'lim ochiq paytda ishlaydi");
    }
}

// MARK: Settings

sealed class SettingsPage : Page
{
    private readonly List<Switch> switches = [];
    private readonly TextBlock city = Kit.Label("", 12, 1, FontWeights.SemiBold), keys = Kit.Label("", 10, 0.5);
    private readonly Field search = new("Shahar nomi (masalan, Samarkand)");
    private readonly StackPanel found = new();

    public SettingsPage()
    {
        ColumnDefinitions.Add(new() { Width = new(290) }); ColumnDefinitions.Add(new());
        var s = Settings.Current;
        var rows = new StackPanel();
        void Add(string t, Func<bool> get, Action<bool> set) { var w = new Switch(t, get, v => { set(v); Settings.Save(); }); switches.Add(w); rows.Children.Add(w); }
        Add("Sichqoncha borganda ochilsin", () => s.OpenOnHover, v => s.OpenOnHover = v);
        Add("Tepada musiqa/taymer chizig'i", () => s.LiveActivity, v => s.LiveActivity = v);
        Add("Barcha ekranlarda ko'rsatish", () => s.AllScreens, v => s.AllScreens = v);
        Add("Clipboardni yozib borish", () => s.RecordClipboard, v => s.RecordClipboard = v);
        Add("Clipboard tarixini diskda saqlash", () => s.PersistClipboard, v => { s.PersistClipboard = v; ClipStore.Save(); });
        Add("Windows yoqilganda ishga tushsin", () => Login.Enabled, v => { try { Login.Set(v); } catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { Log.Write(e); } });
        Children.Add(rows);

        var box = new Border { Height = 24, CornerRadius = new(12), Background = Kit.White(0.1), Padding = new(10, 0, 10, 0), Margin = new(0, 7, 0, 0), Child = search };
        search.Box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Weather.Search(search.Box.Text); e.Handled = true; } };
        var quit = new Pill("Ilovadan chiqish", "\uE7E8", () => Application.Current.Shutdown()).With(t: 7).Do(p => p.HorizontalAlignment = HorizontalAlignment.Left);
        var side = new Grid { Margin = new(24, 0, 0, 0), Children = { Kit.Column(city, box, found), Kit.Column(keys, quit).Do(c => c.VerticalAlignment = VerticalAlignment.Bottom) } };
        SetColumn(side, 1); Children.Add(side);
    }
    public override void Shown() { Weather.Changed += Draw; foreach (var w in switches) w.Sync(); Draw(); }
    public override void Hidden() { Weather.Changed -= Draw; search.Box.Text = ""; }
    private void Draw()
    {
        city.Text = "Ob-havo shahri: " + Settings.Current.City.Name;
        keys.Text = App.KeysTaken ? "Tezkor tugmalarni boshqa ilova band qilgan" : "Ctrl+Alt+V  clipboard     Ctrl+Alt+N  panel     Esc  yopish";
        found.Children.Clear();
        foreach (var c in Weather.Results)
            found.Children.Add(new Pill($"{c.Name}, {c.Region}", "\uE707", () => { search.Box.Text = ""; Weather.Choose(c); }).With(t: 6).Do(p => p.HorizontalAlignment = HorizontalAlignment.Left));
    }
}
