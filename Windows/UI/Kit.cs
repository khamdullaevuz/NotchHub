using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NotchHub;

/// Small building blocks shared by every tab.
static class Kit
{
    public static readonly FontFamily Text = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    public static readonly Brush Pink = Solid(Color.FromRgb(255, 55, 95)), Orange = Solid(Color.FromRgb(255, 159, 10)), Green = Solid(Color.FromRgb(48, 209, 88)),
        Blue = Solid(Color.FromRgb(10, 132, 255)), Yellow = Solid(Color.FromRgb(255, 214, 10)), Red = Solid(Color.FromRgb(255, 69, 58)),
        Cyan = Solid(Color.FromRgb(100, 210, 255)), Purple = Solid(Color.FromRgb(191, 90, 242));

    public static Brush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    public static Brush White(double opacity) => Solid(Color.FromArgb((byte)(opacity * 255), 255, 255, 255));

    public static TextBlock Label(string s = "", double size = 12, double opacity = 1, FontWeight? weight = null) => new()
    {
        Text = s, FontSize = size, FontFamily = Text, FontWeight = weight ?? FontWeights.Normal, Foreground = White(opacity),
        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
    };
    public static TextBlock Icon(string glyph, double size = 13, double opacity = 1) => new()
    {
        Text = glyph, FontSize = size, FontFamily = Icons, Foreground = White(opacity), IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    public static T With<T>(this T e, double l = 0, double t = 0, double r = 0, double b = 0) where T : FrameworkElement { e.Margin = new(l, t, r, b); return e; }
    public static T Do<T>(this T e, Action<T> f) { f(e); return e; }

    public static StackPanel Row(params UIElement[] kids) => Stack(Orientation.Horizontal, kids);
    public static StackPanel Column(params UIElement[] kids) => Stack(Orientation.Vertical, kids);
    private static StackPanel Stack(Orientation o, UIElement[] kids) { var s = new StackPanel { Orientation = o }; foreach (var k in kids) s.Children.Add(k); return s; }

    /// The last child takes the space that is left.
    public static DockPanel Dock(Dock side, params UIElement[] kids)
    {
        var d = new DockPanel();
        foreach (var k in kids) { DockPanel.SetDock(k, side); d.Children.Add(k); }
        return d;
    }

    private static readonly ControlTemplate bare = new(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };

    /// Not focusable: a click must not take the keyboard away from the program the user is in.
    public static Button Press(UIElement content, string label, Action act)
    {
        var b = new Button { Template = bare, Content = content, Focusable = false, Cursor = Cursors.Arrow, ToolTip = label.Length > 0 ? label : null };
        AutomationProperties.SetName(b, label);
        b.Click += (_, _) => act();
        b.PreviewMouseLeftButtonDown += (_, _) => b.Opacity = 0.55;
        b.PreviewMouseLeftButtonUp += (_, _) => b.Opacity = 1;
        b.MouseLeave += (_, _) => b.Opacity = 1;
        return b;
    }

    public static Button Mini(string glyph, string label, Action act, bool on = false) => Press(
        new Border { Width = 19, Height = 19, CornerRadius = new(9.5), Background = Solid(Color.FromRgb(71, 71, 71)), Child = Icon(glyph, 9).Do(i => { if (on) i.Foreground = Yellow; }) }, label, act)
        .Do(b => { b.Margin = new(3, 0, 0, 0); b.VerticalAlignment = VerticalAlignment.Top; });

    public static Button Round(string glyph, string label, Brush fill, Action act) => Press(
        new Border { Width = 42, Height = 42, CornerRadius = new(21), Background = fill, Child = Icon(glyph, 15) }, label, act).With(l: 18);

    public static UIElement Empty(string glyph, string title, string hint) => Column(
            Icon(glyph, 22, 0.5).With(b: 5), Label(title, 13, 1, FontWeights.SemiBold).Do(Center),
            Label(hint, 11, 0.55).Do(Center).Do(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new(0, 3, 0, 0); }))
        .Do(s => { s.VerticalAlignment = VerticalAlignment.Center; s.IsHitTestVisible = false; });
    public static void Center(TextBlock t) { t.HorizontalAlignment = HorizontalAlignment.Center; t.TextAlignment = TextAlignment.Center; }

    public static ScrollViewer Scroll(UIElement content, bool sideways = false)
    {
        var s = new ScrollViewer { Content = content, Focusable = false, VerticalScrollBarVisibility = sideways ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = sideways ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Disabled };
        if (sideways) s.PreviewMouseWheel += (_, e) => { s.ScrollToHorizontalOffset(s.HorizontalOffset - e.Delta); e.Handled = true; };
        return s;
    }
}

sealed class Pill : Button
{
    private readonly Border box; private readonly TextBlock text; private readonly TextBlock? icon;
    private static readonly ControlTemplate bare = new(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };

    public Pill(string title, string? glyph, Action act, string? hint = null)
    {
        Template = bare; Focusable = false; Margin = new(6, 0, 0, 0); ToolTip = hint; VerticalAlignment = VerticalAlignment.Center;
        text = Kit.Label(title, 11, 1, FontWeights.Medium);
        if (glyph is not null) icon = Kit.Icon(glyph, 10).With(r: 5);
        box = new Border { Height = 22, CornerRadius = new(11), Padding = new(9, 0, 9, 0), Child = icon is null ? text : Kit.Row(icon, text) };
        Content = box; AutomationProperties.SetName(this, title);
        Click += (_, _) => act();
        On = false;
    }
    public bool On
    {
        set { box.Background = Kit.White(value ? 0.9 : 0.12); text.Foreground = value ? Brushes.Black : Brushes.White; if (icon is not null) icon.Foreground = text.Foreground; }
    }
}

sealed class Switch : Button
{
    private readonly Border track = new() { Width = 30, Height = 17, CornerRadius = new(8.5) };
    private readonly Border knob = new() { Width = 13, Height = 13, CornerRadius = new(6.5), Background = Brushes.White, Margin = new(2) };
    private readonly Func<bool> get;
    private static readonly ControlTemplate bare = new(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };

    public Switch(string title, Func<bool> get, Action<bool> set)
    {
        this.get = get;
        Template = bare; Focusable = false; Margin = new(0, 0, 0, 10);
        track.Child = knob;
        Content = Kit.Dock(System.Windows.Controls.Dock.Right, track, Kit.Label(title)).Do(d => d.Background = Brushes.Transparent);
        AutomationProperties.SetName(this, title);
        Click += (_, _) => { set(!get()); Sync(); };
        Sync();
    }
    public void Sync()
    {
        var on = get();
        track.Background = on ? Kit.Green : Kit.White(0.2);
        knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        AutomationProperties.SetItemStatus(this, on ? "Yoqilgan" : "O'chirilgan");
    }
}

/// A text field that takes the keyboard only when it is clicked.
sealed class Field : Grid
{
    public readonly TextBox Box = new()
    {
        Background = Brushes.Transparent, BorderThickness = new(0), Foreground = Brushes.White, CaretBrush = Brushes.White, SelectionBrush = Kit.Blue,
        FontFamily = Kit.Text, Padding = new(0), VerticalContentAlignment = VerticalAlignment.Center, FocusVisualStyle = null,
    };
    private readonly TextBlock hint;

    public Field(string placeholder, double size = 12, bool many = false)
    {
        Box.FontSize = size;
        if (many) { Box.AcceptsReturn = true; Box.TextWrapping = TextWrapping.Wrap; Box.VerticalContentAlignment = VerticalAlignment.Top; Box.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden; }
        hint = Kit.Label(placeholder, size, 0.4).With(l: 3).Do(h => { h.IsHitTestVisible = false; if (many) h.VerticalAlignment = VerticalAlignment.Top; });
        Children.Add(hint); Children.Add(Box);
        AutomationProperties.SetName(Box, placeholder);
        Box.TextChanged += (_, _) => hint.Visibility = Box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        Box.PreviewMouseDown += (_, _) => Focus(Box);
        // The template's own hover border would flash blue otherwise.
        Box.Template = Template;
    }
    private static readonly ControlTemplate Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='TextBox'>" +
        "<Border Background='{TemplateBinding Background}'><ScrollViewer x:Name='PART_ContentHost' Focusable='False' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/></Border></ControlTemplate>");

    public static void Focus(TextBox b) { (Window.GetWindow(b) as Panel)?.TakeKeyboard(); Keyboard.Focus(b); }
}

/// A thin line that shows a part of a whole. With Dragged set it can also be moved.
sealed class Bar : FrameworkElement
{
    private double part; private Brush fill = Brushes.White;
    public double Part { get => part; set { value = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0; if (Math.Abs(value - part) < 0.0005 || Held) return; part = value; InvalidateVisual(); } }
    public Brush Fill { get => fill; set { if (fill == value) return; fill = value; InvalidateVisual(); } }
    public double Line = 5; public bool Knob;
    public Action<double>? Dragged, Released;
    public bool Held { get; private set; }

    protected override void OnRender(DrawingContext c)
    {
        double w = ActualWidth, h = ActualHeight, r = Line / 2, y = (h - Line) / 2;
        c.DrawRectangle(Brushes.Transparent, null, new(0, 0, w, h));
        c.DrawRoundedRectangle(Kit.White(0.2), null, new(0, y, w, Line), r, r);
        if (part > 0) c.DrawRoundedRectangle(fill, null, new(0, y, Math.Max(Line, w * part), Line), r, r);
        if (Knob) c.DrawEllipse(Brushes.White, null, new(6 + (w - 12) * part, h / 2), 6, 6);
    }
    private void Move(MouseEventArgs e) { part = Math.Clamp(e.GetPosition(this).X / Math.Max(1, ActualWidth), 0, 1); InvalidateVisual(); Dragged?.Invoke(part); }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { if (Dragged is null) return; Held = CaptureMouse(); Move(e); e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e) { if (Held) Move(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!Held) return; Move(e); var p = part; ReleaseMouseCapture(); Released?.Invoke(p); }
    protected override void OnLostMouseCapture(MouseEventArgs e) => Held = false;
}

/// Five dancing bars. The frame rate is kept low: each frame redraws a see-through window.
sealed class Equalizer : Canvas
{
    private readonly System.Windows.Shapes.Rectangle[] bars;
    private bool active;
    public Equalizer()
    {
        Width = 21; Height = 15;
        bars = Enumerable.Range(0, 5).Select(i =>
        {
            var b = new System.Windows.Shapes.Rectangle { Width = 2.5, Height = 14, RadiusX = 1.25, RadiusY = 1.25, RenderTransformOrigin = new(0.5, 0.5), RenderTransform = new ScaleTransform(1, 0.22) };
            SetLeft(b, i * 4.5); Children.Add(b); return b;
        }).ToArray();
    }
    public void Set(bool on, Color tint)
    {
        var brush = Kit.Solid(tint); foreach (var b in bars) b.Fill = brush;
        if (on == active) return;
        active = on;
        for (var i = 0; i < 5; i++)
        {
            DoubleAnimationUsingKeyFrames? a = null;
            if (on)
            {
                a = new() { Duration = TimeSpan.FromSeconds(1.5 + i * 0.23), RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-i * 0.41) };
                foreach (var v in new[] { 0.3, 0.9, 0.45, 1, 0.35, 0.7, 0.3 }) a.KeyFrames.Add(new LinearDoubleKeyFrame(v));
                Timeline.SetDesiredFrameRate(a, 15);
            }
            bars[i].RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
    }
}

sealed class Ring : FrameworkElement
{
    private double part = 1;
    public double Part { set { part = Math.Clamp(value, 0, 1); InvalidateVisual(); } }
    protected override void OnRender(DrawingContext c)
    {
        double r = ActualWidth / 2 - 3; Point m = new(ActualWidth / 2, ActualHeight / 2);
        c.DrawEllipse(null, new Pen(Kit.White(0.15), 6), m, r, r);
        var pen = new Pen(Kit.Orange, 6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (part >= 0.9999) { c.DrawEllipse(null, pen, m, r, r); return; }
        if (part <= 0) return;
        var a = part * 2 * Math.PI; var g = new StreamGeometry();
        using (var x = g.Open()) { x.BeginFigure(new(m.X, m.Y - r), false, false); x.ArcTo(new(m.X + r * Math.Sin(a), m.Y - r * Math.Cos(a)), new(r, r), 0, part > 0.5, SweepDirection.Clockwise, true, false); }
        c.DrawGeometry(null, pen, g);
    }
}

/// Weather pictures. Windows icon fonts have no coloured ones, so they are drawn here on a 24 × 24 grid.
sealed class SkyIcon : FrameworkElement
{
    private Sky sky;
    public Sky Sky { set { sky = value; InvalidateVisual(); } }
    public SkyIcon(double size, Sky sky = Sky.Cloud) { Width = Height = size; this.sky = sky; }
    private static readonly Geometry cloud = Geometry.Parse("M7,18 A4.5,4.5 0 0 1 6.6,9.02 A6,6 0 0 1 18.1,10.1 A4,4 0 0 1 18,18 Z"), moon = Geometry.Parse("M14,3 A9,9 0 1 0 21,15 A7.5,7.5 0 0 1 14,3 Z"),
        bolt = Geometry.Parse("M12.5,13 L9.5,18.5 L12,18.5 L11,23 L15.5,16.8 L12.8,16.8 L14.5,13 Z");

    protected override void OnRender(DrawingContext c)
    {
        c.PushTransform(new ScaleTransform(ActualWidth / 24, ActualHeight / 24));
        void At(double x, double y, double k, Action draw) { c.PushTransform(new MatrixTransform(k, 0, 0, k, x, y)); draw(); c.Pop(); }
        void Sun()
        {
            c.DrawEllipse(Kit.Yellow, null, new(12, 12), 4.6, 4.6);
            var p = new Pen(Kit.Yellow, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            for (var i = 0; i < 8; i++) { double a = i * Math.PI / 4, s = Math.Sin(a), k = Math.Cos(a); c.DrawLine(p, new(12 + s * 7.6, 12 + k * 7.6), new(12 + s * 10, 12 + k * 10)); }
        }
        void Cloud() => c.DrawGeometry(Brushes.White, null, cloud);
        void Moon() => c.DrawGeometry(Kit.Solid(Color.FromRgb(190, 200, 255)), null, moon);
        void Lines(Brush b, double y, double len, params double[] xs)
        {
            var p = new Pen(b, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            foreach (var x in xs) c.DrawLine(p, new(x, y), new(x - len * 0.4, y + len));
        }
        switch (sky)
        {
            case Sky.Sun: Sun(); break;
            case Sky.Moon: Moon(); break;
            case Sky.SunCloud: At(8, 0, 0.65, Sun); At(0, 3, 1, Cloud); break;
            case Sky.MoonCloud: At(10, 0, 0.6, Moon); At(0, 3, 1, Cloud); break;
            case Sky.Cloud: At(0, 0, 1, Cloud); break;
            case Sky.Fog: At(0, -3, 1, Cloud); foreach (var y in new[] { 18.0, 21.5 }) c.DrawRoundedRectangle(Kit.White(0.6), null, new(4, y, 16, 1.7), 0.8, 0.8); break;
            case Sky.Drizzle: At(0, -3, 1, Cloud); Lines(Kit.Cyan, 17.5, 2, 9, 15); break;
            case Sky.Rain: At(0, -3, 1, Cloud); Lines(Kit.Blue, 17.5, 4.5, 8, 12.5, 17); break;
            case Sky.Snow: At(0, -3, 1, Cloud); foreach (var p in new Point[] { new(8, 18.5), new(12.5, 21.5), new(17, 18.5) }) c.DrawEllipse(Kit.Cyan, null, p, 1.3, 1.3); break;
            case Sky.Storm: At(0, -4, 1, Cloud); c.DrawGeometry(Kit.Yellow, null, bolt); break;
        }
        c.Pop();
    }
}
