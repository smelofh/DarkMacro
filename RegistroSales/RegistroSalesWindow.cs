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
        // escala UMA vez aqui no Form — os filhos (incluindo o painel)
        // herdam Inherit→Dpi; definir no painel escalaria duas vezes
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Icon = Icone();
        SeparateTaskbar.ParaRegistro(this); // botão próprio na barra de tarefas
        // MESMA barra de título da janela principal: moldura nativa escura
        // (Native.StyleTitleBar), altura/fonte/botões idênticos — minimizar e
        // fechar nativos. A chave "Sempre visível" foi para o rodapé do painel.
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = true;
        Native.StyleTitleBar(this);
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

        // painel compartilhado — mesmo estado da aba, nada se duplica.
        // A chave "Sempre visível" fica no rodapé do painel (statusBar),
        // à direita — a barra de título nativa não tem espaço para ela.
        var painel = new RegistroSalesPanel(state, naJanela: true);
        painel.Dock = DockStyle.Fill;
        Controls.Add(painel);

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

    /// <summary>Tamanho mínimo convertido pela DPI real do monitor —
    /// MinimumSize não participa do AutoScale, então sem isso uma janela
    /// estreita em 150% deixaria a toolbar e o painel direito sobrepostos.
    /// 780 lógicos cobrem a toolbar (~740) com folga.</summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        double escala = DeviceDpi / 96.0;
        MinimumSize = new Size((int)Math.Ceiling(780 * escala), (int)Math.Ceiling(520 * escala));
    }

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
