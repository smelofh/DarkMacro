using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace PainelAtalhos;

internal static class Diagnostics
{
    public static bool TelemetryOptIn
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\DarkMacro");
                return string.Equals(key?.GetValue("TelemetryOptIn") as string, "1", StringComparison.Ordinal);
            }
            catch { return false; }
        }
    }

    public static void Record(Exception error)
    {
        if (!TelemetryOptIn) return;
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DarkMacro");
            Directory.CreateDirectory(folder);
            var payload = new
            {
                ts = DateTimeOffset.Now,
                type = error.GetType().FullName,
                message = Sanitize(error.Message),
                hresult = error.HResult
            };
            File.AppendAllText(Path.Combine(folder, "telemetria.log"), JsonSerializer.Serialize(payload) + Environment.NewLine);
        }
        catch { }
    }

    static string Sanitize(string text)
    {
        text = text
            .Replace(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "~")
            .Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "~");
        return text.Length <= 500 ? text : text[..500];
    }
}
