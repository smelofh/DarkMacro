using System.Windows.Forms;
using PainelAtalhos;

namespace RegistroSales;

/// <summary>
/// Botão de sub-aba em formato "pill" (bordas totalmente arredondadas),
/// no mesmo estilo visual do ThemeButton mas circular.
/// Suporta um "×" à direita (descarta ESTE atendimento, com confirmação no
/// painel) e um pontinho colorido à esquerda (copiado / incompleto).
/// </summary>
internal class SubTabButton : Button
{
    bool selected, hovered, hoverClose, closeDown, keyboardFocus;

    /// <summary>Mostra a área de "×" para descartar esta sub-aba.</summary>
    public bool ShowClose;

    /// <summary>Cor do pontinho de estado; Color.Empty esconde.</summary>
    public Color DotColor = Color.Empty;

    /// <summary>Disparado quando o usuário clica na área do "×".</summary>
    public event Action? CloseRequested;

    /// <summary>Retângulo do "×" — faixa de 20px na borda direita, usado no hit-test.</summary>
    Rectangle CloseRect => new Rectangle(Width - 20, 0, 20, Height);

    public void MarkSelected(bool value)
    {
        selected = value;
        Invalidate();
    }

    public SubTabButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseMnemonic = false;
        Cursor = Cursors.Hand;
        Font = Theme.Font(9);
        ForeColor = Theme.Text;
        BackColor = Theme.Canvas;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; hoverClose = false; Invalidate(); }
    // anel de foco só para navegação por teclado — clique de mouse também
    // foca o botão e a borda roxa ficava "grudada" depois do clique
    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        keyboardFocus = Control.MouseButtons == MouseButtons.None;
        Invalidate();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        keyboardFocus = false;
        Invalidate();
    }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); keyboardFocus = false; Invalidate(); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool zona = ShowClose && CloseRect.Contains(e.Location);
        if (zona != hoverClose) { hoverClose = zona; Invalidate(); }
    }

    // Intercepta o botão do mouse dentro da área do "×": engole o clique para
    // o Button não disparar Click (que selecionaria a aba) e avisa o painel.
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0201) // WM_LBUTTONDOWN
            closeDown = ShowClose && CloseRect.Contains(PointToClient(Cursor.Position));
        else if (m.Msg == 0x0202) // WM_LBUTTONUP
        {
            bool fechar = closeDown && ShowClose && CloseRect.Contains(PointToClient(Cursor.Position));
            closeDown = false;
            if (fechar) { CloseRequested?.Invoke(); return; }
        }
        else if (m.Msg == 0x0200 || m.Msg == 0x020A) // WM_MOUSEMOVE / WM_MOUSELEAVE
            closeDown = false;
        base.WndProc(ref m);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var back = Parent?.BackColor ?? Theme.Canvas;
        e.Graphics.Clear(back);
        var fill = !Enabled ? back : selected ? Theme.Selected : hovered ? Theme.Badge : back;
        // foco só aparece na navegação por teclado (clique não acende a borda)
        var border = !Enabled ? Theme.Border : selected || Focused && keyboardFocus ? Theme.Accent : Theme.Border;
        // pill: raio = metade da altura → pontas totalmente circulares
        Theme.Rounded(e.Graphics, ClientRectangle, Height / 2, fill, border);

        // texto: recua à esquerda se há ponto, à direita se há "×"
        var textBounds = ClientRectangle;
        if (DotColor.A != 0)
        {
            int cy = Height / 2, d = 7;
            using var dot = new SolidBrush(DotColor);
            e.Graphics.FillEllipse(dot, 8, cy - d / 2, d, d);
            textBounds.X += 14;
            textBounds.Width -= 14;
        }
        if (ShowClose)
        {
            textBounds.Width -= 20;
            // "×" de 8×8 px lógicos, traço de 1,25, centrado na zona direita —
            // cinza em repouso, vermelho só no hover. Linhas suavizadas (o
            // glifo da fonte variava de cor por ClearType)
            float esc = DeviceDpi / 96f;
            float size = 8f * esc, half = size / 2f;
            float cx = Width - 10f, cy = Height / 2f; // centro da zona do "×"
            using var pen = new Pen(hoverClose ? Theme.Error : Theme.Muted, 1.25f * esc)
            {
                StartCap = System.Drawing.Drawing2D.LineCap.Round,
                EndCap = System.Drawing.Drawing2D.LineCap.Round
            };
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.DrawLine(pen, cx - half, cy - half, cx + half, cy + half);
            e.Graphics.DrawLine(pen, cx + half, cy - half, cx - half, cy + half);
        }
        TextRenderer.DrawText(e.Graphics, Text, Font, textBounds,
            Enabled ? Theme.Text : Theme.Muted,
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }
}
