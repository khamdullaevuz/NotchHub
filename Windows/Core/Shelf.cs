namespace NotchHub;

/// Holds paths to files. Removing an item never touches the original file.
static class ShelfStore
{
    public static List<string> Items { get; private set; } = [];
    public static event Action? Changed;
    public static string DropFolder => Store.At("dropped");

    public static void Start()
    {
        Directory.CreateDirectory(DropFolder);
        Items = Settings.Current.Shelf.Where(Exists).ToList();
    }

    public static bool Exists(string p) => File.Exists(p) || Directory.Exists(p);

    public static void Add(IEnumerable<string> paths)
    {
        foreach (var p in paths) if (!Items.Contains(p, StringComparer.OrdinalIgnoreCase)) Items.Add(p);
        Commit();
    }
    public static void Remove(string p) { Items.Remove(p); DiscardOwned([p]); Commit(); }
    public static void Clear() { var old = Items; Items = []; DiscardOwned(old); Commit(); }

    /// Pictures dropped from a browser exist only in our own folder, so clean those up.
    private static void DiscardOwned(List<string> list)
    {
        foreach (var p in list.Where(p => string.Equals(Path.GetDirectoryName(p), DropFolder, StringComparison.OrdinalIgnoreCase)))
            try { File.Delete(p); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static void Commit() { Settings.Current.Shelf = [.. Items]; Settings.Save(); Changed?.Invoke(); }

    /// A safe file name in our folder for a picture dragged from another app, or null when it is not a picture.
    public static string? PathForPicture(string name)
    {
        name = ClipItem.NameOf(name);
        var ext = Path.GetExtension(name).ToLowerInvariant();
        if (ext is not (".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp" or ".tif" or ".tiff" or ".svg" or ".avif" or ".heic")) return null;
        var stem = string.Concat(Path.GetFileNameWithoutExtension(name).Select(c => c < 32 || "<>:\"/\\|?*".Contains(c) ? '_' : c)).Trim(' ', '.');
        if (stem.Length > 80) stem = stem[..80];
        return Path.Combine(DropFolder, $"{(stem.Length == 0 ? "Rasm" : stem)} {DateTime.Now:yyyy-MM-dd HH.mm.ss.fff}{ext}");
    }
}
