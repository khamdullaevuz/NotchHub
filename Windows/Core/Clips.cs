using System.Text.Json.Serialization;

namespace NotchHub;

enum ClipKind { Text, Image, Files }

sealed class ClipItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public ClipKind Kind { get; set; }
    public string Text { get; set; } = "";
    public string? ImageName { get; set; }
    public List<string> Paths { get; set; } = [];
    public string Key { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.Now;
    public bool Pinned { get; set; }
    public string App { get; set; } = "";

    [JsonIgnore] public string? ImagePath => ImageName is null ? null : Path.Combine(ClipStore.ImageFolder, Path.GetFileName(ImageName));
    [JsonIgnore] public string? Picture => ImagePath ?? Paths.FirstOrDefault();
    [JsonIgnore] public bool IsLink => Kind == ClipKind.Text && !Text.Any(char.IsWhiteSpace) && (Text.StartsWith("https://") || Text.StartsWith("http://"));
    [JsonIgnore]
    public string Preview => Kind switch
    {
        ClipKind.Text => (Text.Length > 300 ? Text[..300] : Text).Trim(),
        ClipKind.Image => "Rasm",
        _ => Paths.Count > 1 ? $"{NameOf(Paths[0])} va yana {Paths.Count - 1} ta" : NameOf(Paths.FirstOrDefault() ?? ""),
    };

    /// The last part of a path; a drive such as D:\ has none, so it stays whole.
    public static string NameOf(string path) => path.TrimEnd('\\', '/').Split('\\', '/')[^1] is { Length: > 0 } n ? n : path;

    public bool Matches(string query) => query.Length == 0
        || Text.Contains(query, StringComparison.CurrentCultureIgnoreCase)
        || App.Contains(query, StringComparison.CurrentCultureIgnoreCase)
        || Paths.Any(p => p.Contains(query, StringComparison.CurrentCultureIgnoreCase));

    public static ClipItem OfText(string s, string app = "") => new() { Kind = ClipKind.Text, Text = s, Key = "t:" + s, App = app };
    public static ClipItem OfFiles(IEnumerable<string> paths, string app = "")
    {
        var list = paths.ToList();
        return new() { Kind = ClipKind.Files, Paths = list, Key = "f:" + string.Join("\n", list), App = app };
    }
    public static ClipItem OfImage(string name, string hash, string app = "") => new() { Kind = ClipKind.Image, ImageName = name, Key = "i:" + hash, App = app };
}

/// The history list. Used on the interface thread; disk work happens on a worker.
static class ClipStore
{
    public const int Limit = 200;
    public static string ImageFolder => Store.At("images");
    public static List<ClipItem> Items { get; private set; } = [];
    public static event Action? Changed;
    private static Task disk = Task.CompletedTask;

    public static void Start()
    {
        Directory.CreateDirectory(ImageFolder);
        Items = Store.Read<List<ClipItem>>("clipboard.json") ?? [];
        RemoveOrphans();
    }

    public static void Add(ClipItem item)
    {
        if (!Touch(item.Key))
        {
            Items.Insert(0, item);
            var loose = 0;
            Items.RemoveAll(i => !i.Pinned && ++loose > Limit);
        }
        Commit();
    }

    /// Moves a known item to the top. False when it is not in the list.
    private static bool Touch(string key)
    {
        var i = Items.FindIndex(x => x.Key == key);
        if (i < 0) return false;
        var item = Items[i];
        Items.RemoveAt(i);
        item.Date = DateTime.Now;
        Items.Insert(0, item);
        return true;
    }

    public static void Reuse(string key) { if (Touch(key)) Commit(); }
    public static void TogglePin(ClipItem i) { i.Pinned = !i.Pinned; Commit(); }
    public static void Remove(ClipItem i) { Items.RemoveAll(x => x.Id == i.Id); Commit(); }
    public static void Clear() { Items.RemoveAll(x => !x.Pinned); Commit(); }

    public static List<ClipItem> Find(string query, ClipKind? kind) =>
        Items.Where(i => (kind is null || i.Kind == kind) && i.Matches(query)).OrderByDescending(i => i.Pinned).ToList();

    private static void Commit() { Save(); Changed?.Invoke(); }

    public static void Save()
    {
        var keep = Settings.Current.PersistClipboard;
        // Items are edited in place on this thread, so the worker gets its own copies.
        var copy = Items.Select(i => new ClipItem { Id = i.Id, Kind = i.Kind, Text = i.Text, ImageName = i.ImageName, Paths = i.Paths, Key = i.Key, Date = i.Date, Pinned = i.Pinned, App = i.App }).ToList();
        disk = disk.ContinueWith(_ =>
        {
            if (keep) Store.Write("clipboard.json", copy);
            else try { File.Delete(Store.At("clipboard.json")); } catch (IOException) { }
            Sweep(copy);
        }, TaskScheduler.Default);
    }

    /// Waits for pending writes, so quitting never loses the last copy.
    public static void Flush() => disk.Wait(3000);

    private static void RemoveOrphans() { var list = Items.ToList(); disk = disk.ContinueWith(_ => Sweep(list), TaskScheduler.Default); }

    private static void Sweep(List<ClipItem> list)
    {
        var used = list.Select(i => i.ImageName).OfType<string>().ToHashSet();
        try
        {
            foreach (var f in Directory.EnumerateFiles(ImageFolder))
                // An image written moments ago may not be in the list yet.
                if (!used.Contains(Path.GetFileName(f)) && DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromSeconds(10)) File.Delete(f);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
