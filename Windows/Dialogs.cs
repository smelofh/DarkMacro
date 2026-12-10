using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal static class Dialogs
    {
        public static bool UpdateNotice(Form owner, string heading, string message, bool confirm = false)
        {
            return Notice(owner, heading, message, confirm ? "Atualizar" : null);
        }

        public static bool Notice(Form? owner, string heading, string message, string? action = null)
        {
            using var dialog = new PopupWindow("DarkMacro", new Size(470, 210));
            if (owner == null) dialog.StartPosition = FormStartPosition.CenterScreen;
            dialog.Header(action == "Atualizar" ? "\uE895" : "\uE946", heading);
            var content = Theme.Add(dialog, new Panel { AutoScroll = true }, 24, 72, 422, 65);
            var body = Theme.Label(content, message, 0, 0, 400, 20, Theme.Muted, 10);
            body.MaximumSize = new Size(400, 0);
            body.AutoSize = true;
            var footer = dialog.Footer(148);
            dialog.CancelButton = Theme.Button(footer, action != null ? "Cancelar" : "Fechar",
                action != null ? 202 : 328, 13, 120, 36, () => dialog.DialogResult = DialogResult.Cancel, action == null);
            if (action != null)
                Theme.Button(footer, action, 332, 13, 116, 36, () => dialog.DialogResult = DialogResult.Yes, true);
            dialog.Shown += delegate { ((Control)dialog.CancelButton).Focus(); };
            return dialog.ShowDialog(owner) == DialogResult.Yes;
        }

        public static DialogResult ConfirmEdits(Form owner)
        {
            using var dialog = new PopupWindow("DarkMacro", new Size(458, 194));
            dialog.Header("\uE74E", "Salvar alterações?");
            Theme.Label(dialog, "Você editou esta macro. Deseja salvar antes de continuar?", 24, 68, 410, 48, Theme.Muted, 10);
            var footer = dialog.Footer(132);
            dialog.CancelButton = Theme.Button(footer, "Cancelar", 22, 13, 104, 36, () => dialog.DialogResult = DialogResult.Cancel);
            Theme.Button(footer, "Descartar", 210, 13, 104, 36, () => dialog.DialogResult = DialogResult.No);
            dialog.AcceptButton = Theme.Button(footer, "Salvar", 324, 13, 112, 36, () => dialog.DialogResult = DialogResult.Yes, true);
            return dialog.ShowDialog(owner);
        }

        internal static Native.DestinationWindow? SelectDestination(Form owner, List<Native.DestinationWindow> windows)
        {
            using var dialog = new PopupWindow("DarkMacro", new Size(600, 330));
            dialog.Header("\uE737", "Escolher janela de destino");
            var list = Theme.Add(dialog, new ListBox {
                AccessibleName = "Janelas correspondentes", BackColor = Theme.Field,
                ForeColor = Theme.Text, IntegralHeight = false
            }, 22, 76, 556, 176);
            foreach (var window in windows) list.Items.Add(window);
            var footer = dialog.Footer(264);
            var choose = Theme.Button(footer, "Selecionar", 458, 13, 120, 40,
                () => dialog.DialogResult = DialogResult.OK, true);
            choose.Enabled = false;
            list.SelectedIndexChanged += (_, _) => choose.Enabled = list.SelectedIndex >= 0;
            dialog.AcceptButton = choose;
            dialog.CancelButton = Theme.Button(footer, "Cancelar", 326, 13, 120, 40,
                () => dialog.DialogResult = DialogResult.Cancel);

            return dialog.ShowDialog(owner) == DialogResult.OK && list.SelectedItem is Native.DestinationWindow destination
                ? destination : null;
        }
    }
    internal sealed class PreviewWindow : PopupWindow
    {
        public PreviewWindow(Shortcut entry, string? fromKey, Icon? icon, string attendant, Func<int> currentHour, bool firstNameOnly)
            : base("Prévia da mensagem", new Size(590, 360))
        {
            Icon = icon;
            Header("\uE8A7", String.IsNullOrWhiteSpace(entry.Name) ? "Nova mensagem" : entry.Name);
            Theme.Label(this, fromKey == null ? "Prévia do texto em edição" : "Macro detectada · " + fromKey, 24, 64, 550, 24, Theme.Muted);
            int y = 98;
            ColorMessageEditor? example = null;
            if (entry.UsesName)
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
            var output = ColorMessageEditor.Create("Resultado");
            output.Dock = DockStyle.None;
            output.Bounds = new Rectangle(20, y + 24, 550, 146);
            this.Controls.Add(output);
            Action update = () => {
                output.ReadOnly = false;
                output.Text = entry.Expand(example == null ? "" : example.Text, currentHour(), attendant, firstNameOnly);
                output.ReadOnly = true;
            };
            if (example != null) example.TextChanged += delegate { update(); };
            update();
            ClientSize = new Size(590, y + 246);
            var footer = Footer(y + 182);
            CancelButton = Theme.Button(footer, "Fechar", 460, 14, 108, 36, Close, true);
        }
    }
}
