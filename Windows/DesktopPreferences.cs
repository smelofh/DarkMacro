using Microsoft.Win32;

namespace PainelAtalhos;

internal static class DesktopPreferences
{
    const string Preferences = @"Software\DarkMacro";
    const string Startup = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string StartupName = "DarkMacro";
    static string StartupCommand => $"\"{Application.ExecutablePath}\" --bandeja";

    internal static bool FirstNameOnly
    {
        get => Equals(Registry.GetValue(@"HKEY_CURRENT_USER\" + Preferences, "FirstNameOnly", 0), 1);
        set => Registry.SetValue(@"HKEY_CURRENT_USER\" + Preferences, "FirstNameOnly", value ? 1 : 0, RegistryValueKind.DWord);
    }

    internal static string? SavedShift
    {
        get => Registry.GetValue(@"HKEY_CURRENT_USER\" + Preferences, "SavedShift", null) as string;
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(Preferences);
            if (value == null) key.DeleteValue("SavedShift", false);
            else key.SetValue("SavedShift", value, RegistryValueKind.String);
        }
    }

    internal static bool StartWithWindows
    {
        get => string.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\" + Startup, StartupName, null) as string,
            StartupCommand, StringComparison.OrdinalIgnoreCase);
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(Startup);
            if (value) key.SetValue(StartupName, StartupCommand);
            else if (StartWithWindows) key.DeleteValue(StartupName, false);
        }
    }
}
