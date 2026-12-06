using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("DarkMacro")]
[assembly: AssemblyProduct("DarkMacro")]
[assembly: AssemblyVersion("3.0.1.0")]
[assembly: AssemblyFileVersion("3.0.1.0")]

namespace PainelAtalhos
{
    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 7 && args[0] == "--instalar") return Updates.Install(args);
            if (args.Length == 1 && args[0] == "--sincronizar-hora") return NtpClock.SyncWindows();
            if (args.Length == 2 && args[0] == "--verificar") return Verify(args[1]);
            string folder = AppDomain.CurrentDomain.BaseDirectory;
            string id;
            using (var sha = SHA256.Create()) id = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(folder.ToUpperInvariant())))
                .Replace('/', '_').Replace('+', '-').TrimEnd('=');
            bool created;
            using (var instance = new Mutex(true, @"Local\PainelAtalhos-" + id, out created))
            {
                if (!created) return 0;
                try
                {
                    Native.SetProcessDPIAware();
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Environment.CurrentDirectory = folder;
                    var localFolder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    var store = new SettingsStore(folder, localFolder);
                    string notice;
                    var settings = store.Load(out notice);
                    License license = null;
                    string licenseError = "";
                    using (var device = new DeviceLicense(Path.Combine(localFolder, "DarkMacro", "dispositivo.dat")))
                    {
                        if (!String.IsNullOrEmpty(store.LicenseCode))
                        {
                            try { license = device.Activate(store.LicenseCode, DateTime.UtcNow); }
                            catch (FormatException error) { licenseError = error.Message; }
                        }
                        if (license == null)
                        {
                            using (var activation = new LicenseWindow(device, licenseError, token => {
                                store.LicenseCode = token;
                                store.Save(settings);
                            }))
                            {
                                if (activation.ShowDialog() != DialogResult.OK) return 0;
                                license = activation.ActiveLicense;
                            }
                        }
                    }
                    SaveFileIcon.Register(localFolder);
                    using (var window = new PanelWindow(store, settings, notice, license)) Application.Run(window);
                    return 0;
                }
                catch (Exception error)
                {
                    MessageBox.Show(error.Message, "DarkMacro", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }
        }

        static int Verify(string report)
        {
            var folder = Path.Combine(Path.GetTempPath(), "PainelAtalhos-" + Guid.NewGuid().ToString("N"));
            var legacy = Path.Combine(folder, "PainelAtalhos.tsv");
            var configuration = Path.Combine(folder, SettingsStore.FileName);
            try
            {
                using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("DarkSave.ico"))
                using (var icon = new System.Drawing.Icon(resource, 32, 32))
                    if (icon.Width != 32 || icon.Height != 32)
                        throw new InvalidOperationException("Ícone do arquivo de configuração inválido.");
                var installed = new Version(2, 1, 5, 0);
                if (Updates.NewerVersion("{\"tag_name\":\"v2.1.5\"}", installed) != null ||
                    Updates.NewerVersion("{\"tag_name\":\"v2.1.4\"}", installed) != null ||
                    Updates.NewerVersion("{\"tag_name\":\"v2.1.6-beta\"}", installed) != null ||
                    Updates.NewerVersion("{\"tag_name\":\"v2.1.6\"}", installed) != new Version(2, 1, 6, 0))
                    throw new InvalidOperationException("Falha ao comparar versões do GitHub.");
                AlarmSchedule.Verify();
                Directory.CreateDirectory(folder);
                var settings = Settings.Defaults();
                settings.Entries[1].Body = "Linha 1\r\n\r\n\n\nLinha 2, com acento e %.\n\nLinha 3";
                settings.Entries[2].X = -40;
                settings.Entries[2].Title = "Destino local";
                settings.Validate();
                var store = new SettingsStore(folder, folder);
                store.Save(new Settings(settings.Entries, false));
                File.Move(configuration, legacy);
                var original = File.ReadAllBytes(legacy);
                string notice;
                var restored = store.Load(out notice);
                if (!File.Exists(configuration) || !System.Linq.Enumerable.SequenceEqual(original, File.ReadAllBytes(legacy)) ||
                    notice != "" || restored.Active || restored.Entries[1].Expand("", 9) != "Linha 1\r\n\r\nLinha 2, com acento e %.\r\n\r\nLinha 3" ||
                    restored.Entries[2].X != -40 || restored.Entries[2].Name != "Enviar seleção ao Destino local" ||
                    !restored.Entries[0].Expand("  SERGIO  ", 9).StartsWith("Bom dia, Sergio!"))
                    throw new InvalidOperationException("Falha na configuração ou na saudação.");
                restored.Entries[1].Key = restored.Entries[0].Key;
                bool rejected = false;
                try { restored.Validate(); } catch (InvalidDataException) { rejected = true; }
                if (!rejected) throw new InvalidOperationException("Tecla repetida não detectada.");
                var edited = Settings.Defaults();
                var destination = edited.Entries[2];
                destination.Name = "Enviar seleção";
                destination.CustomName = true;
                destination.SendEnter = false;
                edited.Entries[1].Body = "{saudacao}, {nome}! Aqui é {atendente}.";
                store.Save(new Settings(edited.Entries, false, "Sergio"));
                var saved = store.Load(out notice);
                if (notice != "" || saved.Entries[2].Name != "Enviar seleção" || saved.Entries[2].SendEnter ||
                    saved.Entries[1].Expand("maria", 9, saved.Attendant) != "Bom dia, Maria! Aqui é Sergio.")
                    throw new InvalidOperationException("Falha ao salvar as opções do editor de macros.");
                File.WriteAllText(report, "OK\n", Encoding.UTF8);
                return 0;
            }
            catch (Exception error) { File.WriteAllText(report, error.Message, Encoding.UTF8); return 1; }
            finally
            {
                if (File.Exists(configuration)) File.Delete(configuration);
                if (File.Exists(legacy)) File.Delete(legacy);
                if (Directory.Exists(folder)) Directory.Delete(folder);
            }
        }
    }
}
