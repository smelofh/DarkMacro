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
            using (var dialog = new Form {
                Text = "DarkMacro · Atualizações", StartPosition = FormStartPosition.CenterParent,
                ClientSize = new Size(450, 208), FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, BackColor = Theme.Canvas
            })
            {
                Theme.Label(dialog, heading, 24, 18, 402, 36, size: 15, bold: true);
                Theme.Label(dialog, message, 24, 56, 402, 91, Theme.Muted);
                dialog.CancelButton = Theme.Button(dialog, confirm ? "Agora não" : "Fechar",
                    confirm ? 190 : 306, 156, 120, 36, () => dialog.DialogResult = DialogResult.Cancel, !confirm);
                if (confirm)
                    Theme.Button(dialog, "Atualizar", 316, 156, 110, 36, () => dialog.DialogResult = DialogResult.Yes, true);
                dialog.Shown += delegate { Native.DarkTitle(dialog.Handle); ((Control)dialog.CancelButton).Focus(); };
                return dialog.ShowDialog(owner) == DialogResult.Yes;
            }
        }

        public static DialogResult ConfirmEdits(Form owner)
        {
            using (var dialog = new Form {
                Text = "DarkMacro", StartPosition = FormStartPosition.CenterParent,
                ClientSize = new Size(440, 209), FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, BackColor = Theme.Canvas
            })
            {
                Theme.Label(dialog, "Alterações não salvas", 26, 20, 388, 36, size: 14, bold: true);
                Theme.Label(dialog, "Deseja salvar antes de continuar?", 26, 65, 388, 31, Theme.Muted);
                dialog.CancelButton = Theme.Button(dialog, "Cancelar", 68, 155, 108, 36, () => dialog.DialogResult = DialogResult.Cancel);
                Theme.Button(dialog, "Descartar", 184, 155, 108, 36, () => dialog.DialogResult = DialogResult.No);
                dialog.AcceptButton = Theme.Button(dialog, "Salvar", 300, 155, 108, 36, () => dialog.DialogResult = DialogResult.Yes, true);
                dialog.Shown += delegate { Native.DarkTitle(dialog.Handle); };
                return dialog.ShowDialog(owner);
            }
        }
    }
    internal sealed class PreviewWindow : Form
    {
        public PreviewWindow(Shortcut entry, string fromKey, Icon icon, string attendant)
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
            var output = Theme.Edit(this, "Resultado", 20, y + 24, 550, 146, true);
            output.ReadOnly = true;
            Action update = () => output.Text = entry.Expand(example == null ? "" : example.Text, DateTime.Now.Hour, attendant);
            if (example != null) example.TextChanged += delegate { update(); };
            update();
            CancelButton = Theme.Button(this, "Fechar", 462, y + 182, 108, 34, Close, true);
            ClientSize = new Size(590, y + 236);
            Shown += delegate { Native.DarkTitle(Handle); };
        }
    }
}
