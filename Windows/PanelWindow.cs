using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal sealed class PanelWindow : Form, IMessageFilter
    {
        readonly SettingsStore store;
        Settings settings;
        readonly Hotkeys hotkeys;
        readonly Dictionary<string, Native.DestinationWindow> destinations = new(StringComparer.OrdinalIgnoreCase);
        readonly ShortcutList list = new ShortcutList();
        readonly Label status, activity, horizontalOffset, verticalOffset, legacyKey;
        readonly ColorMessageEditor name, target;
        readonly ColorMessageEditor body;
        readonly Label destinationPreview;
        readonly Button test, delete, save;
        bool loadingDraft;
        readonly ThemeButton[] keys = new ThemeButton[12];
        readonly MacroSwitch toggle, selectionMode, pressEnter;
    MacroSwitch? macrosSwitch;
        readonly AlarmPanel alarms;
        // telas preguiçosas: Notas, Registro Sales e Config só são criadas
        // na primeira abertura — cada Scintilla/IO adiado deixa a janela
        // aparecer mais rápido. Alarmes e Macros nascem junto (os alarmes
        // precisam funcionar desde o início).
        NotesPanel? notes;
        RegistroSales.RegistroSalesPanel? registroSales;
        Panel? configPanel;
        readonly UpdateButton update;
        bool checkingUpdates, requestedUpdateResult;
        CancellationTokenSource? updateOperation;
        readonly Panel messages, destination;
        Shortcut draft = new();
        int selected = -1;
        bool syncing, busy, closing, installing;
        Form? preview;
        readonly NotifyIcon tray;
        bool exitRequested, firstNameOnly;
        Func<Task<bool>>? saveAttendant;
        ColorMessageEditor? nameEditor;   // campo "Seu nome" no cartão Perfil (Config)
        Action? refreshGreeting;          // atualiza a saudação do menu na hora
        bool focusAttendant;              // saudação clicada → abre Config com cursor no campo
        bool savingSettings, exitInProgress;
        enum Section { Macros, Alarms, Notes, Config, Registro }
        Section current = Section.Macros;
        bool statusError;
        const string StatusHintAtivo = "Pressione uma tecla configurada para testar sua macro.";
        const string StatusHintPausado = "Macros desativadas. Você ainda pode editar e testar pelo painel.";

        public PanelWindow(SettingsStore store, Settings settings, string notice, bool startInTray)
        {
            this.store = store;
            this.settings = settings;
            Opacity = 0;
            string version = "v" + (Attribute.GetCustomAttribute(typeof(PanelWindow).Assembly,
                typeof(System.Reflection.AssemblyInformationalVersionAttribute)) as System.Reflection.AssemblyInformationalVersionAttribute)?.InformationalVersion
                ?? typeof(PanelWindow).Assembly.GetName().Version!.ToString(3);
            Text = "DarkMacro · " + version;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var trayMenu = new ContextMenuStrip();
            tray = new NotifyIcon { Icon = Icon ?? SystemIcons.Application, Text = "DarkMacro", ContextMenuStrip = trayMenu, Visible = true };
            trayMenu.Items.Add("Abrir DarkMacro", null, (_, _) => RestoreFromTray());
            var firstName = new ToolStripMenuItem("Usar só o primeiro nome") {
                Checked = DesktopPreferences.FirstNameOnly
            };
            firstNameOnly = firstName.Checked;
            firstName.Click += (_, _) => Try(() => {
                DesktopPreferences.FirstNameOnly = !firstNameOnly;
                firstName.Checked = firstNameOnly = !firstNameOnly;
            });
            trayMenu.Items.Add(firstName);
            var startup = new ToolStripMenuItem("Iniciar com o Windows") { Checked = DesktopPreferences.StartWithWindows };
            trayMenu.Items.Add(startup);
            trayMenu.Items.Add("Sair", null, async (_, _) => await ExitFromTray());
            tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) RestoreFromTray(); };
            Resize += (_, _) => {
                if (WindowState == FormWindowState.Minimized)
                    BeginInvoke(() => { if (WindowState == FormWindowState.Minimized) Hide(); });
            };
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1000, 660);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Font(9);
            BackColor = Theme.Canvas;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            DoubleBuffered = true;

            var sidebar = Theme.Add(this, new Panel { BackColor = Theme.Sidebar }, 0, 0, Theme.SidebarWidth, 660);
            // marca "DarkMacro": texto puro no X dos botões; a base do controle
            // fica em y=76 → exatamente 24px até o primeiro botão (y=100)
            Theme.Add(sidebar, new BrandMark(version), 12, 14, 176, 62);
            // switch "Macros ativas" virou atalho "Config" no rodapé da sidebar
            activity = Theme.Label(sidebar, "", 64, 590, 127, 28);
            activity.Visible = false;
            toggle = Theme.Add(sidebar, new MacroSwitch(), 18, 591, 39, 24);
            toggle.Visible = false;
            // grade de 8px: título e subtítulo na mesma posição em todas as telas
            // (FlatLabel/NoPadding → 1º pixel do texto exatamente em ContentLeft)
            var section = Theme.Label(this, "Suas macros", Theme.ContentLeft, 16, Theme.ContentWidth, 32, size: 16, bold: true);
            var subtitle = Theme.Label(this, "", Theme.ContentLeft, 48, Theme.ContentWidth, 24, Theme.Muted);
            subtitle.AutoEllipsis = true;
            update = Theme.Add(this, new UpdateButton(), 952, 616, 36, 36);
            update.Click += delegate {
                if (updateOperation != null && update.IsDownloading) updateOperation.Cancel();
                else CheckUpdates(true);
            };

            var left = Theme.Add(this, new Card(), Theme.ContentLeft, Theme.ContentTop, 250, Theme.ContentHeight);
            var right = Theme.Add(this, new Card(), Theme.ContentLeft + 266, Theme.ContentTop, 486, Theme.ContentHeight);
            alarms = Theme.Add(this, new AlarmPanel(), Theme.ContentLeft, Theme.ContentTop, Theme.ContentWidth, Theme.ContentHeight);
            // Registro\ ao lado do exe é criado já na abertura, mesmo sem
            // abrir a aba Registro Sales (os TXTs diários moram lá)
            RegistroSales.RegistroStorage.GarantirPasta();
            MacroSwitch? startupSwitch = null; // Config pode ainda não existir quando a bandeja alterna
            void ChangeStartup() => Try(() => {
                DesktopPreferences.StartWithWindows = !DesktopPreferences.StartWithWindows;
                startup.Checked = DesktopPreferences.StartWithWindows;
                startupSwitch?.SetActive(startup.Checked);
            });
            startup.Click += (_, _) => ChangeStartup();
            // Config só é montada quando a aba abre pela primeira vez —
            // cartão "Perfil" (nome do atendente) acima do cartão de opções
            Panel BuildConfig()
            {
                var wrap = Theme.Add(this, new Panel { BackColor = Theme.Canvas },
                    Theme.ContentLeft, Theme.ContentTop, Theme.ContentWidth, 396);

                var perfil = Theme.Add(wrap, new Card(), 0, 0, Theme.ContentWidth, 108);
                Theme.Label(perfil, "Perfil", 20, 12, 300, 22, Theme.Text, 11, true);
                nameEditor = Theme.Edit(perfil, "Seu nome", 20, 40, 360, 36, maxLength: 80);
                nameEditor.Text = settings.Attendant; // preserva o nome já salvo
                Theme.Label(perfil, "Usado na saudação e na variável {seu_nome} das macros.", 20, 84, 712, 20, Theme.Muted, 8.5f);
                saveAttendant = SaveAttendant;
                nameEditor.Leave += async delegate { await SaveAttendant(); };
                nameEditor.KeyDown += async delegate(object? s, KeyEventArgs e) {
                    if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await SaveAttendant(); }
                };
                // salva ~500ms depois de parar de digitar — clicar num botão
                // do menu não dispara Leave de forma confiável no Scintilla
                var nomeTimer = new System.Windows.Forms.Timer { Interval = 500 };
                nomeTimer.Tick += async delegate { nomeTimer.Stop(); await SaveAttendant(); };
                nameEditor.TextChanged += delegate {
                    nomeTimer.Stop(); nomeTimer.Start();
                    refreshGreeting?.Invoke(); // menu acompanha a digitação na hora
                };

                var config = Theme.Add(wrap, new Card(), 0, 116, Theme.ContentWidth, 280);
                startupSwitch = AddEditorSwitch(config, "Iniciar com o Windows", 26, 33, ChangeStartup);
                startupSwitch.SetActive(startup.Checked);
                Theme.Label(config, "Abre o DarkMacro na bandeja quando você entra no Windows.", 75, 60, 650, 24, Theme.Muted);
                MacroSwitch rememberSwitch = null!;
                rememberSwitch = AddEditorSwitch(config, "Lembrar horários da jornada", 26, 115, () => Try(() => {
                    alarms.SetRememberShift(!alarms.RememberShift);
                    rememberSwitch.SetActive(alarms.RememberShift);
                }));
                rememberSwitch.SetActive(alarms.RememberShift);
                Theme.Label(config, "Ao abrir o programa, ativa a última escala salva.", 75, 142, 650, 24, Theme.Muted);
                // liga/desliga geral das macros — mora aqui na aba Config
                macrosSwitch = AddEditorSwitch(config, "Macros ativas", 26, 197, () => Toggle());
                macrosSwitch.SetActive(settings.Active);
                Theme.Label(config, "Liga ou pausa todas as macros de uma vez.", 75, 224, 650, 24, Theme.Muted);
                return wrap;
            }
            var nextAlarm = Theme.Label(this, "Próximo alarme · —", 739, 23, 237, 40, Theme.Accent, 11, true);
            nextAlarm.TextAlign = ContentAlignment.MiddleRight;
            ThemeButton macrosTab = null!, alarmTab = null!, notesTab = null!, configTab = null!, registroTab = null!;
            alarms.ClockCorrected += ShowClockToast;
            Action updateSyncHeader = () => {
                nextAlarm.Visible = current == Section.Macros;
            };
            alarms.CountdownChanged += value => {
                nextAlarm.Text = value;
                updateSyncHeader();
            };
            Action<Section> switchTab = tab => {
                current = tab;
                _ = SaveAttendant(); // nome digitado no Perfil salva ao trocar de tela
                // telas preguiçosas: criadas só na primeira abertura da aba
                if (tab == Section.Notes && notes == null)
                    notes = Theme.Add(this, new NotesPanel(store), Theme.ContentLeft, Theme.ContentTop, Theme.ContentWidth, Theme.ContentHeight);
                if (tab == Section.Registro && registroSales == null)
                    registroSales = Theme.Add(this, new RegistroSales.RegistroSalesPanel(), Theme.ContentLeft, Theme.ContentTop, Theme.ContentWidth, Theme.ContentHeight);
                if (tab == Section.Config && configPanel == null)
                    configPanel = BuildConfig();
                left.Visible = right.Visible = current == Section.Macros;
                if (notes != null)
                {
                    notes.Visible = current == Section.Notes;
                    if (notes.Visible) notes.LoadNotes();
                }
                notesTab.MarkSelected(current == Section.Notes);
                if (configPanel != null) configPanel.Visible = current == Section.Config;
                // saudação clicada → cursor no campo "Seu nome" do Perfil
                if (tab == Section.Config && focusAttendant)
                {
                    focusAttendant = false;
                    BeginInvoke(() => { nameEditor?.Focus(); nameEditor?.SelectAll(); });
                }
                if (registroSales != null) registroSales.Visible = current == Section.Registro;
                alarms.Visible = current == Section.Alarms;
                updateSyncHeader();
                section.Text = current == Section.Notes ? "Notas" : current == Section.Config ? "Config" : current == Section.Registro ? "Registro Sales" : current == Section.Alarms ? "Alarmes da jornada" : "Suas macros";
                subtitle.Text = current == Section.Notes ? "Anotações para consultar durante o atendimento." : current == Section.Config ? "Preferências do DarkMacro e da jornada." : current == Section.Registro ? "Registro de atendimento do Sales" : current == Section.Alarms ? "Início de pausa/lanche e saída avisam 5 min e 15s antes. Retornos, 1min15s." :
                    "Respostas prontas a uma tecla de distância.";
                // rodapé de atalhos só aparece na tela de Macros; erros de
                // outras telas voltam a mostrar a barra via Report()
                // (status ainda é null no switchTab inicial do construtor)
                if (status != null)
                {
                    status.Visible = current == Section.Macros;
                    if (current == Section.Macros && !statusError)
                        status.Text = settings.Active ? StatusHintAtivo : StatusHintPausado;
                }
                configTab.MarkSelected(current == Section.Config);
                registroTab.MarkSelected(current == Section.Registro);
                macrosTab.MarkSelected(current == Section.Macros);
                alarmTab.MarkSelected(current == Section.Alarms);
                // anel de foco só vale durante a navegação por teclado — se a
                // troca de tela foi programática (ex.: alarme), o foco ficava
                // "preso" no botão anterior e a borda roxa não saía
                macrosTab.ClearFocusRing(); alarmTab.ClearFocusRing();
                notesTab.ClearFocusRing(); configTab.ClearFocusRing(); registroTab.ClearFocusRing();
            };
            var navigation = Theme.Add(sidebar, new FlowLayoutPanel {
                FlowDirection = FlowDirection.TopDown, WrapContents = false
            }, 12, 100, 176, 240);
            // item de menu com ícone vetorial (NavButton) — um por seção
            ThemeButton AddNav(string text, int icon, Action act)
            {
                var b = Theme.Add(navigation, new NavButton(icon) { Text = text }, 0, 0, 176, 42);
                b.Click += delegate { act(); };
                return b;
            }
            macrosTab = AddNav("Macros", 0, () => switchTab(Section.Macros));
            alarmTab = AddNav("Alarmes", 1, async () => {
                if (current != Section.Macros || await ConfirmDraft()) switchTab(Section.Alarms);
            });
            macrosTab.Margin = new Padding(0, 0, 0, 4);
            alarmTab.Margin = macrosTab.Margin;
            notesTab = AddNav("Notas", 2, async () => {
                if (current != Section.Macros || await ConfirmDraft()) switchTab(Section.Notes);
            });
            notesTab.Margin = macrosTab.Margin;
            // Registro Sales acima de Config na navegação
            registroTab = AddNav("Registro Sales", 3, async () => {
                if (current != Section.Macros || await ConfirmDraft()) switchTab(Section.Registro);
            });
            registroTab.Margin = macrosTab.Margin;
            configTab = AddNav("Config", 4, async () => {
                if (current != Section.Macros || await ConfirmDraft()) switchTab(Section.Config);
            });
            configTab.Margin = Padding.Empty;

            // saudação do menu — só texto centralizado; o nome se edita em
            // Config > Perfil. Declarada aqui porque usa switchTab.
            void AddGreeting(Panel sidebar)
            {
                var greeting = Theme.Add(sidebar, new FlatLinkLabel {
                    Font = Theme.Font(11, true), LinkColor = Theme.Text, ActiveLinkColor = Theme.Accent,
                    VisitedLinkColor = Theme.Text, LinkBehavior = LinkBehavior.NeverUnderline,
                    TextAlign = ContentAlignment.MiddleCenter, AutoSize = false,
                    AccessibleDescription = "Clique para definir seu nome"
                }, 12, 506, 176, 68);
                string FitGreeting(string text)
                {
                    int limite = greeting.Width - 16;
                    if (TextRenderer.MeasureText(text, greeting.Font).Width <= limite) return text;
                    while (text.Length > 1 &&
                           TextRenderer.MeasureText(text + "…", greeting.Font).Width > limite)
                        text = text[..^1];
                    return text + "…";
                }
                // a saudação lê o texto vivo do campo quando ele existe —
                // atualiza enquanto se digita, antes mesmo de salvar
                refreshGreeting = () => {
                    string nome = nameEditor == null ? settings.Attendant : nameEditor.Text.Trim();
                    greeting.Text = string.IsNullOrWhiteSpace(nome)
                        ? "Definir seu nome"
                        : FitGreeting(Shortcut.GreetingForHour(alarms.AlarmNow.Hour) + ", " + nome);
                };
                alarms.ClockHourChanged += () => refreshGreeting();
                greeting.LinkClicked += async delegate
                {
                    // mesma guarda do botão Config: confirma rascunho de macro
                    if (current == Section.Macros && !await ConfirmDraft()) return;
                    focusAttendant = true;
                    switchTab(Section.Config);
                };
                refreshGreeting();
            }
            AddGreeting(sidebar);
            switchTab(Section.Macros);
            alarms.AlarmRaised += delegate {
                RestoreFromTray();
                switchTab(Section.Alarms);
                Activate();
            };
            alarms.AlarmNotification += (title, message) => tray.ShowBalloonTip(4000, title, message, ToolTipIcon.Info);
            Theme.Add(left, list, 10, 10, 230, 446);
            list.SelectedIndexChanged += async delegate {
                if (syncing || list.SelectedIndex == selected) return;
                int row = list.SelectedIndex;
                if (await ConfirmDraft()) SelectRow(row);
                else ResetSelection();
            };
            Theme.Button(left, "+ Nova macro", 12, 464, 226, 36, async () => {
                if (await ConfirmDraft()) SelectRow(-1);
            });

            Theme.Label(right, "Nome", 20, 16, 446, 21, Theme.Muted);
            name = Theme.Edit(right, "Nome da macro", 20, 40, 446, 36);
            Theme.Label(right, "Tecla de atalho", 20, 89, 240, 21, Theme.Muted);
            for (int i = 0; i < keys.Length; i++)
            {
                string value = "F" + (i + 1);
                keys[i] = (ThemeButton)Theme.Button(right, value, 20 + i * 37, 114, 34, 32, () => {
                    draft.Key = value;
                    draft.Modifiers = 0;
                    ShowKey();
                });
            }
            legacyKey = Theme.Label(right, "", 20, 148, 446, 19, Theme.Muted, 8);
            selectionMode = AddEditorSwitch(right, "Enviar o texto selecionado para outra janela", 20, 167, () => {
                draft.Kind = draft.IsDestination ? "text" : "chat";
                ShowMode();
            });

            messages = Theme.Add(right, new Panel { BackColor = Theme.Card }, 20, 204, 446, 242);
            Theme.Label(messages, "Mensagem", 0, 0, 446, 22, Theme.Muted);
            var bodyFrame = Theme.Add(messages, new EditFrame(highlightFocus: false), 0, 26, 446, 181);
            bodyFrame.Padding = new Padding(11, 9, 6, 8);
            body = ColorMessageEditor.Create();
            bodyFrame.Controls.Add(body);
            Theme.Label(messages, "{saudacao}   {nome}   {seu_nome}", 0, 215, 446, 23, Theme.Muted, 8.5f);

            destination = Theme.Add(right, new Panel { BackColor = Theme.Card }, 20, 204, 446, 242);
            Theme.Label(destination, "Título (ou parte) da janela de destino", 0, 0, 446, 22, Theme.Muted);
            target = Theme.Edit(destination, "Título da janela de destino", 0, 26, 446, 36);
            Theme.Label(destination, "Posição do clique", 0, 69, 240, 21, Theme.Muted, 8.5f);
            Theme.Add(destination, new DirectionPad(MoveOffset), 0, 93, 104, 94);
            horizontalOffset = Theme.Label(destination, "", 134, 102, 150, 22, Theme.Muted);
            verticalOffset = Theme.Label(destination, "", 134, 127, 150, 22, Theme.Muted);
            pressEnter = AddEditorSwitch(destination, "Apertar Enter depois de colar", 128, 161, () => {
                draft.SendEnter = !draft.SendEnter;
                pressEnter?.SetActive(draft.SendEnter);
                UpdateDestinationPreview();
                UpdateSaveButton();
            });
            destinationPreview = Theme.Label(destination, "", 0, 195, 446, 28, Theme.Muted, 9);
            destinationPreview.AutoEllipsis = true;
            destinationPreview.UseMnemonic = false;

            delete = Theme.Button(right, "Excluir", 20, 460, 100, 36, Delete);
            delete.ForeColor = Theme.Error;
            test = Theme.Button(right, "", 218, 460, 120, 36, Test);
            save = Theme.Button(right, "Salvar", 346, 460, 120, 36, async () => await Save(), true);
            name.TextChanged += (_, _) => UpdateSaveButton();
            body.TextChanged += (_, _) => UpdateSaveButton();
            target.TextChanged += (_, _) => {
                UpdateDestinationPreview();
                UpdateSaveButton();
            };

            status = Theme.Label(this, "", Theme.ContentLeft, 608, Theme.ContentWidth, 32, Theme.Muted);
            status.AutoEllipsis = true;
            var credit = Theme.Label(this, "Feito com amor por", 650, 620, 102, 20, Theme.Muted, 8);
            credit.AutoSize = true;
            var author = Theme.Add(this, new FlatLinkLabel { Text = "Sergio Melo", LinkColor = Theme.Text,
                ActiveLinkColor = Theme.Accent, VisitedLinkColor = Theme.Text, LinkBehavior = LinkBehavior.NeverUnderline,
                Font = Theme.Font(8, true), AutoSize = true }, credit.Right + 4, 620, 75, 20);
            author.LinkClicked += delegate { Try(() => Native.Launch("https://www.instagram.com/s.melofh/")); };
            Theme.Label(this, "♥", author.Right + 4, 614, 22, 23, Color.FromArgb(255, 92, 104), 13);
            Native.StyleTitleBar(this);

            hotkeys = new Hotkeys(this, Execute);
            RefreshRows(settings.Entries.Count == 0 ? -1 : 0);
            Shown += delegate
            {
                try { hotkeys.Apply(this.settings); }
                catch (Exception error) { this.settings = new Settings(this.settings.Entries, false, this.settings.Attendant); notice = (notice + " " + error.Message).Trim(); }
                UpdateActivity();
                Report(notice.Length == 0 ? (this.settings.Active ? "Pressione uma tecla configurada para testar sua macro." :
                    "Macros desativadas. Você ainda pode editar e testar pelo painel.") : notice, notice.Length != 0);
            };
            Shown += delegate {
                Try(alarms.RestoreSavedShift);
                CheckUpdates(false);
                // registro do ícone .dmacro em segundo plano — IO de registry
                // que não precisa bloquear a primeira pintura
                _ = Task.Run(() => SaveFileIcon.Register(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));
            };
            if (startInTray) Shown += (_, _) => Hide();
            Shown += (_, _) => BeginInvoke(RevealFirstFrame);
            Application.AddMessageFilter(this);
        }

        void RestoreFromTray()
        {
            if (closing || IsDisposed) return;
            Opacity = 0;
            WindowState = FormWindowState.Normal;
            Show();
            if (Native.IsIconic(Handle)) Native.ShowWindow(Handle, 9);
            BeginInvoke(RevealFirstFrame);
            Activate();
        }

        void ShowClockToast()
        {
            if (IsDisposed) return;
            new NoticeToast("Horário do computador corrigido automaticamente.").Show();
        }

        void RevealFirstFrame()
        {
            if (IsDisposed || closing || !Visible || Opacity != 0) return;
            Native.PaintWindowTree(Handle);
            Opacity = 1;
        }

        async Task ExitFromTray()
        {
            if (exitInProgress || closing) return;
            exitInProgress = true;
            try
            {
                var deadline = Environment.TickCount64 + 5000;
                while (!closing && (savingSettings || busy) && Environment.TickCount64 < deadline)
                    await Task.Delay(30);
                if (closing || IsDisposed) return;
                if (savingSettings)
                {
                    Report("A gravação da configuração está demorando. Tente fechar novamente em instantes.", true);
                    return;
                }
                if (!Visible) RestoreFromTray();
                if (saveAttendant != null && !await saveAttendant())
                {
                    Report("Não foi possível salvar o atendente. Tente fechar novamente.", true);
                    return;
                }
                if (!await ConfirmDraft()) return;
                alarms.FinishShiftEditOutside(null);
                exitRequested = true;
                Close();
            }
            finally { exitInProgress = false; }
        }

        public bool PreFilterMessage(ref Message message)
        {
            if (message.Msg == 0x201 || message.Msg == 0x204 || message.Msg == 0xA1)
            {
                var clicked = Control.FromChildHandle(message.HWnd);
                var window = clicked == null ? Form.ActiveForm : clicked.FindForm();
                if (window == this || (window != null && window.Owner == this))
                {
                    alarms.FinishShiftEditOutside(clicked);
                    Control? active = window.ActiveControl;
                    while (active is ContainerControl container && container.ActiveControl != null)
                        active = container.ActiveControl;
                    if (active is ColorMessageEditor field && clicked != field && !field.Contains(clicked))
                    {
                        field.SetEmptySelection(field.CurrentPosition);
                        window.ActiveControl = null;
                    }
                }
            }
            return false;
        }

        /// <summary>Salva o nome do cartão Perfil (Enter, saída do campo ou
        /// fechamento do app). Nome vazio é permitido → saudação vira
        /// "Definir seu nome".</summary>
        async Task<bool> SaveAttendant()
        {
            if (nameEditor == null) return true;
            // se outra gravação estiver em curso, espera ela terminar — antes
            // o pedido era descartado em silêncio e o nome digitado se perdia
            for (int i = 0; i < 200 && savingSettings; i++) await Task.Delay(25);
            if (savingSettings || nameEditor == null) return true;
            string value = nameEditor.Text.Trim();
            if (value == settings.Attendant) return true;
            try
            {
                var changed = new Settings(settings.Entries, settings.Active, value);
                await ChangeSettings(changed);
            }
            catch (Exception error) { Report(error.Message, true); return false; }
            refreshGreeting?.Invoke();
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tray.Visible = false;
                tray.ContextMenuStrip?.Dispose();
                tray.Dispose();
                Application.RemoveMessageFilter(this);
            }
            base.Dispose(disposing);
        }

        async void CheckUpdates(bool manual)
        {
            if (!update.Enabled) return;
            requestedUpdateResult |= manual;
            if (checkingUpdates) return;
            checkingUpdates = true;
            using var operation = new CancellationTokenSource();
            updateOperation = operation;
            bool accepted = false;
            string? staged = null;
            try
            {
                var installed = typeof(PanelWindow).Assembly.GetName().Version!;
                var latest = await Updates.CheckAsync(installed, operation.Token);
                if (closing || IsDisposed) return;
                update.SetAvailable(latest != null);
                if (!requestedUpdateResult) return;
                update.Enabled = false;
                if (latest == null)
                {
                    Dialogs.UpdateNotice(this, "Seu DarkMacro está atualizado", "Versão instalada: v" + installed.ToString(3));
                    return;
                }
                string targetPath = Application.ExecutablePath;
                string version = latest.Version.ToString(latest.Version.Revision == 0 ? 3 : 4);
                if (!Dialogs.UpdateNotice(this, "DarkMacro v" + version + " disponível",
                    "O programa será reiniciado após instalar a atualização. Depois de reabrir, cole novamente os horários da jornada.",
                    true)) return;
                accepted = true;
                var id = Guid.NewGuid();
                staged = Updates.Stage(targetPath, id);
                update.SetProgress(0);
                update.Enabled = true;
                var progress = new Progress<int>(percent => {
                    if (!closing && !IsDisposed && accepted) update.SetProgress(percent);
                });
                await Updates.DownloadAsync(latest, staged, progress, operation.Token);
                if (closing || IsDisposed) return;
                var helper = await Task.Run(() => Updates.PrepareInstaller(targetPath), operation.Token);
                if (closing || IsDisposed) return;
                operation.Token.ThrowIfCancellationRequested();
                if (busy || !await ConfirmDraft()) return;
                operation.Token.ThrowIfCancellationRequested();
                Updates.StartInstaller(helper, targetPath, id, latest);
                installing = true;
                staged = null;
                Close();
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested)
            {
                if (!closing && !IsDisposed) Report("Atualização cancelada.");
            }
            catch (Exception error)
            {
                if (requestedUpdateResult && !closing && !IsDisposed)
                    Dialogs.UpdateNotice(this, accepted ? "A atualização não foi instalada" :
                        "Não foi possível verificar atualizações", error.Message);
            }
            finally
            {
                if (staged != null)
                    try { File.Delete(staged); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                accepted = false;
                updateOperation = null;
                requestedUpdateResult = checkingUpdates = false;
                if (!closing && !IsDisposed) { update.SetProgress(-1); update.Enabled = true; }
            }
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0112 && (message.WParam.ToInt64() & 0xFFF0) == 0xF020 && !closing)
            {
                Hide();
                return;
            }
            if (message.Msg == 0x312 && hotkeys != null && !closing) hotkeys.Handle(message.WParam.ToInt32());
            base.WndProc(ref message);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (hotkeys != null && !closing)
            {
                try { hotkeys.Apply(settings); }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    Report("Não foi possível registrar os atalhos: " + error.Message, true);
                }
            }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            hotkeys?.HandleDestroyed();
            base.OnHandleDestroyed(e);
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!installing && !exitRequested && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                BeginInvoke(async () => await ExitFromTray());
                return;
            }
            if (notes != null && !notes.CloseNotes()) { e.Cancel = true; exitRequested = false; return; }
            closing = true;
            updateOperation?.Cancel();
            hotkeys.Dispose();
            base.OnFormClosing(e);
        }

        MacroSwitch AddEditorSwitch(Control parent, string label, int x, int y, Action change)
        {
            var control = Theme.Add(parent, new MacroSwitch(label), x, y, 39, 24);
            control.Click += delegate { change(); };
            var text = Theme.Label(parent, label, x + 49, y, parent.Width - x - 49, 24);
            text.Click += delegate { control.PerformClick(); };
            return control;
        }

        void MoveOffset(int x, int y)
        {
            draft.X = Math.Max(-99999, Math.Min(99999, draft.X + x));
            draft.Y = Math.Max(-99999, Math.Min(99999, draft.Y + y));
            ShowOffsets();
        }

        void ShowOffsets()
        {
            horizontalOffset.Text = "Horizontal  " + draft.X + " px";
            verticalOffset.Text = "Vertical  " + draft.Y + " px";
            UpdateSaveButton();
        }
        void Report(string message, bool error = false)
        {
            statusError = error;
            status.Visible = true; // mensagem/erro precisa aparecer em qualquer tela
            status.Text = message;
            status.ForeColor = error ? Theme.Error : Theme.Muted;
        }
        void Try(Action action) { try { action(); } catch (Exception error) { Report(error.Message, true); } }
        void RefreshRows(int row)
        {
            syncing = true;
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                foreach (var item in settings.Entries) list.Items.Add(item);
                list.SelectedIndex = row;
            }
            finally { list.EndUpdate(); syncing = false; }
            LoadRow(row);
        }
        void SelectRow(int row)
        {
            syncing = true;
            try { list.SelectedIndex = row; }
            finally { syncing = false; }
            LoadRow(row);
            if (row < 0) name.Focus();
        }
        void LoadRow(int row)
        {
            loadingDraft = true;
            try
            {
                selected = row;
                draft = row < 0 ? new Shortcut { Kind = "text", Name = "", Key = "", Body = "" } : settings.Entries[row].Copy();
                name.Text = draft.Name;
                name.EmptyUndoBuffer();
                body.Text = draft.Body ?? "";
                body.EmptyUndoBuffer();
                target.Text = draft.Title ?? "";
                target.EmptyUndoBuffer();
                ShowKey();
                ShowMode();
                ShowOffsets();
                pressEnter.SetActive(draft.SendEnter);
                delete.Enabled = row >= 0 && !IsDefaultMacro(row);
                selectionMode.Enabled = !IsDefaultMacro(row);
            }
            finally { loadingDraft = false; }
            UpdateSaveButton();
        }

        bool IsDefaultMacro(int row)
        {
            if (row < 0) return false;
            string kind = settings.Entries[row].Kind;
            return kind == "greeting" || kind == "farewell" ||
                (kind == "chat" && row == settings.Entries.FindIndex(entry => entry.IsDestination));
        }
        void ShowMode()
        {
            messages.Visible = !draft.IsDestination;
            destination.Visible = draft.IsDestination;
            selectionMode.SetActive(draft.IsDestination);
            test.Text = draft.IsDestination ? "Testar posição" : "Prévia";
            UpdateSaveButton();
        }
        void UpdateDestinationPreview()
        {
            var title = target.Text.Trim();
            destinationPreview.Text = title.Length == 0 ? "Informe a janela que vai receber o texto selecionado." :
                $"{draft.Caption} cola a seleção em “{title}”" +
                (draft.SendEnter ? " e pressiona Enter." : ".");
        }

        void ShowKey()
        {
            for (int i = 0; i < keys.Length; i++)
            {
                var key = keys[i];
                key.Enabled = OwnerOf((int)(Keys.F1 + i)) == null;
                key.MarkSelected(draft.Modifiers == 0 && draft.Key == key.Text);
            }
            UpdateDestinationPreview();
            legacyKey.Text = draft.VirtualKey != 0 &&
                (draft.Modifiers != 0 || draft.VirtualKey < (int)Keys.F1 || draft.VirtualKey > (int)Keys.F12) ?
                "Atalho salvo: " + draft.Caption : "";
            UpdateSaveButton();
        }
        Shortcut ReadDraft()
        {
            var entry = draft.Copy();
            entry.Name = name.Text.Trim();
            if (entry.IsDestination)
            {
                entry.Title = target.Text.Trim();
                entry.CustomName = true;
            }
            else entry.Body = Shortcut.NormalizeBody(body.Text);
            return entry;
        }

        void ResetSelection()
        {
            syncing = true;
            try { list.SelectedIndex = selected; }
            finally { syncing = false; }
        }

        async Task<bool> ConfirmDraft()
        {
            if (savingSettings) return false;
            if (!HasDraftChanges()) return true;
            var answer = Dialogs.ConfirmEdits(this);
            if (answer == DialogResult.Cancel) return false;
            if (answer == DialogResult.Yes) return await Save();
            LoadRow(selected);
            return true;
        }

        void UpdateSaveButton()
        {
            if (IsDisposed) return;
            if (!loadingDraft && save != null) save.Enabled = !savingSettings && HasDraftChanges();
        }

        bool HasDraftChanges()
        {
            var entry = ReadDraft();
            var saved = selected < 0 ? new Shortcut { Kind = "text", Name = "", Body = "" } : settings.Entries[selected];
            return entry.Name != saved.Name || entry.Binding != saved.Binding || entry.Kind != saved.Kind ||
                (entry.IsDestination ? entry.Title != saved.Title || entry.X != saved.X || entry.Y != saved.Y || entry.SendEnter != saved.SendEnter :
                    entry.Body != Shortcut.NormalizeBody(saved.Body));
        }
        async Task ChangeSettings(Settings next)
        {
            if (savingSettings) throw new InvalidOperationException("Aguarde a gravação da configuração.");
            savingSettings = true;
            save.Enabled = false;
            try
            {
                hotkeys.Apply(next);
                try { await Task.Run(() => store.Save(next)); }
                catch
                {
                    if (!closing) hotkeys.Apply(settings);
                    throw;
                }
                settings = next;
            }
            finally
            {
                savingSettings = false;
                if (selected < settings.Entries.Count) UpdateSaveButton();
            }
        }
        void UpdateActivity()
        {
            activity.Text = settings.Active ? "Macros ativas" : "Macros pausadas";
            activity.ForeColor = settings.Active ? Theme.Accent : Theme.Muted;
            toggle.SetActive(settings.Active);
            macrosSwitch?.SetActive(settings.Active);
        }
        async void Toggle()
        {
            if (savingSettings) return;
            try {
                await ChangeSettings(new Settings(settings.Entries, !settings.Active, settings.Attendant));
                UpdateActivity();
                Report(settings.Active ? "Macros ativadas." : "Macros desativadas. Você ainda pode editar e testar pelo painel.");
            }
            catch (Exception error) { Report(error.Message, true); }
        }
        Shortcut? OwnerOf(int binding) { return settings.Entries.Where((entry, index) => index != selected && entry.Binding == binding).FirstOrDefault(); }
        async Task<bool> Save()
        {
            if (savingSettings) return false;
            try {
                var entry = ReadDraft();
                var items = settings.Entries.ToList();
                var owner = OwnerOf(entry.Binding);
                if (owner != null && (selected < 0 || entry.Binding != items[selected].Binding))
                    throw new InvalidDataException(entry.Caption + " já está atribuído a “" + owner.Name + "”.");
                int row = selected < 0 ? items.Count : selected;
                if (selected < 0) items.Add(entry); else items[row] = entry;
                await ChangeSettings(new Settings(items, settings.Active, settings.Attendant));
                RefreshRows(row);
                Report("Salvo. " + entry.Caption + (settings.Active ? " já está ativo." : " fica pausado até você ativar as macros."));
                return true;
            }
            catch (Exception error) { Report(error.Message, true); return false; }
        }
        async void Delete()
        {
            if (savingSettings || selected < 0 || IsDefaultMacro(selected)) return;
            if (!Dialogs.Notice(this, "Excluir macro", "Excluir “" + draft.Name + "”?", "Excluir")) return;
            try {
                var items = settings.Entries.ToList();
                items.RemoveAt(selected);
                await ChangeSettings(new Settings(items, settings.Active, settings.Attendant));
                RefreshRows(Math.Min(selected, items.Count - 1));
                Report("Macro excluída.");
            }
            catch (Exception error) { Report(error.Message, true); }
        }
        async void Test()
        {
            try
            {
                var entry = ReadDraft();
                if (!entry.IsDestination) { Preview(entry, null); return; }
                Settings.ValidateDestination(entry);
                var matches = Native.FindWindows(entry.Title, Handle);
                if (matches.Count == 0) throw new InvalidOperationException("Abra a janela de destino para testar a posição.");
                var chosen = matches.Count == 1 ? matches[0] : Dialogs.SelectDestination(this, matches);
                if (chosen == null) return;
                if (await WaitForDestination(entry, Handle, chosen.Value, requireMacros: false) is not { } point) return;
                if (!Native.SetCursorPos(point.X, point.Y)) throw Native.Error();
                destinations[entry.Title] = chosen.Value;
                Report("Posição conferida. Salve para usar esses ajustes na macro.");
            }
            catch (Exception error) { Report(error.Message, true); }
        }
        void Preview(Shortcut entry, string? fromKey)
        {
            if (preview != null) preview.Close();
            var form = new PreviewWindow(entry, fromKey, Icon, settings.Attendant, () => alarms.AlarmNow.Hour, firstNameOnly);
            preview = form;
            form.FormClosed += delegate { if (preview == form) preview = null; };
            form.Show(this);
        }
        (Shortcut Entry, IntPtr Window)? pendingMacro;

        async void Execute(Shortcut entry)
        {
            if (closing || savingSettings || !settings.Active) return;
            var active = Native.GetForegroundWindow();
            if (preview != null && active == preview.Handle) return;
            if (busy)
            {
                pendingMacro = (entry, active);
                return;
            }
            busy = true;
            try
            {
                if (active == Handle)
                {
                    if (entry.IsDestination) Report("Macro detectada · " + entry.Caption + ". Use Testar posição para conferir o destino.");
                    else Preview(entry, entry.Caption);
                }
                else if (entry.IsDestination) await SendSelection(entry, active);
                else
                {
                    await using var clipboard = await MacroClipboard.Capture();
                    var input = entry.UsesName ? await MacroClipboard.ReadText() : "";
                    if (entry.UsesName && input.Trim(' ', '\t', '\r', '\n').Length == 0)
                        throw new InvalidOperationException("Copie o nome do entregador antes de usar " + entry.Caption + ".");
                    if (!CanSend(active)) return;
                    await Native.WaitForModifiers();
                    if (!CanSend(active)) return;
                    if (await clipboard.WriteText(entry.Expand(input, alarms.AlarmNow.Hour, settings.Attendant, firstNameOnly)) &&
                        CanSend(active))
                        clipboard.Paste();
                }
            }
            catch (Exception error)
            {
                if (!closing)
                {
                    Report(error.Message, true);
                    if (active != Handle) Dialogs.Notice(this, "Erro na macro", error.Message);
                }
            }
            finally
            {
                busy = false;
                var next = pendingMacro;
                pendingMacro = null;
                if (next is { } request && CanSend(request.Window)) Execute(request.Entry);
            }
        }
        Native.DestinationWindow ResolveDestination(string title)
        {
            var matches = Native.FindWindows(title, Handle);
            if (destinations.TryGetValue(title, out var previous))
            {
                foreach (var candidate in matches)
                    if (candidate.Handle == previous.Handle && candidate.ProcessId == previous.ProcessId)
                        return candidate;
                destinations.Remove(title);
            }
            if (matches.Count == 1)
            {
                destinations[title] = matches[0];
                return matches[0];
            }
            if (matches.Count == 0)
                throw new InvalidOperationException("Abra a janela “" + title + "” antes de usar a macro.");
            throw new InvalidOperationException("Mais de uma janela corresponde ao título. Use Testar posição para escolher o destino.");
        }

        async Task SendSelection(Shortcut entry, IntPtr source)
        {
            if (Native.IsTerminal(source))
                throw new InvalidOperationException("Copie manualmente o texto do terminal. A macro não envia Ctrl+C nessa janela.");
            var destination = ResolveDestination(entry.Title);
            await Native.WaitForModifiers();
            if (!CanSend(source)) return;
            await using var clipboard = await MacroClipboard.Capture();
            if (!CanSend(source) || !clipboard.IsCurrent) return;
            uint beforeCopy = MacroClipboard.GetClipboardSequenceNumber();
            Native.Press(Keys.C, true);
            var until = System.Diagnostics.Stopwatch.StartNew();
            while (MacroClipboard.GetClipboardSequenceNumber() == beforeCopy && until.ElapsedMilliseconds < 1500)
            {
                if (!CanSend(source)) return;
                await Task.Delay(25);
            }
            if (!CanSend(source)) return;
            if (MacroClipboard.GetClipboardSequenceNumber() == beforeCopy)
                throw new InvalidOperationException("Não foi possível copiar o texto selecionado.");
            uint copied = MacroClipboard.GetClipboardSequenceNumber();
            clipboard.TakeOwnershipOfCopy(copied);
            string text = await MacroClipboard.ReadText();
            if (!CanSend(source) || MacroClipboard.GetClipboardSequenceNumber() != copied) return;
            if (text.Length == 0) throw new InvalidOperationException("A seleção copiada não contém texto.");
            if (await WaitForDestination(entry, source, destination) is not { } point) return;
            if (!CanSend(destination.Handle)) return;
            if (!await clipboard.WriteText(text))
                throw new InvalidOperationException("A área de transferência mudou antes da colagem.");
            EnsureDestination(entry, destination);
            if (!Native.IsDestinationPoint(destination, point))
                throw new InvalidOperationException("A posição do clique ficou coberta. Confira em Testar posição.");
            Native.Click(point.X, point.Y);
            // O clique precisa chegar ao campo antes de o destino processar o Ctrl+V.
            await Task.Delay(60);
            if (closing || !settings.Active) return;
            EnsureDestination(entry, destination);
            if (!clipboard.Paste())
                throw new InvalidOperationException("A área de transferência mudou antes da colagem.");
            if (!entry.SendEnter) return;
            await Task.Delay(160);
            if (CanSend(destination.Handle) && Native.IsDestinationActive(destination, entry.Title) &&
                clipboard.IsCurrent)
                Native.Press(Keys.Enter);
        }

        async Task<Point?> WaitForDestination(Shortcut entry, IntPtr source, Native.DestinationWindow destination,
            bool requireMacros = true)
        {
            bool restoring = Native.IsIconic(destination.Handle);
            Native.Activate(destination.Handle);
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            Point? lastPoint = null;
            long stableSince = 0;
            bool retried = false;
            while (elapsed.ElapsedMilliseconds < 3000)
            {
                if (closing || (requireMacros && !settings.Active)) return null;
                var foreground = Native.GetForegroundWindow();
                if (foreground != IntPtr.Zero && foreground != source && foreground != destination.Handle)
                    throw new InvalidOperationException("O foco mudou antes da colagem.");

                if (!retried && foreground == source && elapsed.ElapsedMilliseconds >= 250)
                {
                    retried = true;
                    Native.Activate(destination.Handle);
                }
                if (!Native.IsIconic(destination.Handle) && Native.IsDestinationActive(destination, entry.Title))
                {
                    var point = DestinationPoint(entry, destination.Handle);
                    if (!Native.IsDestinationPoint(destination, point)) lastPoint = null;
                    else if (lastPoint != point)
                    {
                        lastPoint = point;
                        stableSince = elapsed.ElapsedMilliseconds;
                    }
                    else if (elapsed.ElapsedMilliseconds - stableSince >= (restoring ? 120 : 25))
                        return point;
                }
                else lastPoint = null;
                await Task.Delay(25);
            }
            throw new InvalidOperationException("A janela de destino não ficou pronta. Confira o título e o ponto em Testar posição.");
        }

        static void EnsureDestination(Shortcut entry, Native.DestinationWindow destination)
        {
            if (Native.IsIconic(destination.Handle) || !Native.IsDestinationActive(destination, entry.Title))
                throw new InvalidOperationException("A janela de destino perdeu o foco antes da colagem.");
        }
        bool CanSend(IntPtr targetWindow) { return !closing && settings.Active && Native.GetForegroundWindow() == targetWindow; }
        internal static Point DestinationPoint(Shortcut entry, IntPtr hwnd)
        {
            Native.Rect bounds;
            if (!Native.GetWindowRect(hwnd, out bounds)) throw Native.Error();
            return DestinationPoint(entry, bounds, Native.GetDpiForWindow(hwnd));
        }

        internal static Point DestinationPoint(Shortcut entry, Native.Rect bounds, uint dpi)
        {
            int bottomInset = (int)Math.Round(30 * Math.Max(96, dpi) / 96.0);
            int x = bounds.Left + (bounds.Right - bounds.Left) / 2 + entry.X;
            int y = bounds.Bottom - bottomInset + entry.Y;
            if (x < bounds.Left || x >= bounds.Right || y < bounds.Top || y >= bounds.Bottom)
                throw new InvalidOperationException("O clique ficou fora da janela. Ajuste os deslocamentos.");
            return new Point(x, y);
        }
    }
}
