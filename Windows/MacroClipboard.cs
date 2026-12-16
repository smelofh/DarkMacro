using System;
using System.Diagnostics;
using System.IO;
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

        internal static async Task<Snapshot> Capture()
        {
            return await Retry(() => {
                uint initial = GetClipboardSequenceNumber();
                var source = Clipboard.GetDataObject();
                var saved = new DataObject();
                bool hasData = false;
                foreach (var format in source?.GetFormats(false) ?? [])
                {
                    var data = source!.GetData(format, false) ?? source.GetData(format, true);
                    if (data == null) continue;
                    saved.SetData(format, false, data);
                    hasData = true;
                }
                if (initial != GetClipboardSequenceNumber())
                    throw new ExternalException("A área de transferência mudou durante a leitura.");
                return new Snapshot(hasData ? saved : null, initial);
            });
        }

        internal sealed class Snapshot(DataObject? saved, uint initialSequence) : IAsyncDisposable
        {
            uint sequence = initialSequence;
            bool changed;
            long pastedAt;
            internal bool IsCurrent => sequence == GetClipboardSequenceNumber();

            internal void TakeOwnershipOfCopy(uint copySequence)
            {
                sequence = copySequence;
                changed = true;
            }

            internal Task<bool> WriteText(string text) => Retry(() => {
                if (!IsCurrent) return false;
                var data = new DataObject();
                data.SetText(text, TextDataFormat.UnicodeText);
                data.SetData("ExcludeClipboardContentFromMonitorProcessing", false, new MemoryStream(new byte[4]));
                Clipboard.SetDataObject(data, false, 0, 0);
                TakeOwnershipOfCopy(GetClipboardSequenceNumber());
                return true;
            });

            internal bool Paste()
            {
                if (!IsCurrent) return false;
                Native.Press(Keys.V, true);
                pastedAt = Stopwatch.GetTimestamp();
                return true;
            }

            public async ValueTask DisposeAsync()
            {
                if (!changed || !IsCurrent) return;
                if (pastedAt != 0)
                {
                    var remaining = TimeSpan.FromMilliseconds(200) - Stopwatch.GetElapsedTime(pastedAt);
                    if (remaining > TimeSpan.Zero) await Task.Delay(remaining);
                }
                await Retry(() => {
                    if (!IsCurrent) return false;
                    if (saved == null) Clipboard.Clear();
                    else Clipboard.SetDataObject(saved, true, 0, 0);
                    return true;
                });
            }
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
