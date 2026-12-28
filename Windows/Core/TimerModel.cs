namespace NotchHub;

static class TimerModel
{
    public static bool Stopwatch { get; private set; }
    public static double Total { get; private set; } = 25 * 60;
    public static bool Running { get; private set; }
    public static bool Started { get; private set; }
    public static bool Finished { get; private set; }
    public static bool WatchRunning { get; private set; }
    public static event Action? Changed;
    public static event Action? Done;

    private static double left = 25 * 60, watchBase;
    private static DateTime end, watchStart;
    private static Timer? fire;
    private static int run;   // tells an old alarm from the current one

    public static double Remaining => Running ? Math.Max(0, (end - DateTime.UtcNow).TotalSeconds) : left;
    public static double Watch => watchBase + (WatchRunning ? (DateTime.UtcNow - watchStart).TotalSeconds : 0);

    public static void SetMode(bool stopwatch) { Stopwatch = stopwatch; Changed?.Invoke(); }
    public static void SetMinutes(double m) => SetSeconds(Math.Clamp(m, 1, 600) * 60);
    public static void SetSeconds(double s) { Total = s; Reset(); }

    public static void Toggle()
    {
        if (Running) { left = Remaining; Running = false; Stop(); }
        else
        {
            if (left <= 0) left = Total;
            Finished = false; Started = Running = true;
            end = DateTime.UtcNow.AddSeconds(left);
            var n = ++run;
            fire = new Timer(_ => Ui.Post(() => { if (n == run) Finish(); }), null, TimeSpan.FromSeconds(left), Timeout.InfiniteTimeSpan);
        }
        Changed?.Invoke();
    }

    private static void Stop() { run++; fire?.Dispose(); fire = null; }
    public static void Reset() { Stop(); Running = Started = Finished = false; left = Total; Changed?.Invoke(); }
    private static void Finish() { Stop(); Running = Started = false; Finished = true; left = Total; Changed?.Invoke(); Done?.Invoke(); }

    public static void ToggleWatch()
    {
        if (WatchRunning) { watchBase = Watch; WatchRunning = false; } else { watchStart = DateTime.UtcNow; WatchRunning = true; }
        Changed?.Invoke();
    }
    public static void ResetWatch() { WatchRunning = false; watchBase = 0; Changed?.Invoke(); }

    public static string Format(double t, bool up = true)
    {
        var s = (int)(up ? Math.Ceiling(t) : t);
        return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}";
    }
}
