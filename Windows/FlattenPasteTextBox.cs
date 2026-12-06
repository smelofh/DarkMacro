using System.Windows.Forms;

namespace PainelAtalhos
{
    internal sealed class FlattenPasteTextBox : TextBox
    {
        const int WmPaste = 0x0302;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmPaste)
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        string text = Clipboard.GetText()
                            .Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
                        SelectedText = text;
                        return;
                    }
                }
                catch { }
            }
            base.WndProc(ref m);
        }
    }
}
