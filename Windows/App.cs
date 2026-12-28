using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace NotchHub;

sealed class App : Application
{
    public static bool KeysTaken { get; private set; }
    public static List<Panel> Panels { get; private set; } = [];
    private HwndSource? keys;
    private DispatcherTimer? look, rebuild;
    private bool allScreens;

    [STAThread]
    private static int Main(string[] args)
    {
#if DEBUG
        if (args is ["--selftest", var folder]) return SelfTest.Run(folder);
#endif
        using var again = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\NotchHub.Open", out var first);
        // There is no icon to click, so starting the app a second time shows the panel of the first one.
        if (!first) { again.Set(); return 0; }
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += (_, _) =>
        {
            Store.Init();
            app.Begin();
            ClipWatcher.Start(); Weather.Start(); Media.Start(); Login.Repair();
            ThreadPool.RegisterWaitForSingleObject(again, (_, _) => Ui.Post(() => Panels.FirstOrDefault()?.Open(stay: true)), null, -1, false);
            // Nothing is visible while closed, so show new users where the panel lives.
            if (Settings.FirstRun) Panels.FirstOrDefault()?.Open(stay: true);
        };
        return app.Run();
    }

    /// Everything except the services that watch the outside world; the self-test starts here too.
    public void Begin()
    {
        Ui.Post = a => Dispatcher.BeginInvoke(a);
        DispatcherUnhandledException += (_, e) => { Log.Write(e.Exception); e.Handled = true; };
        Settings.Load(); ClipStore.Start(); ShelfStore.Start();
        Machine.Refresh();   // first CPU sample, so the gauge has something to compare with
        TimerModel.Done += () => { Ring(); Panels.FirstOrDefault()?.Open(Tab.Timer, stay: true); };
        MakePanels();

        rebuild = new() { Interval = TimeSpan.FromMilliseconds(600) };
        rebuild.Tick += (_, _) => { rebuild.Stop(); MakePanels(); };
        SystemEvents.DisplaySettingsChanged += (_, _) => Ui.Post(() => { rebuild.Stop(); rebuild.Start(); });
        SystemEvents.PowerModeChanged += (_, e) => { if (e.Mode == PowerModes.Resume) Task.Delay(8000).ContinueWith(_ => Ui.Post(Weather.Refresh)); };
        // Later, because the switch that asks for this lives inside one of the panels.
        Settings.Changed += () => { if (allScreens != Settings.Current.AllScreens) { rebuild.Stop(); rebuild.Start(); } };

        // Looking at the pointer now and then is far cheaper than a mouse hook, which would delay every move on the system.
        look = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(100) };
        look.Tick += (_, _) => Look();
        look.Start();
        HotKeys();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        foreach (var p in Panels) p.TearDown();
        ClipStore.Flush();
        base.OnExit(e);
    }

    private void MakePanels()
    {
        foreach (var p in Panels) p.TearDown();
        allScreens = Settings.Current.AllScreens;
        var all = Native.Screens();
        Panels = (allScreens ? all : all.Where(s => s.Primary)).Select(s => new Panel(s)).ToList();
        Panels.FirstOrDefault()?.Warm();
    }

    private static void Look()
    {
        if (!Native.GetCursorPos(out var p)) return;   // the lock screen or an administrator prompt is up
        var key = Native.GetAsyncKeyState(1) | Native.GetAsyncKeyState(2);
        foreach (var x in Panels) x.Pointer(p, (key & 0x8000) != 0, (key & 1) != 0);
    }

    private void HotKeys()
    {
        keys = new HwndSource(new HwndSourceParameters("NotchHub keys") { ParentWindow = -3, WindowStyle = 0 });
        keys.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (msg == 0x312) HotKey(w == 1 ? Tab.Clipboard : Tab.Home);
            return 0;
        });
        const uint ctrlAlt = 0x4003;   // without auto-repeat
        var v = Native.RegisterHotKey(keys.Handle, 1, ctrlAlt, 'V'); var n = Native.RegisterHotKey(keys.Handle, 2, ctrlAlt, 'N');
        KeysTaken = !v || !n;
    }

    public static void HotKey(Tab t)
    {
        Native.GetCursorPos(out var p);
        (Panels.FirstOrDefault(x => x.Has(p)) ?? Panels.FirstOrDefault())?.Toggle(t);
    }

    private static void Ring()
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Alarm01.wav");
        try
        {
            var s = new System.Media.SoundPlayer(file); s.Play();
            // The Windows alarm sound is long; a few seconds are enough.
            Task.Delay(4000).ContinueWith(_ => { s.Stop(); s.Dispose(); });
        }
        catch (Exception e) when (e is FileNotFoundException or InvalidOperationException) { System.Media.SystemSounds.Exclamation.Play(); }
    }
}
