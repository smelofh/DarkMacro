using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace PainelAtalhos
{
    internal static class SaveFileIcon
    {
        const string FileType = "DarkMacro.SaveFile";
        const string Classes = @"Software\Classes\";

        [DllImport("shell32.dll")]
        static extern void SHChangeNotify(int eventId, uint flags, IntPtr first, IntPtr second);

        public static void Register(string localFolder)
        {
            try
            {
                string folder = Path.Combine(localFolder, "DarkMacro");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, "DarkSave.ico");
                if (!File.Exists(path))
                {
                    using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("DarkSave.ico")
                        ?? throw new IOException("Ícone de configuração indisponível."))
                    using (var target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
                        source.CopyTo(target);
                }

                using (var extension = Registry.CurrentUser.CreateSubKey(Classes + SettingsStore.FileExtension))
                {
                    var owner = extension.GetValue("") as string;
                    if (!String.IsNullOrEmpty(owner) && owner != FileType) return;
                    using (var fileType = Registry.CurrentUser.CreateSubKey(Classes + FileType))
                    using (var icon = fileType.CreateSubKey("DefaultIcon"))
                    {
                        if (owner == FileType && Equals(icon.GetValue(""), path)) return;
                        fileType.SetValue("", "Configurações do DarkMacro");
                        icon.SetValue("", path);
                        extension.SetValue("", FileType);
                    }
                }
                SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
        }
    }
}
