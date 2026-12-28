using Microsoft.Win32;

namespace NotchHub;

/// Start with Windows, through the user's own Run key.
static class Login
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static string Command => $"\"{Environment.ProcessPath}\" --login";

    public static bool Enabled { get { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue("NotchHub") is string; } }

    public static void Set(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        if (on) k.SetValue("NotchHub", Command); else k.DeleteValue("NotchHub", false);
    }

    /// The program may have been moved since it was switched on.
    public static void Repair() { if (Enabled) Set(true); }
}
