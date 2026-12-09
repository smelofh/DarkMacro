using System.Drawing;
using System.IO;
using ScintillaNET;

namespace PainelAtalhos;

internal sealed class ColorMessageEditor : Scintilla
{
    internal static ColorMessageEditor Create(string name = "Mensagem", bool singleLine = false, int maxLength = 0)
    {
        // In a single-file build the .NET host extracts the RID-specific native libraries.
        var paths = AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string;
        foreach (var directory in paths?.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries) ?? [])
        {
            if (!File.Exists(Path.Combine(directory, "Scintilla.dll")) ||
                !File.Exists(Path.Combine(directory, "Lexilla.dll"))) continue;
            ScintillaNativeLibrary.SatelliteDirectory = directory;
            break;
        }
        return new ColorMessageEditor(name, singleLine, maxLength);
    }

    readonly bool singleLine;
    internal event Action? TextPasted;

    ColorMessageEditor(string name, bool singleLine, int maxLength)
    {
        this.singleLine = singleLine;
        AccessibleName = name;
        AccessibleRole = AccessibleRole.Text;
        Dock = DockStyle.Fill;
        BorderStyle = ScintillaNET.BorderStyle.None;
        Technology = Technology.DirectWrite;
        WrapMode = singleLine ? WrapMode.None : WrapMode.Word;
        HScrollBar = false;
        VScrollBar = false;
        Padding = singleLine ? Padding.Empty : new Padding(3, 0, 4, 0);
        for (int index = 0; index < Margins.Count; index++) Margins[index].Width = 0;
        var style = Styles[Style.Default];
        style.Font = singleLine ? "Segoe UI" : "Segoe UI Emoji";
        style.SizeF = singleLine ? 9 : 9.75f;
        style.ForeColor = Theme.Text;
        style.BackColor = Theme.Field;
        StyleClearAll();
        CaretForeColor = Theme.Text;
        SelectionBackColor = Theme.TextSelection;
        ClearCmdKey(Keys.Tab);
        ClearCmdKey(Keys.Shift | Keys.Tab);
        if (singleLine)
        {
            ClearCmdKey(Keys.Enter);
            InsertCheck += (_, e) => {
                string text = Flatten(e.Text);
                if (maxLength > 0 && text.Length > Math.Max(0, maxLength - TextLength))
                {
                    int length = Math.Max(0, maxLength - TextLength);
                    if (length > 0 && char.IsHighSurrogate(text[length - 1])) length--;
                    text = text[..length];
                }
                if (text != e.Text) e.Text = text;
            };
            UsePopup(false);
            var menu = new ContextMenuStrip();
            menu.Items.Add("Recortar", null, (_, _) => Cut());
            menu.Items.Add("Copiar", null, (_, _) => Copy());
            menu.Items.Add("Colar", null, (_, _) => PasteSingleLine());
            menu.Items.Add("Selecionar tudo", null, (_, _) => SelectAll());
            ContextMenuStrip = menu;
        }
    }

    protected override void OnLeave(EventArgs e)
    {
        if (SelectionStart != SelectionEnd) SetEmptySelection(CurrentPosition);
        base.OnLeave(e);
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) != Keys.Tab &&
        (singleLine && (keyData & Keys.KeyCode) == Keys.Enter || base.IsInputKey(keyData));

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (singleLine && (keyData == (Keys.Control | Keys.V) || keyData == (Keys.Shift | Keys.Insert)))
        {
            PasteSingleLine();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void WndProc(ref Message message)
    {
        if (singleLine && message.Msg == 0x0302) PasteSingleLine();
        else base.WndProc(ref message);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && singleLine) ContextMenuStrip?.Dispose();
        base.Dispose(disposing);
    }

    void PasteSingleLine()
    {
        if (ReadOnly || !Enabled) return;
        string text;
        try { text = Clipboard.GetText(); }
        catch (System.Runtime.InteropServices.ExternalException) { return; }
        if (text.Length == 0) return;
        ReplaceSelection(Flatten(text));
        TextPasted?.Invoke();
    }

    static string Flatten(string text) => text.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
}
