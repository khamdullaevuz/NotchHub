using System.Text.Json;

namespace NotchHub;

/// Files in %LOCALAPPDATA%\NotchHub, which only this Windows user can read.
static class Store
{
    public static string Folder { get; private set; } = "";

    public static void Init(string? folder = null)
    {
        Folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NotchHub");
        Directory.CreateDirectory(Folder);
    }

    public static string At(string name) => Path.Combine(Folder, name);

    public static T? Read<T>(string name) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(At(name))); } catch { return null; }
    }

    /// Writes next to the old file and swaps, so a crash never leaves half a file.
    public static void Write<T>(string name, T value)
    {
        try
        {
            var tmp = At(name + ".tmp");
            File.WriteAllText(tmp, JsonSerializer.Serialize(value));
            File.Move(tmp, At(name), true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

sealed class City
{
    public string Name { get; set; } = "Toshkent";
    public string Region { get; set; } = "O'zbekiston";
    public double Lat { get; set; } = 41.2995;
    public double Lon { get; set; } = 69.2401;
}

sealed class Settings
{
    public static Settings Current { get; private set; } = new();
    public static bool FirstRun { get; private set; }

    public bool AllScreens { get; set; }
    public bool OpenOnHover { get; set; } = true;
    public bool LiveActivity { get; set; } = true;
    public bool RecordClipboard { get; set; } = true;
    public bool PersistClipboard { get; set; } = true;
    public City City { get; set; } = new();
    public List<string> Shelf { get; set; } = [];

    public static event Action? Changed;

    public static void Load()
    {
        FirstRun = !File.Exists(Store.At("settings.json"));
        Current = Store.Read<Settings>("settings.json") ?? new();
        if (FirstRun) Save();
    }

    public static void Save() { Store.Write("settings.json", Current); Changed?.Invoke(); }
}

/// Runs work on the interface thread. The app sets it at launch.
static class Ui { public static Action<Action> Post = a => a(); }
