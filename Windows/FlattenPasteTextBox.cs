using System.Windows.Forms;

namespace PainelAtalhos
{
    internal sealed class FlattenPasteTextBox : TextBox
    {
        const int WmPaste = 0x0302;
        internal event System.Action? TextPasted;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmPaste)
            {
                string? text = null;
                try
                {
                    if (Clipboard.ContainsText())
                        text = Clipboard.GetText()
                            .Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
                }
                catch (System.Runtime.InteropServices.ExternalException) { }
                if (text != null)
                {
                    if (!ReadOnly && Enabled)
                    {
                        SelectedText = text;
                        TextPasted?.Invoke();
                    }
                    return;
                }
            }
            base.WndProc(ref m);
        }
    }
}
