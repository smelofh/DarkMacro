using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PainelAtalhos;

/// <summary>
/// Dá à janela um AppUserModelID próprio via IPropertyStore da janela
/// (SHGetPropertyStoreForWindow + System.AppUserModel.ID — o jeito
/// documentado; SetProp NÃO funciona no Win10/11).
/// Janelas com IDs diferentes viram botões SEPARADOS na barra de tarefas,
/// mesmo sendo do mesmo processo.
/// </summary>
internal static class SeparateTaskbar
{
    static readonly Guid IidPropertyStore = new("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
    // PKEY_System_AppUserModel_ID = {9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3}, pid 5
    static readonly PropertyKey KeyAppId = new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);
    const ushort VT_LPWSTR = 31;
    const ushort VT_EMPTY = 0;

    /// <summary>Janela de nota: todas as notas agrupam num botão próprio.</summary>
    public static void ParaNota(Form form) => Aplicar(form, "DarkMacro.Nota");

    /// <summary>Janela destacada do Registro Sales: botão próprio na barra de tarefas.</summary>
    public static void ParaRegistro(Form form) => Aplicar(form, "DarkMacro.RegistroSales");

    static void Aplicar(Form form, string id)
    {
        // o handle pode ainda não existir — aplica quando for criado
        form.HandleCreated += (_, _) => Definir(form.Handle, id);
    }

    static void Definir(IntPtr hwnd, string? id)
    {
        try
        {
            var iid = IidPropertyStore;
            if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var ppv) != 0) return;
            var store = (IPropertyStore)Marshal.GetTypedObjectForIUnknown(ppv, typeof(IPropertyStore));
            Marshal.Release(ppv);
            var pv = new PROPVARIANT { vt = id == null ? VT_EMPTY : VT_LPWSTR };
            IntPtr texto = IntPtr.Zero;
            if (id != null) { texto = Marshal.StringToHGlobalUni(id); pv.pointer = texto; }
            var key = KeyAppId;
            store.SetValue(ref key, ref pv);
            if (texto != IntPtr.Zero) Marshal.FreeHGlobal(texto);
            Marshal.ReleaseComObject(store);
        }
        catch { /* agrupamento é cosmético — nunca pode quebrar a janela */ }
    }

    [DllImport("shell32.dll")]
    static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid riid, out IntPtr ppv);

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey
    {
        public Guid fmtid;
        public uint pid;
        public PropertyKey(Guid fmtid, uint pid) { this.fmtid = fmtid; this.pid = pid; }
    }

    // PROPVARIANT x64: vt(2) + reserved(6) + union(8) = 16 bytes
    [StructLayout(LayoutKind.Sequential)]
    struct PROPVARIANT
    {
        public ushort vt;
        public ushort wReserved1, wReserved2, wReserved3;
        public IntPtr pointer;
    }

    [ComImport]
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        void GetCount(out uint pdwCount);
        void GetAt(uint iProp, out PropertyKey pkey);
        void GetValue(ref PropertyKey key, out PROPVARIANT pv);
        void SetValue(ref PropertyKey key, ref PROPVARIANT pv);
        void Commit();
    }
}
