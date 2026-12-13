using System.Windows.Forms;
using PainelAtalhos;

namespace RegistroSales;

/// <summary>
/// Editor de UM atendimento: os 4 campos empilhados, usando o mesmo
/// campo arredondado do app (EditFrame + ColorMessageEditor).
/// Escreve direto no objeto Atendimento compartilhado.
/// </summary>
internal sealed class AtendimentoEditor : UserControl
{
    public readonly Atendimento Item;
    public readonly ColorMessageEditor CasoBox, NomeBox, MotivoBox, AcaoBox;

    /// <summary>Disparado a cada tecla — o painel salva e atualiza títulos.</summary>
    public event Action? Edited;
    bool carregando;

    public AtendimentoEditor(Atendimento item)
    {
        Item = item;
        BackColor = Theme.Card; // o editor mora dentro do cartão do painel
        Padding = new Padding(12, 10, 12, 10);

        // grade de 8px: pedido e nome lado a lado; motivo abaixo; ação no resto
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // 0 rótulos pedido + nome
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); // 1 campos pedido + nome
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // 2 rótulo motivo
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); // 3 campo motivo
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // 4 rótulo ação
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // 5 campo ação (resto)
        Controls.Add(grid);

        CasoBox = Adicionar(grid, 0, 0, 1, "N° do pedido", true);
        NomeBox = Adicionar(grid, 1, 0, 1, "Nome do entregador", true);
        MotivoBox = Adicionar(grid, 0, 2, 2, "Motivo do contato", true);
        AcaoBox = Adicionar(grid, 0, 4, 2, "Ação tomada", false);

        carregando = true;
        CasoBox.Text = Item.Caso; NomeBox.Text = Item.Entregador;
        MotivoBox.Text = Item.Motivo; AcaoBox.Text = Item.Acao;
        carregando = false;

        CasoBox.TextChanged += (_, _) => Tocou(() => Item.Caso = CasoBox.Text);
        NomeBox.TextChanged += (_, _) => Tocou(() => Item.Entregador = NomeBox.Text);
        MotivoBox.TextChanged += (_, _) => Tocou(() => Item.Motivo = MotivoBox.Text);
        AcaoBox.TextChanged += (_, _) => Tocou(() => Item.Acao = AcaoBox.Text);
    }

    ColorMessageEditor Adicionar(TableLayoutPanel grid, int col, int row, int span, string rotulo, bool umaLinha)
    {
        // coluna da esquerda ganha margem direita = vão entre as duas colunas
        var gap = col == 0 && span == 1 ? 10 : 0;
        var label = new Label
        {
            Text = rotulo, ForeColor = Theme.Muted, BackColor = Color.Transparent,
            Font = Theme.Font(9), Dock = DockStyle.Fill, UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 0, gap, 3)
        };
        grid.Controls.Add(label, col, row);
        if (span > 1) grid.SetColumnSpan(label, span);

        // moldura arredondada igual aos campos do app (borda accent no foco)
        var frame = new EditFrame
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, gap, umaLinha ? 8 : 12)
        };
        var editor = ColorMessageEditor.Create(rotulo, singleLine: umaLinha);
        frame.Controls.Add(editor);
        editor.Dock = DockStyle.Fill;
        // a moldura precisa repintar quando o foco entra/sai do campo,
        // senão a borda roxa fica presa no primeiro campo (mesmo padrão do Theme.Edit)
        editor.Enter += (_, _) => frame.Invalidate();
        editor.Leave += (_, _) => frame.Invalidate();
        // padding generoso o bastante para a linha de texto (~13px) caber
        // inteira e ficar visualmente centralizada na moldura
        frame.Padding = umaLinha
            ? new Padding(11, 9, 8, 4)
            : new Padding(9, 6, 9, 6);
        grid.Controls.Add(frame, col, row + 1);
        if (span > 1) grid.SetColumnSpan(frame, span);
        return editor;
    }

    /// <summary>Reescreve os campos a partir do Item sem disparar Edited
    /// (usado quando o OUTRO painel — aba ou janela — alterou o mesmo estado).</summary>
    public void Sincronizar()
    {
        carregando = true;
        if (CasoBox.Text != Item.Caso) CasoBox.Text = Item.Caso;
        if (NomeBox.Text != Item.Entregador) NomeBox.Text = Item.Entregador;
        if (MotivoBox.Text != Item.Motivo) MotivoBox.Text = Item.Motivo;
        if (AcaoBox.Text != Item.Acao) AcaoBox.Text = Item.Acao;
        carregando = false;
    }

    void Tocou(Action gravar)
    {
        if (carregando) return;
        gravar();
        Item.Updated = DateTime.Now;
        Item.Copied = false; // editou depois de copiar: remove o ✓
        Edited?.Invoke();
    }

    /// <summary>Foco inicial sempre no N° do pedido.</summary>
    public void FocusFirst()
    {
        CasoBox.Focus();
        CasoBox.SelectAll();
    }
}
