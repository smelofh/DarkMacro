using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal sealed class KeyPicker : Form
    {
        readonly List<Button> choices = new List<Button>();
        Button initial;
        public string SelectedKey { get; private set; }
        public int SelectedModifiers { get; private set; }

        public KeyPicker(Shortcut draft, Shortcut original, Func<Keys, Shortcut> owner)
        {
            Text = "Escolher tecla";
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Font(9);
            BackColor = Theme.Card;
            ForeColor = Theme.Text;
            var legacy = original != null && original.Modifiers != 0;
            ClientSize = new Size(276, legacy ? 211 : 171);
            Theme.Label(this, "Escolher tecla", 14, 8, 246, 22, bold: true);
            for (int i = 0; i < 12; i++)
            {
                string value = "F" + (i + 1);
                AddChoice(value, value, 0, 14 + (i % 4) * 63, 36 + (i / 4) * 36, 59,
                    owner(Shortcut.ParseKey(value)) == null, draft.Key == value && draft.Modifiers == 0);
            }
            if (legacy) AddChoice(original.Caption, original.Key, original.Modifiers, 14, 145, 248, true,
                original.Binding == draft.Binding);
            Theme.Label(this, initial == null ? "Todas as teclas estão em uso." : "As teclas em uso ficam desativadas.",
                14, legacy ? 181 : 141, 248, 22, Theme.Muted);
            Shown += delegate { if (initial != null) initial.Focus(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var border = new Pen(Theme.Border))
                e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        void AddChoice(string label, string value, int modifiers, int x, int y, int width, bool enabled, bool active)
        {
            var button = Theme.Button(this, label, x, y, width, 31, () => {
                SelectedKey = value; SelectedModifiers = modifiers; Close();
            }, active);
            button.Enabled = enabled;
            choices.Add(button);
            if (enabled && (initial == null || active)) initial = button;
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            int delta;
            switch (keyData)
            {
                case Keys.Left: delta = -1; break;
                case Keys.Right: delta = 1; break;
                case Keys.Up: delta = -4; break;
                case Keys.Down: delta = 4; break;
                default: return base.ProcessDialogKey(keyData);
            }
            int current = choices.FindIndex(button => button.Focused);
            for (int i = current + delta; i >= 0 && i < choices.Count; i += delta)
                if (choices[i].Enabled) { choices[i].Focus(); break; }
            return true;
        }
    }

    internal sealed class PreviewWindow : Form
    {
        public PreviewWindow(Shortcut entry, string fromKey, Icon icon)
        {
            Text = "Prévia da mensagem";
            Icon = icon;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Font(9);
            BackColor = Theme.Card;
            ForeColor = Theme.Text;
            Theme.Label(this, String.IsNullOrWhiteSpace(entry.Name) ? "Nova mensagem" : entry.Name, 20, 12, 550, 34, size: 16, bold: true);
            Theme.Label(this, fromKey == null ? "Prévia do texto em edição" : "Macro detectada · " + fromKey, 20, 50, 550, 24, Theme.Muted);
            int y = 89;
            TextBox example = null;
            if (entry.Kind == "greeting")
            {
                Theme.Label(this, "Nome para simular", 20, y, 550, 22, Theme.Muted);
                example = Theme.Edit(this, "Nome para simular", 20, y + 24, 550, 42);
                example.Text = "Mariana";
                bool edited = false;
                example.TextChanged += delegate { edited = true; };
                Shown += async delegate
                {
                    try
                    {
                        var text = await MacroClipboard.ReadText();
                        if (!IsDisposed && !edited && !String.IsNullOrWhiteSpace(text)) example.Text = text;
                    }
                    catch (InvalidOperationException) { }
                };
                y += 80;
            }
            Theme.Label(this, "Resultado", 20, y, 550, 22, Theme.Muted);
            var output = Theme.Edit(this, "Resultado", 20, y + 24, 550, 146, true);
            output.ReadOnly = true;
            Action update = () => output.Text = entry.Expand(example == null ? "" : example.Text, DateTime.Now.Hour);
            if (example != null) example.TextChanged += delegate { update(); };
            update();
            CancelButton = Theme.Button(this, "Fechar", 462, y + 182, 108, 34, Close, true);
            ClientSize = new Size(590, y + 236);
            Shown += delegate { Native.DarkTitle(Handle); };
        }
    }
}
