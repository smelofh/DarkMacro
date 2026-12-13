using System.Windows.Forms;
using PainelAtalhos;

namespace RegistroSales;

/// <summary>Panel com buffer duplo — usado como viewport clipado das pills
/// para não "piscar" ao rolar/redesenhar.</summary>
internal sealed class BufferedPanel : Panel
{
    public BufferedPanel() { DoubleBuffered = true; }

    // WS_EX_COMPOSITED: os filhos (pills) são compostos fora da tela —
    // mover várias pills de uma vez não gera mais a faixa que "piscava"
    // em preto durante a rolagem
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x02000000; // WS_EX_COMPOSITED
            return cp;
        }
    }
}

/// <summary>
/// Faixa horizontal das sub-abas (pills). Regras:
/// - só pills INTEIRAS aparecem — pill parcial é escondida, nunca cortada;
/// - setas "‹ ›" ficam SEMPRE nos mesmos lugares (pontas) quando há scroll,
///   apenas habilitadas/desabilitadas conforme a posição — nunca somem;
/// - rolando até o fim, a última pill encosta na borda direita (scrollX =
///   conteúdo - viewport), sem espaço em branco;
/// - roda do mouse / setas rolam; a pill ativa fica sempre visível.
/// </summary>
internal sealed class PillStrip : Panel
{
    readonly BufferedPanel viewport;
    readonly Button leftArrow, rightArrow;
    int scrollX;
    int wheelAcc;
    const int ArrowZone = 26; // 18 da seta + 8 de respiro até a 1ª aba
    const int ArrowW = 18;
    const int PillGap = 8;    // espaço FIXO entre abas e entre abas e setas
    const int MinPillW = 78;  // largura mínima que define quantas abas cabem

    public PillStrip()
    {
        DoubleBuffered = true;
        BackColor = Theme.Canvas;
        viewport = new BufferedPanel { BackColor = Theme.Canvas, Margin = Padding.Empty };
        Controls.Add(viewport);
        leftArrow = Theme.Button(this, "‹", 0, 0, ArrowW, 30, () => ScrollStep(-1));
        rightArrow = Theme.Button(this, "›", 0, 0, ArrowW, 30, () => ScrollStep(1));
        viewport.ControlAdded += (_, _) => Arrange();
        viewport.ControlRemoved += (_, _) => Arrange();
        viewport.Resize += (_, _) => Arrange();
        Resize += (_, _) => Arrange();
    }

    /// <summary>Controles das pills — filhos do viewport clipado.</summary>
    public Control.ControlCollection Items => viewport.Controls;

    /// <summary>Posição atual do scroll — preservada entre rebuilds de pills.</summary>
    public int GetScroll() => scrollX;

    public void SetScroll(int value)
    {
        scrollX = Snap(value);
        Arrange();
    }

    // larguras/inícios das pills na ordem — mede TODOS os controles do
    // viewport (mesmo os momentaneamente fora da vista, que usam Visible=false)
    List<(Control C, int Start, int End)> Medir()
    {
        var lista = new List<(Control, int, int)>();
        int x = 0;
        foreach (Control c in viewport.Controls)
        {
            lista.Add((c, x, x + c.Width));
            x += c.Width + PillGap;
        }
        return lista;
    }

    /// <summary>Quantas abas de largura uniforme cabem entre as setas —
    /// k·w + (k−1)·8 ≤ zoneW com w ≥ MinPillW.</summary>
    int Capacity()
    {
        int zoneW = Math.Max(40, Width - 2 * ArrowZone);
        return Math.Max(1, (zoneW + PillGap) / (MinPillW + PillGap));
    }

    /// <summary>Margem extra (metade da folga de pixels) aplicada nas duas
    /// pontas — a faixa é preenchida pelas ABAS, não por espaços maiores.</summary>
    int ScrollEdgePad()
    {
        int zoneW = Math.Max(40, Width - 2 * ArrowZone);
        int k = Capacity();
        int w = (zoneW - PillGap * (k - 1)) / k;
        return Math.Max(0, (zoneW - (k * w + PillGap * (k - 1))) / 2);
    }

    bool Scrollable() => viewport.Controls.Count > Capacity();

    // largura efetiva do viewport para o cálculo de scroll (desconta a
    // margem simétrica das pontas)
    int ViewW()
    {
        if (!Scrollable()) return Width;
        int zoneW = Math.Max(40, Width - 2 * ArrowZone);
        return Math.Max(40, zoneW - 2 * ScrollEdgePad());
    }

    int MaxScroll() => Math.Max(0, Medir() is { Count: > 0 } p ? p[^1].End - ViewW() : 0);

    // posições "limpas" de scroll: início de pill, fim de pill alinhado à
    // borda direita do viewport, 0 e o fim (última pill encostada à direita)
    List<int> Candidates(int viewW, int maxScroll)
    {
        var s = new SortedSet<int> { 0, maxScroll };
        foreach (var (_, ini, fim) in Medir())
        {
            s.Add(Math.Clamp(ini, 0, maxScroll));
            s.Add(Math.Clamp(fim - viewW, 0, maxScroll));
        }
        return s.ToList();
    }

    int Snap(int value)
    {
        int viewW = ViewW(), maxScroll = MaxScroll();
        if (maxScroll <= 0) return 0;
        int melhor = 0, melhorDist = int.MaxValue;
        foreach (int c in Candidates(viewW, maxScroll))
        {
            int d = Math.Abs(c - value);
            if (d < melhorDist) { melhorDist = d; melhor = c; }
        }
        return melhor;
    }

    void ScrollStep(int dir)
    {
        int viewW = ViewW(), maxScroll = MaxScroll();
        if (maxScroll <= 0) return;
        var cands = Candidates(viewW, maxScroll);
        if (dir > 0)
        {
            int next = -1;
            foreach (int c in cands) if (c > scrollX + 0.5) { next = c; break; }
            scrollX = next >= 0 ? next : maxScroll;
        }
        else
        {
            int prev = 0;
            foreach (int c in cands) if (c < scrollX - 0.5) prev = c;
            scrollX = prev;
        }
        Arrange();
    }

    void Arrange()
    {
        int n = viewport.Controls.Count;
        int zoneW = Math.Max(40, Width - 2 * ArrowZone);
        bool scrollable = Scrollable();
        int viewPx = scrollable ? zoneW : Width;   // largura real do viewport
        int y = Math.Max(0, (Height - 30) / 2);

        // Largura das abas: SEMPRE iguais entre si e constante em qualquer
        // posição do scroll — a folga da faixa vira largura de aba, nunca
        // espaço. Com scroll, w é calculado para caber exatamente k abas;
        // sem scroll, 3+ abas repartem a faixa (1–2 ficam à esquerda).
        int edgePad = 0;
        if (scrollable)
        {
            int k = Capacity();
            int w = (zoneW - PillGap * (k - 1)) / k;
            edgePad = ScrollEdgePad();
            for (int i = 0; i < n; i++)
                if (viewport.Controls[i].Width != w) viewport.Controls[i].Width = w;
        }
        else if (n > 2)
        {
            int w = (Width - PillGap * (n - 1)) / n;
            edgePad = Math.Max(0, (Width - (n * w + PillGap * (n - 1))) / 2);
            for (int i = 0; i < n; i++)
                if (viewport.Controls[i].Width != w) viewport.Controls[i].Width = w;
        }

        var pills = Medir();
        int contentEnd = pills.Count > 0 ? pills[^1].End : 0;
        int viewEff = scrollable ? Math.Max(40, viewPx - 2 * edgePad) : viewPx;
        int maxScroll = Math.Max(0, contentEnd - viewEff);
        scrollX = Math.Clamp(Snap(scrollX), 0, maxScroll);

        foreach (var (c, ini, _) in pills)
        {
            // px = posição natural - scroll + margem simétrica das pontas
            int px = ini - scrollX + edgePad;
            // pill só aparece se couber INTEIRA no viewport — as parciais
            // nas bordas ficam invisíveis (o viewport também as clipa)
            bool inteira = px >= 0 && px + c.Width <= viewPx;
            c.Visible = inteira;
            c.SetBounds(px, y, c.Width, 30);
        }
        viewport.SetBounds(scrollable ? ArrowZone : 0, 0, viewPx, Height);

        // setas: sempre no mesmo lugar quando há scroll; só habilitam/desabilitam
        leftArrow.Visible = rightArrow.Visible = scrollable;
        leftArrow.Enabled = scrollX > 0.5;
        rightArrow.Enabled = scrollX < maxScroll - 0.5;
        int ay = Math.Max(0, (Height - 30) / 2);
        leftArrow.SetBounds(0, ay, ArrowW, 30);
        rightArrow.SetBounds(Width - ArrowW, ay, ArrowW, 30);
        Invalidate();
    }

    /// <summary>Reposiciona as pills com as larguras atuais — chamar depois
    /// de mudar Width/texto das pills para não sobrepor nem deixar buracos.</summary>
    public void Reflow() => Arrange();

    /// <summary>Rola até a pill de índice ficar 100% visível (aba ativa).</summary>
    public void ScrollToIndex(int index)
    {
        var pills = Medir();
        int viewW = ViewW(), maxScroll = MaxScroll();
        if (index < 0 || index >= pills.Count || maxScroll <= 0) return;
        var alvo = pills[index];
        if (alvo.Start >= scrollX && alvo.End <= scrollX + viewW) return; // já visível
        if (alvo.Start < scrollX) { scrollX = alvo.Start; Arrange(); return; }
        // revelar pela direita: maior posição limpa que mostre o alvo inteiro
        // sem passar do início dele (senão a pill sairia pela esquerda)
        var cands = Candidates(viewW, maxScroll)
            .Where(c => c <= alvo.Start && c + viewW >= alvo.End).ToList();
        scrollX = cands.Count > 0 ? cands.Max() : Math.Min(alvo.Start, maxScroll);
        Arrange();
    }

    /// <summary>Rola até a última pill encostar na borda direita.</summary>
    public void MostrarFinal()
    {
        scrollX = MaxScroll();
        Arrange();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        // acumula deltas pequenos (trackpad) e anda uma posição por "clique" de roda
        wheelAcc += e.Delta;
        while (wheelAcc >= 120) { wheelAcc -= 120; ScrollStep(1); }
        while (wheelAcc <= -120) { wheelAcc += 120; ScrollStep(-1); }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        // WM_MOUSEHWHEEL (0x020E): rolagem horizontal de trackpad/mouse
        if (m.Msg == 0x020E)
        {
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            if (delta != 0) ScrollStep(Math.Sign(delta));
        }
    }

    // sem barra de rolagem visível: rolagem só pela roda do mouse / setas
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
    }
}
