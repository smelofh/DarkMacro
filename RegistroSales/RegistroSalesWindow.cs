using System.Windows.Forms;
using System.Drawing.Drawing2D;
using PainelAtalhos;

namespace RegistroSales;

/// <summary>
/// Janela destacada do Registro Sales: SEM Owner (minimizar o programa
/// principal não minimiza ela), ícone próprio e checkbox "Sempre visível".
/// Hospeda um RegistroSalesPanel que compartilha o MESMO estado da aba.
/// </summary>
internal sealed class RegistroSalesWindow : Form
{
    static Icon? icone;
    readonly RegistroSalesState state;
    readonly RegistroStorage storage;

    public RegistroSalesWindow(RegistroSalesState state)
    {
        this.state = state;
        storage = state.Storage ??= new RegistroStorage();

        Text = "Registro Sales";
        Icon = Icone();
        SeparateTaskbar.ParaRegistro(this); // botão próprio na barra de tarefas
        FormBorderStyle = FormBorderStyle.None; // barra de título própria — 100% no tema
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = true;
        KeyPreview = false;
        BackColor = Theme.Canvas;
        Padding = Padding.Empty;

        // restaura tamanho/posição salvos, se ainda couberem na tela
        if (state.WindowBoundsValid())
            Bounds = new Rectangle(state.WindowX, state.WindowY, state.WindowW, state.WindowH);
        else
        {
            Size = new Size(920, 640);
            CenterToScreen();
        }
        TopMost = state.AlwaysOnTop;

        // barra de título própria: ícone + nome + switch + minimizar/fechar
        var topo = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Theme.Sidebar, Padding = Padding.Empty };
        var iconPic = new PictureBox
        {
            Bounds = new Rectangle(26, 8, 24, 24), SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.Transparent, Image = Icone().ToBitmap()
        };
        var titulo = Theme.Label(topo, "Registro Sales", 58, 0, 280, 40, Theme.Text, 12, true);
        topo.Controls.Add(iconPic);
        topo.Controls.Add(titulo);

        // lado direito da barra: "Sempre visível" + botões de janela,
        // alinhados à direita com margem uniforme (mesmo grid dos botões do painel)
        // (BackColor=Sidebar, não Transparent: ThemeButton pinta com a cor do pai)
        var direita = new Panel { Dock = DockStyle.Right, Width = 290, BackColor = Theme.Sidebar };
        var switchSempre = new MacroSwitch("Sempre visível") { Bounds = new Rectangle(0, 8, 39, 24) };
        Theme.Label(direita, "Sempre visível", 45, 0, 140, 40, Theme.Muted, 9);
        switchSempre.SetActive(state.AlwaysOnTop);
        switchSempre.Click += (_, _) =>
        {
            state.AlwaysOnTop = !state.AlwaysOnTop;
            switchSempre.SetActive(state.AlwaysOnTop);
            TopMost = state.AlwaysOnTop;
            storage.PedirSalvamento();
        };
        direita.Controls.Add(switchSempre);
        Theme.Button(direita, "–", 188, 8, 34, 24, () => WindowState = FormWindowState.Minimized);
        Theme.Button(direita, "✕", 230, 8, 34, 24, Close);
        topo.Controls.Add(direita);

        // arrastar a barra move a janela (áreas vazias e o título/ícone)
        void Arrastar(Control c) => c.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero); // WM_NCLBUTTONDOWN/HTCAPTION
            }
        };
        Arrastar(topo); Arrastar(iconPic); Arrastar(titulo);
        // painel compartilhado — mesmo estado da aba, nada se duplica.
        // Dock: o ÚLTIMO adicionado posiciona primeiro — topo por último
        // para a barra ficar no topo e o painel preencher o resto.
        var painel = new RegistroSalesPanel(state, naJanela: true);
        painel.Dock = DockStyle.Fill;
        Controls.Add(painel);
        Controls.Add(topo);
        painel.BringToFront();

        // lembra a posição para a próxima abertura
        Move += (_, _) => SalvarBounds();
        ResizeEnd += (_, _) => SalvarBounds();

        // fechar a janela devolve o conteúdo à aba
        FormClosed += (_, _) =>
        {
            if (state.Detached)
            {
                state.Detached = false;
                state.Notify();
            }
            SalvarBounds();
            storage.PedirSalvamento();
        };
    }

    void SalvarBounds()
    {
        if (WindowState == FormWindowState.Normal)
        {
            state.WindowX = Left; state.WindowY = Top;
            state.WindowW = Width; state.WindowH = Height;
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ReleaseCapture();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    /// <summary>Ícone vetorial desenhado por código — sem arquivo .ico.</summary>
    static Icon Icone()
    {
        if (icone != null) return icone;
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            // quadrado arredondado roxo com "RS" branco
            Theme.Rounded(g, new Rectangle(1, 1, 30, 30), 8, Theme.Accent, Theme.Accent);
            TextRenderer.DrawText(g, "RS", Theme.Font(13, true), new Rectangle(0, 0, 32, 32),
                Theme.Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        IntPtr h = bmp.GetHicon();
        icone = Icon.FromHandle(h);
        return icone;
    }
}
