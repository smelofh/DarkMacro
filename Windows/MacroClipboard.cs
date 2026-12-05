using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal static class MacroClipboard
    {
        [DllImport("user32.dll")]
        internal static extern uint GetClipboardSequenceNumber();

        internal static Task<string> ReadText()
        {
            return Retry(Clipboard.GetText);
        }

        internal static Task WriteText(string text)
        {
            return Retry(() => {
                Clipboard.SetDataObject(text, true, 0, 0);
                return true;
            });
        }

        static async Task<T> Retry<T>(Func<T> operation)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { return operation(); }
                catch (ExternalException error)
                {
                    if (attempt == 19)
                        throw new InvalidOperationException("A área de transferência está indisponível. Tente a macro novamente.", error);
                }
                await Task.Delay(50);
            }
        }
    }
}
