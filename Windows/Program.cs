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
            if (args.Length == 2 && args[0] == "--testar-arraste") return TestNoteDrag(args[1]);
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

        /// <summary>Teste de ponta a ponta do arrastar de notas: abre a janela
        /// real, clica na aba Notas e simula pressionar/mover/soltar com mouse
        /// de verdade — cobre reordenação, persistência, perda de captura no
        /// meio do arrasto e o caso de uma única nota (sem arrasto).</summary>
        static int TestNoteDrag(string report)
        {
            var folder = Path.Combine(Path.GetTempPath(), "DarkMacro-arraste-" + Guid.NewGuid().ToString("N"));
            string result;
            var cursorHome = Cursor.Position;
            try
            {
                var store = new SettingsStore(folder, folder);
                var now = DateTime.Now;
                // ids precisam ser GUIDs "N" — o loader descarta os demais
                string id0 = Guid.NewGuid().ToString("N"), id1 = Guid.NewGuid().ToString("N"), id2 = Guid.NewGuid().ToString("N");
                store.SaveNote(new SavedNote(id0, "Nota zero\ncorpo zero", now.AddMinutes(-2), Title: "Nota zero"));
                store.SaveNote(new SavedNote(id1, "Nota um\ncorpo um", now.AddMinutes(-1), Title: "Nota um"));
                store.SaveNote(new SavedNote(id2, "Nota dois\ncorpo dois", now, Title: "Nota dois"));
                var settings = store.Load(out var notice);
                using (var window = new PanelWindow(store, settings, notice, false))
                {
                    window.Show();
                    window.Activate();

                    ThemeButton? notesTab = null;
                    for (int i = 0; i < 60 && notesTab == null; i++)
                    {
                        Application.DoEvents(); Thread.Sleep(25);
                        notesTab = AllControls(window).OfType<ThemeButton>()
                            .FirstOrDefault(b => b.Text == "Notas");
                    }
                    if (notesTab == null)
                    {
                        var tabs = string.Join("|", AllControls(window).OfType<ThemeButton>().Select(b => b.Text));
                        throw new InvalidOperationException("Aba Notas não encontrada. Abas: " + tabs);
                    }
                    notesTab.PerformClick();
                    Application.DoEvents();

                    NotesPanel? panel = null;
                    ListBox? list = null;
                    for (int i = 0; i < 120 && (panel == null || list == null || list.Items.Count != 3); i++)
                    {
                        Application.DoEvents(); Thread.Sleep(25);
                        panel = AllControls(window).OfType<NotesPanel>().FirstOrDefault();
                        list = panel == null ? null : typeof(NotesPanel)
                            .GetField("list", BindingFlags.NonPublic | BindingFlags.Instance)
                            ?.GetValue(panel) as ListBox;
                    }
                    if (list == null || list.Items.Count != 3)
                        throw new InvalidOperationException(
                            $"A lista de notas não carregou as 3 notas. painel={(panel != null)} itens={(list?.Items.Count ?? -1)} salvas={store.LoadNotes().Length}");

                    string[] Order() => list!.Items.Cast<object>().Select(NoteId).ToArray();
                    string Join(string[] ids) => string.Join(",", ids);
                    string[] before = Order();
                    // mais recente primeiro: id2, id1, id0
                    if (Join(before) != Join(new[] { id2, id1, id0 }))
                        throw new InvalidOperationException("Ordem inicial inesperada: " + Join(before));

                    // ---- cenário 1: arrastar a nota do topo para baixo do meio ----
                    var (from, to) = DragPoints(list, 0, 1);
                    DragMouse(from, to, release: true);
                    WaitFor(() => Join(Order()) == Join(new[] { id1, id2, id0 }), 4000);
                    var after = Order();
                    if (Join(after) != Join(new[] { id1, id2, id0 }))
                        throw new InvalidOperationException("Ordem na tela errada após o drop: " + Join(after));

                    var saved = store.LoadNotes();
                    // a posição persistida é o campo Order (0,1,2...), não a
                    // ordem do array — o painel é quem ordena na exibição
                    int Ord(string id) => saved.First(n => n.Id == id).Order;
                    if (!(Ord(id1) == 0 && Ord(id2) == 1 && Ord(id0) == 2))
                        throw new InvalidOperationException(
                            $"Ordem não persistida no .dmacro. Orders: {id1}={Ord(id1)} {id2}={Ord(id2)} {id0}={Ord(id0)}");

                    // ---- cenário 2: perder a captura no meio do arrasto ----
                    // arrasta o item 0 (id1) para baixo do item 1 (id2)
                    (from, to) = DragPoints(list, 0, 1);
                    Native.SetCursorPos(from.X, from.Y);
                    Thread.Sleep(120); Application.DoEvents();
                    mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); // botão desce
                    // move em etapas até passar da mediana do vizinho
                    for (int i = 1; i <= 8; i++)
                    {
                        Native.SetCursorPos(from.X + (to.X - from.X) * i / 8,
                            from.Y + (to.Y - from.Y) * i / 8);
                        Thread.Sleep(25); Application.DoEvents();
                    }
                    Thread.Sleep(120); Application.DoEvents();
                    // captura perdida no meio do gesto — MouseCaptureChanged
                    // deve encerrar o arrasto como drop
                    list.Capture = false;
                    mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); // solta o botão real
                    Thread.Sleep(250); Application.DoEvents();
                    bool stillDragging = (bool)(typeof(NotesPanel)
                        .GetField("dragging", BindingFlags.NonPublic | BindingFlags.Instance)!
                        .GetValue(panel)!);
                    var ghost = typeof(NotesPanel)
                        .GetField("dragGhost", BindingFlags.NonPublic | BindingFlags.Instance)!
                        .GetValue(panel) as Form;
                    if (stillDragging) throw new InvalidOperationException("Arrasto continuou após perder a captura.");
                    if (ghost != null && ghost.Visible) throw new InvalidOperationException("Ghost continuou visível após perder a captura.");
                    WaitFor(() => Join(Order()) == Join(new[] { id2, id1, id0 }), 4000);
                    if (Join(Order()) != Join(new[] { id2, id1, id0 }))
                        throw new InvalidOperationException("Ordem errada após perda de captura: " + Join(Order()));

                    // ---- cenário 3: uma única nota não tem arrasto ----
                    window.Close();
                    var closeDeadline = Environment.TickCount64 + 8000;
                    while (!window.IsDisposed && Environment.TickCount64 < closeDeadline)
                    {
                        Application.DoEvents(); Thread.Sleep(30);
                    }
                }

                // pasta nova com 1 nota só
                var folder1 = Path.Combine(Path.GetTempPath(), "DarkMacro-arraste1-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var store1 = new SettingsStore(folder1, folder1);
                    store1.SaveNote(new SavedNote(Guid.NewGuid().ToString("N"), "Nota única\ncorpo", DateTime.Now, Title: "Nota única"));
                    var settings1 = store1.Load(out var notice1);
                    using var window1 = new PanelWindow(store1, settings1, notice1, false);
                    window1.Show();
                    window1.Activate();
                    ThemeButton? tab1 = null;
                    for (int i = 0; i < 60 && tab1 == null; i++)
                    {
                        Application.DoEvents(); Thread.Sleep(25);
                        tab1 = AllControls(window1).OfType<ThemeButton>().FirstOrDefault(b => b.Text == "Notas");
                    }
                    tab1?.PerformClick();
                    NotesPanel? panel1 = null; ListBox? list1 = null;
                    for (int i = 0; i < 120 && (panel1 == null || list1 == null || list1.Items.Count != 1); i++)
                    {
                        Application.DoEvents(); Thread.Sleep(25);
                        panel1 = AllControls(window1).OfType<NotesPanel>().FirstOrDefault();
                        list1 = panel1 == null ? null : typeof(NotesPanel)
                            .GetField("list", BindingFlags.NonPublic | BindingFlags.Instance)
                            ?.GetValue(panel1) as ListBox;
                    }
                    if (list1 == null || list1.Items.Count != 1)
                        throw new InvalidOperationException("Lista de 1 nota não carregou.");
                    var row = list1.GetItemRectangle(0);
                    int D1(int v) => (int)Math.Round(v * list1.DeviceDpi / 96f);
                    var grip1 = list1.PointToScreen(new Point(row.Left + D1(31), row.Top + row.Height / 2));
                    var below = list1.PointToScreen(new Point(row.Left + 10, row.Top + row.Height + D1(30)));
                    DragMouse(grip1, below, release: true);
                    Thread.Sleep(300); Application.DoEvents();
                    bool dragStarted = (bool)(typeof(NotesPanel)
                        .GetField("dragging", BindingFlags.NonPublic | BindingFlags.Instance)!
                        .GetValue(panel1)!)
                        || typeof(NotesPanel).GetField("dragNote", BindingFlags.NonPublic | BindingFlags.Instance)!
                            .GetValue(panel1) != null;
                    if (dragStarted) throw new InvalidOperationException("Arrasto iniciou com uma única nota.");
                    window1.Close();
                }
                finally { try { if (Directory.Exists(folder1)) Directory.Delete(folder1, true); } catch { } }

                result = "OK (3 notas: reordenação + persistência; perda de captura encerra; 1 nota sem arrasto)";
            }
            catch (Exception error) { result = "FALHOU: " + error.Message; }
            finally
            {
                try { Cursor.Position = cursorHome; } catch { }
                try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch { }
            }
            File.WriteAllText(report, result + Environment.NewLine, Encoding.UTF8);
            return result.StartsWith("OK") ? 0 : 1;
        }

        /// <summary>Ponto de tela da alça da nota <paramref name="index"/> e um
        /// alvo abaixo do ponto médio da nota seguinte — gesto de troca.</summary>
        static (Point From, Point To) DragPoints(ListBox list, int index, int below)
        {
            int D(int v) => (int)Math.Round(v * list.DeviceDpi / 96f);
            var row = list.GetItemRectangle(index);
            var target = list.GetItemRectangle(below);
            return (
                list.PointToScreen(new Point(row.Left + D(31), row.Top + row.Height / 2)),
                list.PointToScreen(new Point(target.Left + D(10), target.Top + target.Height / 2 + D(12))));
        }

        /// <summary>Move o mouse real com botão pressionado e solta.</summary>
        static void DragMouse(Point from, Point to, bool release)
        {
            Native.SetCursorPos(from.X, from.Y);
            Thread.Sleep(120); Application.DoEvents();
            mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); // LEFTDOWN
            for (int i = 1; i <= 8; i++)
            {
                Native.SetCursorPos(from.X + (to.X - from.X) * i / 8,
                    from.Y + (to.Y - from.Y) * i / 8);
                Thread.Sleep(25); Application.DoEvents();
            }
            Thread.Sleep(80); Application.DoEvents();
            if (release) { mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(200); }
            Application.DoEvents();
        }

        static void WaitFor(Func<bool> condition, int timeoutMs)
        {
            var deadline = Environment.TickCount64 + timeoutMs;
            while (!condition() && Environment.TickCount64 < deadline)
            {
                Application.DoEvents(); Thread.Sleep(30);
            }
            if (!condition()) throw new InvalidOperationException("Tempo esgotado esperando a condição.");
        }

        /// <summary>Id da nota dentro do item do ListBox (a classe Note é
        /// privada — lido por reflexão).</summary>
        static string NoteId(object item)
        {
            var type = item.GetType();
            object? data = type.GetField("Data")?.GetValue(item) ?? type.GetProperty("Data")?.GetValue(item);
            return (string?)data?.GetType().GetProperty("Id")?.GetValue(data) ?? "?";
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);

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
