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
        BackColor = Theme.Canvas;
        Padding = new Padding(16, 14, 16, 14);

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));    // rótulo caso
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); // campo caso
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));    // rótulo nome
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); // campo nome
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));    // rótulo motivo
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); // campo motivo (uma linha)
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));    // rótulo ação
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // campo ação (resto do espaço)
        Controls.Add(grid);

        CasoBox = Adicionar(grid, 0, "N° do pedido", true);
        NomeBox = Adicionar(grid, 2, "Nome do entregador", true);
        MotivoBox = Adicionar(grid, 4, "Motivo do contato", true);
        AcaoBox = Adicionar(grid, 6, "Ação tomada", false);

        carregando = true;
        CasoBox.Text = Item.Caso; NomeBox.Text = Item.Entregador;
        MotivoBox.Text = Item.Motivo; AcaoBox.Text = Item.Acao;
        carregando = false;

        CasoBox.TextChanged += (_, _) => Tocou(() => Item.Caso = CasoBox.Text);
        NomeBox.TextChanged += (_, _) => Tocou(() => Item.Entregador = NomeBox.Text);
        MotivoBox.TextChanged += (_, _) => Tocou(() => Item.Motivo = MotivoBox.Text);
        AcaoBox.TextChanged += (_, _) => Tocou(() => Item.Acao = AcaoBox.Text);
    }

    ColorMessageEditor Adicionar(TableLayoutPanel grid, int row, string rotulo, bool umaLinha)
    {
        var label = new Label
        {
            Text = rotulo, ForeColor = Theme.Muted, BackColor = Color.Transparent,
            Font = Theme.Font(9), Dock = DockStyle.Fill, UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 0, 0, 3)
        };
        grid.Controls.Add(label, 0, row);

        // moldura arredondada igual aos campos do app (borda accent no foco)
        var frame = new EditFrame
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, umaLinha ? 8 : 12)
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
        grid.Controls.Add(frame, 0, row + 1);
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
