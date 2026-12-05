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
        readonly ShortcutList list = new ShortcutList();
        readonly Label status, activity, editorTitle, explanation, hint, offset, keyLabel;
        readonly TextBox name, body, target;
        readonly Button key, test, delete;
        readonly MacroSwitch toggle;
        readonly AlarmPanel alarms;
        readonly UpdateButton update;
        bool checkingUpdates, requestedUpdateResult;
        readonly Panel messages, destination;
        Shortcut draft;
        int selected = -1;
        bool syncing, busy, closing;
        Form preview, picker;

        public PanelWindow(SettingsStore store, Settings settings, string notice)
        {
            this.store = store;
            this.settings = settings;
            string version = "v" + Version.Parse(Application.ProductVersion).ToString(3);
            Text = "DarkMacro · " + version;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(938, 612);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Font(9);
            BackColor = Theme.Canvas;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            DoubleBuffered = true;

            Theme.Label(this, "DarkMacro", 92, 19, 186, 39, size: 23, bold: true);
            Theme.Label(this, version, 279, 28, 85, 30, Theme.Muted, bold: true);
            activity = Theme.Label(this, "", 713, 48, 124, 32);
            activity.TextAlign = ContentAlignment.MiddleRight;
            toggle = Theme.Add(this, new MacroSwitch(), 851, 50, 62, 28);
            toggle.Click += delegate { Toggle(); };
            update = Theme.Add(this, new UpdateButton(), 876, 566, 38, 38);
            update.Click += delegate { CheckUpdates(true); };

            var left = Theme.Add(this, new Card(), 24, 102, 298, 456);
            var right = Theme.Add(this, new Card(), 342, 102, 572, 456);
            alarms = Theme.Add(this, new AlarmPanel(), 24, 102, 890, 456);
            alarms.Visible = false;
            Button macrosTab = null, alarmTab = null;
            Action<bool> switchTab = showAlarms => {
                left.Visible = right.Visible = !showAlarms;
                alarms.Visible = showAlarms;
                macrosTab.Enabled = showAlarms;
                alarmTab.Enabled = !showAlarms;
            };
            macrosTab = Theme.Button(this, "Macros", 94, 62, 90, 30, () => switchTab(false));
            alarmTab = Theme.Button(this, "Alarme", 190, 62, 90, 30, () => switchTab(true));
            switchTab(false);
            alarms.AlarmRaised += delegate {
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                switchTab(true);
                Activate();
            };
            Theme.Label(left, "Minhas macros", 20, 19, 250, 30, size: 12, bold: true);
            Theme.Add(left, list, 16, 64, 266, 319);
            list.SelectedIndexChanged += delegate { if (!syncing && list.SelectedIndex >= 0) LoadRow(list.SelectedIndex); };
            Theme.Button(left, "+ Nova macro", 19, 396, 145, 38, () => SelectRow(-1));
            delete = Theme.Button(left, "Excluir", 174, 396, 105, 38, Delete);

            editorTitle = Theme.Label(right, "", 24, 15, 524, 35, size: 16, bold: true);
            explanation = Theme.Label(right, "", 24, 52, 524, 25, Theme.Muted);
            messages = Theme.Add(right, new Panel { BackColor = Theme.Card }, 24, 86, 524, 289);
            Theme.Label(messages, "Nome", 0, 0, 339, 23, bold: true);
            name = Theme.Edit(messages, "Nome da macro", 0, 28, 339, 33);
            Theme.Label(messages, "Texto da mensagem", 0, 81, 524, 23, bold: true);
            hint = Theme.Label(messages, "", 0, 108, 524, 22, Theme.Muted);
            body = Theme.Edit(messages, "Texto da mensagem", 0, 136, 524, 151, true);

            destination = Theme.Add(right, new Panel { BackColor = Theme.Card, Visible = false }, 24, 132, 524, 248);
            Theme.Label(destination, "Título da janela de destino", 0, 0, 524, 20, bold: true);
            target = Theme.Edit(destination, "Título da janela de destino", 0, 22, 524, 26);
            target.TextChanged += delegate {
                list.DestinationName = Shortcut.DestinationName(target.Text.Trim());
                list.Invalidate();
            };
            Theme.Label(destination, "Posição do clique", 0, 65, 524, 23, bold: true);
            AddArrow("↑", "Mover para cima", 44, 94, 0, -5);
            AddArrow("←", "Mover para a esquerda", 0, 130, -5, 0);
            AddArrow("→", "Mover para a direita", 88, 130, 5, 0);
            AddArrow("↓", "Mover para baixo", 44, 166, 0, 5);
            offset = Theme.Label(destination, "", 159, 103, 337, 54);
            Theme.Label(destination, "Cada seta move 5 px.", 159, 163, 337, 24, Theme.Muted);
            keyLabel = Theme.Label(right, "Tecla", 382, 86, 55, 23, bold: true);
            key = Theme.Button(right, "", 382, 114, 166, 33, OpenPicker);
            key.AccessibleName = "Escolher tecla";
            key.BringToFront();
            keyLabel.BringToFront();
            test = Theme.Button(right, "", 232, 396, 149, 38, Test);
            Theme.Button(right, "Salvar alterações", 395, 396, 153, 38, Save, true);

            status = Theme.Label(this, "", 27, 565, 483, 42, Theme.Muted);
            var credit = Theme.Label(this, "Feito com amor por", 529, 576, 110, 24, Theme.Muted);
            credit.AutoSize = true;
            var author = Theme.Add(this, new LinkLabel { Text = "Sergio Melo", LinkColor = Color.FromArgb(198, 214, 245),
                ActiveLinkColor = Theme.Text, VisitedLinkColor = Color.FromArgb(198, 214, 245), LinkBehavior = LinkBehavior.NeverUnderline,
                Font = Theme.Font(9, true), AutoSize = true }, credit.Right + 1, 576, 75, 24);
            author.LinkClicked += delegate { Try(() => Native.Launch("https://www.instagram.com/s.melofh/")); };
            var heart = Theme.Label(this, "♥", author.Right + 3, 566, 26, 26, Color.FromArgb(255, 92, 104), size: 17);
            heart.Font = new Font("Segoe UI Symbol", 17);

            hotkeys = new Hotkeys(this, Execute);
            RefreshRows(0);
            Shown += delegate
            {
                Native.DarkTitle(Handle);
                try { hotkeys.Apply(this.settings, null); }
                catch (Exception error) { this.settings = new Settings(this.settings.Entries, false); notice = (notice + " " + error.Message).Trim(); }
                UpdateActivity();
                Report(notice.Length == 0 ? (this.settings.Active ? "Pressione uma tecla configurada para testar sua macro." :
                    "Macros desativadas. Você ainda pode editar e testar pelo painel.") : notice, notice.Length != 0);
            };
            Shown += delegate { CheckUpdates(false); };
            Application.AddMessageFilter(this);
        }

        public bool PreFilterMessage(ref Message message)
        {
            if (message.Msg == 0x201 || message.Msg == 0x204 || message.Msg == 0xA1)
            {
                var clicked = Control.FromChildHandle(message.HWnd);
                if (!alarms.IsScheduleInput(clicked)) alarms.ReleaseScheduleFocus();
            }
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Application.RemoveMessageFilter(this);
            base.Dispose(disposing);
        }

        async void CheckUpdates(bool manual)
        {
            if (!update.Enabled) return;
            requestedUpdateResult |= manual;
            if (checkingUpdates) return;
            checkingUpdates = true;
            bool accepted = false;
            string staged = null;
            try
            {
                var installed = Version.Parse(Application.ProductVersion);
                var latest = await Task.Run(() => Updates.Check(installed));
                if (closing || IsDisposed) return;
                update.SetAvailable(latest != null);
                if (!requestedUpdateResult) return;
                update.Enabled = false;
                if (latest == null)
                {
                    MessageBox.Show(this, "Seu DarkMacro v" + installed.ToString(3) + " está atualizado.",
                        "Atualizações", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string version = latest.Version.ToString(latest.Version.Revision == 0 ? 3 : 4);
                if (MessageBox.Show(this, "Baixar e instalar o DarkMacro v" + version +
                    " agora? O programa será reiniciado. Salve suas edições antes de continuar. A escala de alarmes desta sessão precisará ser colada novamente.",
                    "Atualização disponível", MessageBoxButtons.YesNo, MessageBoxIcon.Information,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                accepted = true;
                string targetPath = Application.ExecutablePath;
                var id = Guid.NewGuid();
                staged = Updates.Stage(targetPath, id);
                update.SetProgress(0);
                var progress = new Progress<int>(percent => {
                    if (!closing && !IsDisposed && accepted) update.SetProgress(percent);
                });
                await Task.Run(() => Updates.Download(latest, staged, progress));
                if (closing || IsDisposed) return;
                Updates.StartInstaller(targetPath, id, latest);
                staged = null;
                Close();
            }
            catch (Exception error)
            {
                if (requestedUpdateResult && !closing && !IsDisposed)
                    MessageBox.Show(this, (accepted ? "A atualização não foi instalada. " : "Não foi possível verificar as atualizações. ") + error.Message,
                        "Atualizações", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (staged != null)
                    try { File.Delete(staged); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                accepted = false;
                requestedUpdateResult = checkingUpdates = false;
                if (!closing && !IsDisposed) { update.SetProgress(-1); update.Enabled = true; }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Theme.Rounded(e.Graphics, new Rectangle(24, 25, 50, 50), 10, Theme.Selected, Theme.Selected);
            for (int i = 0; i < 3; i++) Theme.Rounded(e.Graphics, new Rectangle(36, 39 + i * 9, i == 2 ? 20 : 27, 5), 2, Theme.Mint, Theme.Mint);
        }
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x312 && hotkeys != null && !closing) hotkeys.Handle(message.WParam.ToInt32());
            base.WndProc(ref message);
        }
        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (key.Focused && keyData == (Keys.Alt | Keys.Down))
            {
                OpenPicker();
                return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            closing = true;
            hotkeys.Dispose();
            base.OnFormClosing(e);
        }

        void AddArrow(string caption, string label, int x, int y, int dx, int dy)
        {
            Theme.Button(destination, caption, x, y, 38, 30, () => {
                draft.X = Math.Max(-99999, Math.Min(99999, draft.X + dx));
                draft.Y = Math.Max(-99999, Math.Min(99999, draft.Y + dy));
                ShowOffsets();
            }).AccessibleName = label;
        }
        void ShowOffsets() { offset.Text = "Horizontal  " + draft.X + " px\r\nVertical       " + draft.Y + " px"; }
        void Report(string message, bool error = false) { status.Text = message; status.ForeColor = error ? Theme.Error : Theme.Muted; }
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
            selected = row;
            draft = row < 0 ? new Shortcut { Kind = "text", Name = "", Key = "", Body = "" } : settings.Entries[row].Copy();
            editorTitle.Text = row < 0 ? "Nova macro" : "Editar macro";
            name.Text = draft.Name;
            ShowKey();
            messages.Visible = !draft.IsDestination;
            destination.Visible = draft.IsDestination;
            keyLabel.Location = draft.IsDestination ? new Point(322, 87) : new Point(382, 86);
            key.Top = draft.IsDestination ? 84 : 114;
            test.Text = draft.IsDestination ? "Testar posição" : "Testar mensagem";
            delete.Enabled = row >= 0 && draft.Kind == "text";
            if (draft.IsDestination)
            {
                target.Text = draft.Title; ShowOffsets();
                explanation.Text = "Copia a seleção, clica na janela de destino, cola e envia.";
            }
            else
            {
                body.Text = draft.Body;
                explanation.Text = draft.Kind == "greeting" ? "Cola uma saudação com o nome copiado." : "Cola a mensagem na janela ativa.";
                hint.Text = draft.Kind == "greeting" ? "{saudação} varia com a hora. {nome} vem da área de transferência." : "Quebras de linha são preservadas ao colar.";
            }
        }
        void ShowKey() { key.Text = draft.VirtualKey == Keys.None ? "Escolher tecla  ▾" : draft.Caption + "  ▾"; }
        Shortcut ReadDraft()
        {
            var entry = draft.Copy();
            if (entry.IsDestination)
            {
                entry.Title = target.Text.Trim();
                entry.Name = Shortcut.DestinationName(entry.Title);
            }
            else { entry.Name = name.Text.Trim(); entry.Body = Shortcut.NormalizeBody(body.Text); }
            return entry;
        }
        void ChangeSettings(Settings next)
        {
            hotkeys.Apply(next, () => store.Save(next));
            settings = next;
        }
        void UpdateActivity()
        {
            activity.Text = settings.Active ? "Macros ativas" : "Macros pausadas";
            activity.ForeColor = settings.Active ? Theme.Mint : Theme.Muted;
            toggle.SetActive(settings.Active);
        }
        void Toggle()
        {
            Try(() => {
                ChangeSettings(new Settings(settings.Entries, !settings.Active));
                UpdateActivity();
                Report(settings.Active ? "Macros ativadas." : "Macros desativadas. Você ainda pode editar e testar pelo painel.");
            });
        }
        Shortcut OwnerOf(Keys value) { return settings.Entries.Where((entry, index) => index != selected && entry.VirtualKey == value).FirstOrDefault(); }
        void Save()
        {
            Try(() => {
                var entry = ReadDraft();
                var items = settings.Entries.ToList();
                var owner = OwnerOf(entry.VirtualKey);
                if (owner != null && (selected < 0 || entry.Binding != items[selected].Binding))
                    throw new InvalidDataException(entry.Caption + " já está atribuído a “" + owner.Name + "”.");
                int row = selected < 0 ? items.Count : selected;
                if (selected < 0) items.Add(entry); else items[row] = entry;
                ChangeSettings(new Settings(items, settings.Active));
                RefreshRows(row);
                Report("Salvo. " + entry.Caption + (settings.Active ? " já está ativo." : " fica pausado até você ativar as macros."));
            });
        }
        void Delete()
        {
            if (selected < 0 || draft.Kind != "text") return;
            if (MessageBox.Show(this, "Excluir “" + draft.Name + "”?", "Excluir macro",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Try(() => {
                var items = settings.Entries.ToList();
                items.RemoveAt(selected);
                ChangeSettings(new Settings(items, settings.Active));
                RefreshRows(Math.Min(selected, items.Count - 1));
                Report("Macro excluída.");
            });
        }
        void OpenPicker()
        {
            if (picker != null) { picker.Close(); return; }
            var original = selected < 0 ? null : settings.Entries[selected];
            var menu = new KeyPicker(draft, original, OwnerOf);
            picker = menu;
            var anchor = key.PointToScreen(new Point(key.Width, key.Height + 4));
            var area = Screen.FromControl(key).WorkingArea;
            menu.Location = new Point(Math.Max(area.Left, anchor.X - menu.Width),
                anchor.Y + menu.Height <= area.Bottom ? anchor.Y : Math.Max(area.Top, anchor.Y - menu.Height - key.Height - 8));
            menu.Deactivate += delegate
            {
                // Deixe o clique no botão chegar ao manipulador que alterna o seletor.
                if (Control.MouseButtons == MouseButtons.Left &&
                    key.RectangleToScreen(key.ClientRectangle).Contains(Cursor.Position)) return;
                if (!menu.IsDisposed) menu.Close();
            };
            menu.FormClosed += delegate
            {
                picker = null;
                if (closing || menu.SelectedKey == null) return;
                draft.Key = menu.SelectedKey;
                draft.Modifiers = menu.SelectedModifiers;
                ShowKey();
            };
            menu.Show(this);
        }
        void Test()
        {
            Try(() => {
                var entry = ReadDraft();
                if (!entry.IsDestination) { Preview(entry, null); return; }
                Settings.ValidateDestination(entry);
                var window = Native.FindWindow(entry.Title, Handle);
                if (window == IntPtr.Zero) throw new InvalidOperationException("Abra a janela de destino para testar a posição.");
                var point = DestinationPoint(entry, window);
                Native.Activate(window);
                Native.SetCursorPos(point.X, point.Y);
                Report("Posição conferida. Salve para usar esses ajustes na macro.");
            });
        }
        void Preview(Shortcut entry, string fromKey)
        {
            if (preview != null) preview.Close();
            var form = new PreviewWindow(entry, fromKey, Icon);
            preview = form;
            form.FormClosed += delegate { if (preview == form) preview = null; };
            form.Show(this);
        }
        async void Execute(Shortcut entry)
        {
            if (busy || closing || !settings.Active || picker != null) return;
            var active = Native.GetForegroundWindow();
            if (preview != null && active == preview.Handle) return;
            busy = true;
            try
            {
                if (active == Handle)
                {
                    if (entry.IsDestination) Report("Macro detectada · " + entry.Caption + ". Use Testar posição para conferir o destino.");
                    else Preview(entry, entry.Caption);
                }
                else if (entry.IsDestination) await SendSelection(entry);
                else
                {
                    var input = entry.Kind == "greeting" ? await MacroClipboard.ReadText() : "";
                    if (entry.Kind == "greeting" && input.Trim(' ', '\t', '\r', '\n').Length == 0)
                        throw new InvalidOperationException("Copie o nome do entregador antes de usar " + entry.Caption + ".");
                    if (!CanSend(active)) return;
                    await MacroClipboard.WriteText(entry.Expand(input, DateTime.Now.Hour));
                    if (CanSend(active)) Native.Press(Keys.V, true);
                }
            }
            catch (Exception error)
            {
                if (!closing)
                {
                    Report(error.Message, true);
                    if (active != Handle) MessageBox.Show(error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            finally { busy = false; }
        }
        async Task SendSelection(Shortcut entry)
        {
            uint beforeCopy = MacroClipboard.GetClipboardSequenceNumber();
            Native.Press(Keys.C, true);
            var until = System.Diagnostics.Stopwatch.StartNew();
            while (MacroClipboard.GetClipboardSequenceNumber() == beforeCopy && until.ElapsedMilliseconds < 1500)
            {
                if (closing || !settings.Active) return;
                await Task.Delay(25);
            }
            if (closing || !settings.Active) return;
            if (MacroClipboard.GetClipboardSequenceNumber() == beforeCopy)
                throw new InvalidOperationException("Não foi possível copiar o texto selecionado.");
            string text = await MacroClipboard.ReadText();
            if (closing || !settings.Active) return;
            if (text.Length == 0) throw new InvalidOperationException("A seleção copiada não contém texto.");
            var window = Native.FindWindow(entry.Title, Handle);
            if (window == IntPtr.Zero) throw new InvalidOperationException("Abra a janela “" + entry.Title + "” antes de usar a macro.");
            Native.Activate(window);
            await Task.Delay(400);
            if (closing || !settings.Active) return;
            if (Native.GetForegroundWindow() != window) throw new InvalidOperationException("A janela de destino perdeu o foco antes do clique.");
            var point = DestinationPoint(entry, window);
            Native.Click(point.X, point.Y);
            await Task.Delay(160);
            if (!CanSend(window)) return;
            await MacroClipboard.WriteText(text);
            if (!CanSend(window)) return;
            Native.Press(Keys.V, true);
            await Task.Delay(160);
            if (CanSend(window)) Native.Press(Keys.Enter);
        }
        bool CanSend(IntPtr targetWindow) { return !closing && settings.Active && Native.GetForegroundWindow() == targetWindow; }
        internal static Point DestinationPoint(Shortcut entry, IntPtr hwnd)
        {
            Native.Rect bounds;
            if (!Native.GetWindowRect(hwnd, out bounds)) throw Native.Error();
            int x = bounds.Left + (bounds.Right - bounds.Left) / 2 + entry.X, y = bounds.Bottom - 30 + entry.Y;
            if (x < bounds.Left || x >= bounds.Right || y < bounds.Top || y >= bounds.Bottom)
                throw new InvalidOperationException("O clique ficou fora da janela. Ajuste os deslocamentos.");
            return new Point(x, y);
        }
    }
}
