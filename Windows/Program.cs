using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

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
            if (args.Length == 2 && args[0] == "--testar-nome") return TestAttendantName(args[1]);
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
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException += (_, error) => ReportError(error.Exception);
                    AppDomain.CurrentDomain.UnhandledException += (_, error) =>
                    {
                        if (error.ExceptionObject is Exception exception) ReportError(exception);
                    };
                    ApplicationConfiguration.Initialize();
                    Environment.CurrentDirectory = folder;
                    var localFolder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    // carga rápida e direta — Task.Run+GetResult só adicionava
                    // latência de pool de threads sem ganho (a janela precisa
                    // das configurações para ser criada)
                    var store = new SettingsStore(folder, localFolder);
                    var settings = store.Load(out var notice);
                    // SaveFileIcon.Register (registro do Windows) roda em
                    // segundo plano dentro da janela — não atrasa a abertura
                    using (var window = new PanelWindow(store, settings, notice, args.Contains("--bandeja"))) Application.Run(window);
                    return 0;
                }
                catch (Exception error)
                {
                    ReportError(error);
                    return 1;
                }
            }
        }

        /// <summary>Teste de ponta a ponta do nome do atendente: abre a janela
        /// real, clica em Config, digita no campo "Seu nome" de verdade e
        /// confere a saudação do menu, o arquivo .dmacro e o {seu_nome}.</summary>
        static int TestAttendantName(string report)
        {
            var folder = Path.Combine(Path.GetTempPath(), "DarkMacro-nome-" + Guid.NewGuid().ToString("N"));
            string result;
            try
            {
                var store = new SettingsStore(folder, folder);
                var settings = new Settings(Settings.Defaults().Entries, false, "Sergio");
                store.Save(settings);
                using var window = new PanelWindow(store, settings, "", false);
                window.Show();

                // abre a aba Config pelo botão real do menu lateral
                ThemeButton? configTab = null;
                for (int i = 0; i < 40 && configTab == null; i++)
                {
                    Application.DoEvents();
                    configTab = AllControls(window).OfType<ThemeButton>()
                        .FirstOrDefault(b => b.Text == "Config");
                    if (configTab == null) Thread.Sleep(25);
                }
                if (configTab == null) throw new InvalidOperationException("Botão Config não encontrado.");
                configTab.PerformClick();

                // campo real "Seu nome" do cartão Perfil
                ColorMessageEditor? editor = null;
                for (int i = 0; i < 60 && editor == null; i++)
                {
                    Application.DoEvents();
                    editor = AllControls(window).OfType<ColorMessageEditor>()
                        .FirstOrDefault(c => c.AccessibleName == "Seu nome");
                    if (editor == null) Thread.Sleep(25);
                }
                if (editor == null) throw new InvalidOperationException("Campo \"Seu nome\" não encontrado.");

                // digita no controle real: foco, seleciona tudo e envia teclas
                window.Activate();
                editor.Focus();
                editor.SelectAll();
                SendKeys.SendWait("Melo");
                bool typed = editor.Text.Trim() == "Melo";
                if (!typed)
                {
                    // fallback: modificação real do Scintilla — dispara
                    // InsertCheck + SCN_MODIFIED → TextChanged como digitação
                    editor.ReplaceSelection("Melo");
                }

                // espera o debounce (~500ms) + gravação assíncrono + saudação
                var deadline = Environment.TickCount64 + 8000;
                LinkLabel? greeting = null;
                while (Environment.TickCount64 < deadline)
                {
                    Application.DoEvents();
                    Thread.Sleep(30);
                    // ", Melo" distingue a saudação do link "Sergio Melo" do autor
                    greeting = AllControls(window).OfType<LinkLabel>()
                        .FirstOrDefault(l => l.Text.Contains(", Melo"));
                    if (greeting != null) break;
                }
                if (greeting == null)
                    throw new InvalidOperationException("A saudação não acompanhou o nome digitado.");

                // fecha pelo caminho real — ExitFromTray salva o nome de novo
                window.Close();
                var closeDeadline = Environment.TickCount64 + 8000;
                while (!window.IsDisposed && Environment.TickCount64 < closeDeadline)
                {
                    Application.DoEvents();
                    Thread.Sleep(30);
                }

                var loaded = store.Load(out var loadNotice);
                if (loadNotice.Length != 0) throw new InvalidOperationException("Load: " + loadNotice);
                if (loaded.Attendant != "Melo")
                    throw new InvalidOperationException("Arquivo gravou attendant='" + loaded.Attendant + "'.");
                var expanded = loaded.Entries[0].Expand("Maria Silva", 9, loaded.Attendant);
                if (!expanded.Contains("Melo"))
                    throw new InvalidOperationException("{seu_nome} não usou o nome novo: " + expanded);
                result = "OK" + (typed ? " (digitação real via SendKeys)" : " (ReplaceSelection — SendKeys não chegou ao campo)");
            }
            catch (Exception error) { result = "FALHOU: " + error.Message; }
            finally
            {
                try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch { }
            }
            File.WriteAllText(report, result + Environment.NewLine, Encoding.UTF8);
            return result.StartsWith("OK") ? 0 : 1;
        }

        static IEnumerable<Control> AllControls(Control root)
        {
            foreach (Control child in root.Controls)
            {
                yield return child;
                foreach (var inner in AllControls(child)) yield return inner;
            }
        }

        static void ReportError(Exception error)
        {
            try
            {
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DarkMacro");
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, "erros.log");
                try
                {
                    var info = new FileInfo(path);
                    if (info.Exists && info.Length > 1024 * 1024)
                    {
                        var previous = path + ".1";
                        if (File.Exists(previous)) File.Delete(previous);
                        File.Move(path, previous);
                    }
                }
                catch (Exception rotateError) when (rotateError is IOException or UnauthorizedAccessException) { }
                File.AppendAllText(path, $"{DateTimeOffset.Now:O} {error}{Environment.NewLine}");
                Diagnostics.Record(error);
            }
            catch (Exception logError) when (logError is IOException or UnauthorizedAccessException) { }
            const string message = "Consulte erros.log na pasta DarkMacro do LocalAppData.";
            try { Dialogs.Notice(null, "O DarkMacro encontrou um erro", message); }
            catch { MessageBox.Show(message, "Erro no DarkMacro", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        static int Verify(string report)
        {
            var folder = Path.Combine(Path.GetTempPath(), "PainelAtalhos-" + Guid.NewGuid().ToString("N"));
            var legacy = Path.Combine(folder, "PainelAtalhos.tsv");
            var configuration = Path.Combine(folder, SettingsStore.FileName);
            try
            {
                using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("DarkSave.ico")
                    ?? throw new InvalidOperationException("Ícone da configuração ausente."))
                using (var icon = new System.Drawing.Icon(resource, 32, 32))
                    if (icon.Width != 32 || icon.Height != 32)
                        throw new InvalidOperationException("Ícone do arquivo de configuração inválido.");
                var installed = new Version(2, 1, 5, 0);
                if (ReleaseMetadata.NewerVersion("{\"tag_name\":\"v2.1.5\"}", installed) != null ||
                    ReleaseMetadata.NewerVersion("{\"tag_name\":\"v2.1.4\"}", installed) != null ||
                    ReleaseMetadata.NewerVersion("{\"tag_name\":\"v2.1.6-beta\"}", installed) != null ||
                    ReleaseMetadata.NewerVersion("{\"tag_name\":\"v2.1.6\"}", installed) != new Version(2, 1, 6, 0))
                    throw new InvalidOperationException("Falha ao comparar versões do GitHub.");
                AlarmSchedule.Verify();
                using (var editor = ColorMessageEditor.Create())
                {
                    const string message = "Olá 😊 👩🏽‍💻 🇧🇷\r\nSegunda linha";
                    editor.Text = message;
                    if (editor.Technology == ScintillaNET.Technology.Default || editor.Text != message)
                        throw new InvalidOperationException("Editor de mensagens sem DirectWrite ou com perda de texto.");
                }
                if (Native.NormalizeMouseAxis(-1920, -1920, 4480) != 7 ||
                    Native.NormalizeMouseAxis(2559, -1920, 4480) != 65528)
                    throw new InvalidOperationException("Mapeamento incorreto da área de trabalho virtual.");
                var bounds = new Native.Rect { Left = -1600, Top = 50, Right = -400, Bottom = 950 };
                var offsets = new Shortcut { X = 10, Y = -5 };
                if (PanelWindow.DestinationPoint(offsets, bounds, 96) != new System.Drawing.Point(-990, 915) ||
                    PanelWindow.DestinationPoint(offsets, bounds, 144) != new System.Drawing.Point(-990, 900))
                    throw new InvalidOperationException("Ponto de clique incorreto para múltiplas escalas de DPI.");
                Directory.CreateDirectory(folder);
                var nameTest = new Shortcut { Body = "{nome}" };
                if (nameTest.Expand("JOÃO DA SILVA", 9) != "João da Silva")
                    throw new InvalidOperationException("Capitalização do nome composto incorreta.");
                if (nameTest.Expand("  JOÃO\r\n\tDA SILVA  ", 9) != "João da Silva")
                    throw new InvalidOperationException("O nome não ficou em uma única linha.");
                File.WriteAllText(configuration, "\r\nPainelAtalhos v2\t0\r\n\r\ntext\tTeste\t0\tF3\tOi\r\n");
                if (SettingsStore.Read(configuration).Entries.Count != 1)
                    throw new InvalidOperationException("Linhas vazias devem ser ignoradas.");
                File.WriteAllText(configuration, "arquivo inválido");
                _ = new SettingsStore(folder, folder).Load(out _);
                if (!File.Exists(configuration + ".bak") || File.ReadAllText(configuration + ".bak") != "arquivo inválido")
                    throw new InvalidOperationException("Configuração inválida sem backup.");
                File.Delete(configuration);
                File.Delete(configuration + ".bak");
                var executable = new FileInfo(Application.ExecutablePath);
                var release = new ReleaseMetadata.Release(typeof(Program).Assembly.GetName().Version!,
                    new Uri("about:blank"), Updates.Hash(executable.FullName), executable.Length);
                Updates.Validate(executable.FullName, release);
                bool wrongDigestRejected = false;
                try { Updates.Validate(executable.FullName, release with { Sha256 = new string('0', 64) }); }
                catch (InvalidDataException) { wrongDigestRejected = true; }
                if (!wrongDigestRejected) throw new InvalidOperationException("Atualização com SHA-256 incorreto foi aceita.");
                var settings = Settings.Defaults();
                settings.Entries[1].Body = Shortcut.NormalizeBody("Linha 1\r\n\r\n\n\nLinha 2, com acento e %.\n\nLinha 3");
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
                if (File.Exists(configuration + ".bak")) File.Delete(configuration + ".bak");
                if (File.Exists(legacy)) File.Delete(legacy);
                if (Directory.Exists(folder)) Directory.Delete(folder);
            }
        }
    }
}
