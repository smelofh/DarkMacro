using System.Windows.Forms;
using PainelAtalhos;
using Microsoft.Win32;

namespace RegistroSales;

/// <summary>
/// Painel principal do "Registro Sales": vários atendimentos simultâneos
/// (sub-abas), copiar/finalizar/descartar, autosave e histórico.
/// Usado tanto na aba do programa principal quanto na janela destacada —
/// as duas instâncias compartilham o mesmo RegistroSalesState.
/// </summary>
internal sealed class RegistroSalesPanel : UserControl
{
    readonly RegistroSalesState state;
    readonly RegistroStorage storage;
    readonly bool naJanela; // true = esta instância está dentro da janela destacada

    readonly Panel toolbar, stripHost, editorHost, historyHost, placeholder, statusBar;
    readonly PillStrip strip;
    readonly Label statusLabel, placeholderLabel;
    readonly FlatListBox historyList;
    readonly Button btnHistorico, btnDestacar, btnVoltarJanela;
    readonly Button btnDataHistorico;
    readonly Dictionary<Atendimento, AtendimentoEditor> editors = new();
    readonly List<AtendimentoHistorico> filtrados = new();
    readonly System.Windows.Forms.Timer statusTimer;
    readonly IMessageFilter atalhosJanela;
    bool mostrandoHistorico;
    DateTime dataHistorico = DateTime.Today;
    RegistroSalesWindow? janela;

    public RegistroSalesPanel(RegistroSalesState? state = null, bool naJanela = false)
    {
        this.state = state ?? new RegistroSalesState();
        this.naJanela = naJanela;
        this.state.Storage ??= new RegistroStorage();
        storage = this.state.Storage;
        storage.Vincular(this.state);
        storage.Carregar(this.state); // restaura atendimentos abertos e histórico
        atalhosJanela = new AtalhosDaJanela(this);
        Application.AddMessageFilter(atalhosJanela);

        // NÃO usar Dock=Fill aqui: quem posiciona é o pai
        // (PanelWindow via Bounds; RegistroSalesWindow define Dock=Fill ao hospedar).
        BackColor = Theme.Canvas;

        // ---------- barra de ferramentas (topo) ----------
        // sem cartão cinza: a barra some no fundo da aba, só os botões aparecem
        toolbar = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Theme.Canvas, Padding = new Padding(12, 8, 12, 8) };

        Theme.Button(toolbar, "+ Novo atendimento", 26, 11, 140, 30, Novo);
        Theme.Button(toolbar, "Copiar", 172, 11, 96, 30, CopiarAtivo, primary: true);
        Theme.Button(toolbar, "Finalizar", 274, 11, 96, 30, FinalizarAtivo);
        Theme.Button(toolbar, "Descartar", 376, 11, 96, 30, DescartarAtivo);
        btnHistorico = Theme.Button(toolbar, "Histórico", 478, 11, 96, 30, AlternarHistorico);
        btnDestacar = Theme.Button(toolbar, "Destacar", 580, 11, 96, 30, Destacar);
        if (naJanela) btnDestacar.Visible = false; // dentro da janela não há para onde destacar

        // ---------- faixa de sub-abas ----------
        // duas fileiras: atalhos em amarelo EM CIMA, sub-abas (pills) embaixo
        stripHost = new Panel { Dock = DockStyle.Top, Height = 62, BackColor = Theme.Canvas };
        strip = new PillStrip { Dock = DockStyle.Fill };
        stripHost.Controls.Add(strip);
        var atalhos = Theme.Label(stripHost,
            "Ctrl+Enter copia   ·   Ctrl+Q novo   ·   Ctrl+W finaliza e copia   ·   Ctrl+1..9 troca de atendimento",
            0, 0, 10, 20, Color.FromArgb(255, 205, 80), 9, true);
        atalhos.Dock = DockStyle.Top;
        atalhos.AutoSize = false;
        atalhos.TextAlign = ContentAlignment.MiddleRight;
        atalhos.Padding = new Padding(0, 0, 26, 0); // alinha a ponta com as box de texto

        // ---------- conteúdo: editor ativo ----------
        editorHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Canvas, Padding = new Padding(10, 6, 10, 6) };

        // ---------- histórico ----------
        historyHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Canvas, Padding = new Padding(10, 6, 10, 6), Visible = false };

        var histBottom = new Panel { Dock = DockStyle.Bottom, Height = 44, BackColor = Theme.Canvas };
        Theme.Button(histBottom, "Copiar", 16, 4, 100, 32, CopiarHistoricoSelecionado);
        Theme.Button(histBottom, "Reabrir", 124, 4, 100, 32, ReabrirSelecionado);
        btnDataHistorico = Theme.Button(histBottom, "", 550, 4, 180, 32, AbrirCalendario);
        AtualizarBotaoData();

        // lista + scrollbar moderna (NoteScrollBar, mesmo estilo das Notas)
        var listArea = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Canvas, Margin = Padding.Empty };
        historyList = new FlatListBox
        {
            Dock = DockStyle.Fill, BackColor = Theme.Field, ForeColor = Theme.Text,
            BorderStyle = BorderStyle.None, Font = Theme.Font(9), IntegralHeight = false,
            SelectionMode = SelectionMode.MultiExtended
        };
        historyList.Scrolled += HideHistoryScrollBar;
        listArea.Controls.Add(historyList);
        // roda do mouse rola a lista mesmo sem foco (filtro global)
        Application.AddMessageFilter(new FiltroRodaLista(historyList));
        // clique só seleciona — quem reabre é o botão "Reabrir" (ou duplo clique/Enter)
        historyList.DoubleClick += (_, _) => ReabrirSelecionado();
        historyList.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.Handled = true; ReabrirSelecionado(); } };

        // ordem de docking: último adicionado posiciona primeiro
        // (histBottom base → listArea preenche o resto)
        historyHost.Controls.Add(listArea);
        historyHost.Controls.Add(histBottom);

        // ---------- placeholder "janela separada" ----------
        placeholder = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Canvas, Visible = false };
        placeholderLabel = Theme.Label(placeholder, "Registro Sales está em janela separada.", 0, 0, 10, 24, Theme.Text, 11, true);
        placeholderLabel.AutoSize = false;
        btnVoltarJanela = Theme.Button(placeholder, "Trazer de volta", 0, 0, 150, 36, TrazerDeVolta, primary: true);

        // ---------- barra de status ----------
        statusBar = new Panel { Dock = DockStyle.Bottom, Height = 28, BackColor = Theme.Canvas, Padding = new Padding(26, 0, 26, 0) };
        statusLabel = Theme.Label(statusBar, "", 0, 0, 10, 28, Theme.Muted, 9);
        statusLabel.AutoSize = false; statusLabel.Dock = DockStyle.Fill;
        statusBar.Controls.Add(statusLabel);

        // notificações da barra de status somem sozinhas depois de 2 s
        statusTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        statusTimer.Tick += (_, _) =>
        {
            statusTimer.Stop();
            ultimaMensagem = MensagemPadrao;
            RefreshChrome();
        };

        // ORDEM DE DOCKING: o último controle adicionado é posicionado primeiro.
        // toolbar e strip pegam o topo, statusBar a base, e os Fill (editor/
        // histórico/placeholder — mutuamente exclusivos) ficam com o resto.
        Controls.Add(editorHost);
        Controls.Add(historyHost);
        Controls.Add(placeholder);
        Controls.Add(statusBar);
        Controls.Add(stripHost);
        Controls.Add(toolbar);

        // reposiciona o placeholder ao mudar de tamanho
        placeholder.Resize += (_, _) => CentralizarPlaceholder();
        Resize += (_, _) => CentralizarPlaceholder();

        // salvar ao sair do programa — sem mexer no código de fechamento do app
        Application.ApplicationExit += (_, _) => storage.SalvarAgora();
        SystemEvents.SessionEnding += (_, _) => storage.SalvarAgora();
        this.state.Changed += RefreshAll;

        // foco inicial no primeiro campo do atendimento ativo
        HandleCreated += (_, _) => BeginInvoke((Action)FocarAtivo);
        RebuildEditors();
        RefreshAll();
    }

    // ===================== sub-abas =====================

    void RebuildEditors()
    {
        // remove editores de atendimentos que saíram da lista
        foreach (var kv in editors.Where(kv => !state.Open.Contains(kv.Key)).ToList())
        {
            kv.Value.Dispose();
            editors.Remove(kv.Key);
        }
        // cria editores que faltam
        foreach (var item in state.Open)
        {
            if (editors.ContainsKey(item)) continue;
            var editor = new AtendimentoEditor(item);
            // Notify só quando há janela aberta: faz a OUTRA superfície
            // (aba ↔ janela) espelhar a digitação sem rebuild por tecla
            editor.Edited += () => { storage.PedirSalvamento(); if (state.Detached) state.Notify(); RefreshChrome(); };
            editors[item] = editor;
            editorHost.Controls.Add(editor);
            editor.Dock = DockStyle.Fill;
        }
        // mostra só o ativo
        int i = 0;
        foreach (var item in state.Open)
        {
            var editor = editors[item];
            editor.Visible = !mostrandoHistorico && i == state.ActiveIndex;
            i++;
        }
        // faixa de sub-abas — SÓ reconstrói quando a quantidade de casos
        // muda. Clear()+reAdd zerava o scrollX (Arrange com conteúdo vazio
        // clampeava para 0), então cada clique numa pill voltava a faixa
        // ao início. Textos/seleção são atualizados no RepaintTabs.
        if (strip.Items.Count != state.Open.Count)
        {
            int scrollAntes = strip.GetScroll(); // preserva a rolagem entre rebuilds
            foreach (Control c in strip.Items) c.Dispose();
            strip.Items.Clear();
            int t = 0;
            foreach (var item in state.Open)
            {
                int index = t;
                string titulo = item.Title.Length > 0 ? item.Title : $"Novo {t + 1}";
                if (item.Copied) titulo = "✓ " + titulo;
                if (state.TemCasoDuplicado(item)) titulo += " ⚠";
                // largura limitada: muitas sub-abas continuam alinhadas (texto corta com …)
                int w = Math.Clamp(TextRenderer.MeasureText(titulo, Theme.Font(9)).Width + 30, 64, 104);
                var tab = new SubTabButton { Text = titulo, Width = w, Height = 30, Margin = new Padding(0, 8, 4, 8) };
                tab.Click += delegate {
                    state.ActiveIndex = index;
                    mostrandoHistorico = false;
                    RefreshAll();
                    strip.ScrollToIndex(index);
                    FocarAtivo();
                };
                strip.Items.Add(tab);
                t++;
            }
            strip.SetScroll(scrollAntes);
        }
    }

    void FocarAtivo()
    {
        if (state.Open.Count == 0) return;
        int idx = Math.Clamp(state.ActiveIndex, 0, state.Open.Count - 1);
        if (editors.TryGetValue(state.Open[idx], out var editor) && editor.Visible)
            editor.FocusFirst();
    }

    void RefreshAll()
    {
        if (IsDisposed) return;
        RebuildEditors();
        foreach (var ed in editors.Values) ed.Sincronizar();
        RefreshChrome();
        // janela destacada é uma SEGUNDA visualização: a aba nunca é
        // sequestrada — os dois painéis mostram o mesmo estado ao mesmo tempo
        placeholder.Visible = false;
        stripHost.Visible = true;
        historyHost.Visible = mostrandoHistorico;
        editorHost.Visible = !mostrandoHistorico;
        btnDestacar.Text = state.Detached ? "Fechar janela" : "Destacar";
        btnDestacar.Enabled = !naJanela;
        btnHistorico.Text = mostrandoHistorico ? "Voltar" : "Histórico";
        CentralizarPlaceholder();
    }

    const string MensagemPadrao = "Pronto — Ctrl+Enter copia · Ctrl+Q novo · Ctrl+W finaliza e copia.";
    string ultimaMensagem = MensagemPadrao;

    void SetStatus(string texto)
    {
        ultimaMensagem = texto;
        RefreshChrome();
        statusTimer.Stop();
        statusTimer.Start(); // some em 2 s
    }

    void RefreshChrome()
    {
        // aviso não bloqueante de caso duplicado no atendimento ativo
        string aviso = "";
        bool superficieVisivel = !mostrandoHistorico;
        if (superficieVisivel && state.Open.Count > 0)
        {
            var ativo = state.Open[Math.Clamp(state.ActiveIndex, 0, state.Open.Count - 1)];
            if (state.TemCasoDuplicado(ativo))
                aviso = $"⚠ Pedido “{ativo.Caso.Trim()}” duplicado em outro atendimento.  ";
        }
        statusLabel.Text = aviso + ultimaMensagem;
        // repinta os títulos das sub-abas (✓ / ⚠ / nome do caso)
        RepaintTabs();
    }

    void RepaintTabs()
    {
        int i = 0;
        foreach (Control c in strip.Items)
        {
            if (i >= state.Open.Count) break;
            var item = state.Open[i];
            string titulo = item.Title.Length > 0 ? item.Title : $"Novo {i + 1}";
            if (item.Copied) titulo = "✓ " + titulo;
            if (state.TemCasoDuplicado(item)) titulo += " ⚠";
            c.Text = titulo;
            c.Width = Math.Clamp(TextRenderer.MeasureText(titulo, Theme.Font(9)).Width + 30, 64, 104);
            if (c is SubTabButton pill) pill.MarkSelected(!mostrandoHistorico && i == state.ActiveIndex);
            i++;
        }
    }

    void CentralizarPlaceholder()
    {
        if (!placeholder.Visible) return;
        placeholderLabel.Left = (placeholder.Width - 340) / 2;
        placeholderLabel.Top = placeholder.Height / 2 - 50;
        placeholderLabel.Width = 340;
        btnVoltarJanela.Left = (placeholder.Width - 150) / 2;
        btnVoltarJanela.Top = placeholder.Height / 2 + 4;
    }

    // ===================== ações =====================

    Atendimento? Atual() =>
        state.Open.Count == 0 ? null : state.Open[Math.Clamp(state.ActiveIndex, 0, state.Open.Count - 1)];

    void Novo()
    {
        state.Open.Add(new Atendimento { Id = RegistroStorage.NovoId() });
        state.ActiveIndex = state.Open.Count - 1;
        storage.PedirSalvamento();
        state.Notify();
        strip.MostrarFinal(); // caso novo entra no fim — rola até ele aparecer
        FocarAtivo();
    }

    void CopiarAtivo()
    {
        var item = Atual();
        if (item == null) return;
        CopiarTexto(RegistroFormatter.Format(item));
        item.Copied = true;
        var vazios = RegistroFormatter.CamposVazios(item);
        string msg = $"Copiado às {DateTime.Now:HH:mm}";
        if (vazios.Length > 0) msg += " — vazio: " + string.Join(", ", vazios);
        SetStatus(msg);
        storage.PedirSalvamento();
        RefreshChrome();
    }

    void FinalizarAtivo()
    {
        var item = Atual();
        if (item == null) return;
        CopiarTexto(RegistroFormatter.Format(item));
        item.Copied = true;
        if (!item.IsEmpty)
        {
            state.History.Insert(0, new AtendimentoHistorico
            {
                Id = item.Id, FinishedAt = DateTime.Now, Caso = item.Caso,
                Entregador = item.Entregador, Motivo = item.Motivo, Acao = item.Acao
            });
            RegistroStorage.PodarHistorico(state.History);
            storage.AnexarDiario(item); // copia o caso para Documentos\Registro\dd-MM-yyyy.txt
        }
        FecharAtendimento(item);
        SetStatus("Atendimento finalizado e copiado.");
    }

    void DescartarAtivo()
    {
        var item = Atual();
        if (item == null) return;
        if (!item.IsEmpty)
        {
            // confirmação só quando há texto digitado
            var owner = FindForm();
            if (!Dialogs.Notice(owner, "Descartar atendimento?", "O texto digitado será apagado e não irá para o histórico.", "Descartar"))
                return;
        }
        FecharAtendimento(item);
        SetStatus("Atendimento descartado.");
    }

    /// <summary>Remove o atendimento; sempre mantém pelo menos um aberto.</summary>
    void FecharAtendimento(Atendimento item)
    {
        state.Open.Remove(item);
        if (editors.TryGetValue(item, out var editor)) { editor.Dispose(); editors.Remove(item); }
        if (state.Open.Count == 0)
        {
            state.Open.Add(new Atendimento { Id = RegistroStorage.NovoId() });
            state.ActiveIndex = 0;
        }
        else state.ActiveIndex = 0; // após encerrar, a fila volta ao primeiro atendimento
        storage.PedirSalvamento();
        state.Notify();
        strip.ScrollToIndex(state.ActiveIndex); // o caso que assumiu o lugar fica visível
        FocarAtivo();
    }

    // ===================== histórico =====================

    void AlternarHistorico()
    {
        mostrandoHistorico = !mostrandoHistorico;
        if (mostrandoHistorico) RefiltrarHistorico();
        RefreshAll();
    }

    void AtualizarBotaoData() => btnDataHistorico.Text = "Data: " + dataHistorico.ToString("dd/MM/yyyy");

    void AbrirCalendario()
    {
        using var popup = new PopupWindow("Escolher data do histórico", new Size(306, 304));
        popup.StartPosition = FormStartPosition.Manual;
        var screen = Screen.FromControl(btnDataHistorico).WorkingArea;
        var at = btnDataHistorico.PointToScreen(new Point(0, -popup.Height));
        popup.Location = new Point(Math.Clamp(at.X, screen.Left, screen.Right - popup.Width),
            Math.Clamp(at.Y, screen.Top, screen.Bottom - popup.Height));
        var title = Theme.Label(popup, "", 60, 16, 184, 34, Theme.Text, 11, true);
        title.TextAlign = ContentAlignment.MiddleCenter;
        var grid = Theme.Add(popup, new Panel { BackColor = Theme.Canvas }, 14, 58, 278, 194);
        var month = new DateTime(dataHistorico.Year, dataHistorico.Month, 1);
        var previous = Theme.Button(popup, "‹", 14, 16, 36, 34, () => { month = month.AddMonths(-1); DrawMonth(); });
        var next = Theme.Button(popup, "›", 256, 16, 36, 34, () => { month = month.AddMonths(1); DrawMonth(); });
        void DrawMonth()
        {
            grid.Controls.Clear();
            title.Text = month.ToString("MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
            string[] week = ["S", "T", "Q", "Q", "S", "S", "D"];
            for (int col = 0; col < 7; col++)
                Theme.Label(grid, week[col], 4 + col * 38, 2, 34, 22, Theme.Muted, 8, true).TextAlign = ContentAlignment.MiddleCenter;
            int offset = ((int)month.DayOfWeek + 6) % 7;
            int days = DateTime.DaysInMonth(month.Year, month.Month);
            var activeDays = storage.DiasComRegistro(state.History);
            for (int day = 1; day <= days; day++)
            {
                int cell = offset + day - 1;
                var date = new DateTime(month.Year, month.Month, day);
                bool hasRecords = activeDays.Contains(date.Date);
                var button = Theme.Button(grid, day.ToString(), 4 + cell % 7 * 38,
                    26 + cell / 7 * 27, 34, 25, () =>
                    {
                        dataHistorico = date;
                        AtualizarBotaoData();
                        RefiltrarHistorico();
                        popup.Close();
                    }, date == dataHistorico.Date);
                if (!hasRecords) { button.Enabled = false; button.ForeColor = Theme.Muted; }
                else button.ForeColor = Theme.Text;
                if (date == DateTime.Today && hasRecords) button.ForeColor = Theme.Accent;
            }
        }
        DrawMonth();
        Theme.Button(popup, "Hoje", 14, 260, 78, 32, () => { dataHistorico = DateTime.Today; month = DateTime.Today; AtualizarBotaoData(); RefiltrarHistorico(); popup.Close(); });
        Theme.Button(popup, "Fechar", 214, 260, 78, 32, popup.Close);
        popup.ShowDialog(FindForm());
        if (!IsDisposed && historyList.Visible) historyList.Focus();
    }

    void RefiltrarHistorico()
    {
        filtrados.Clear();
        var doTxt = storage.LerDiario(dataHistorico);
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        foreach (var h in state.History.Where(h => h.FinishedAt.Date == dataHistorico.Date)
            .OrderByDescending(h => h.FinishedAt))
            if (vistos.Add(RegistroFormatter.Format(h))) filtrados.Add(h);
        foreach (var h in doTxt)
            if (vistos.Add(RegistroFormatter.Format(h))) filtrados.Add(h);
        historyList.BeginUpdate();
        historyList.Items.Clear();
        foreach (var h in filtrados) historyList.Items.Add(h.Resumo);
        historyList.EndUpdate();
        HideHistoryScrollBar();
    }

    void HideHistoryScrollBar()
    {
        if (!historyList.IsDisposed && historyList.IsHandleCreated)
            historyList.HideNativeScrollBar();
    }

    AtendimentoHistorico? HistoricoSelecionado() =>
        historyList.SelectedIndex >= 0 && historyList.SelectedIndex < filtrados.Count
            ? filtrados[historyList.SelectedIndex] : null;

    void CopiarHistoricoSelecionado()
    {
        var h = HistoricoSelecionado();
        if (h == null) { SetStatus("Selecione um registro do histórico."); return; }
        CopiarTexto(RegistroFormatter.Format(h));
        SetStatus($"Copiado às {DateTime.Now:HH:mm}");
    }

    void ExcluirHistoricoSelecionado()
    {
        var items = historyList.SelectedIndices.Cast<int>().Where(i => i >= 0 && i < filtrados.Count)
            .Select(i => filtrados[i]).ToArray();
        if (items.Length == 0) { SetStatus("Selecione um atendimento do histórico para apagar."); return; }
        try
        {
            storage.ExcluirHistoricos(items);
            RefiltrarHistorico();
            SetStatus(items.Length == 1 ? "Atendimento apagado do histórico e do arquivo diário." :
                $"{items.Length} atendimentos apagados do histórico e dos arquivos diários.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Dialogs.Notice(FindForm(), "Não foi possível apagar o atendimento", error.Message);
        }
    }

    void ReabrirSelecionado()
    {
        var h = HistoricoSelecionado();
        if (h == null) { SetStatus("Selecione um registro do histórico."); return; }
        var a = new Atendimento
        {
            Id = RegistroStorage.NovoId(), Caso = h.Caso, Entregador = h.Entregador,
            Motivo = h.Motivo, Acao = h.Acao
        };
        state.Open.Add(a);
        state.ActiveIndex = state.Open.Count - 1;
        mostrandoHistorico = false;
        storage.PedirSalvamento();
        state.Notify();
        strip.ScrollToIndex(state.ActiveIndex); // mantém o selecionado visível
        FocarAtivo();
        SetStatus("Atendimento reaberto.");
    }

    // ===================== destacar =====================

    void Destacar()
    {
        if (state.Detached) { TrazerDeVolta(); return; }
        state.Detached = true;
        state.Notify();
        janela = new RegistroSalesWindow(state);
        janela.Show();
        storage.PedirSalvamento();
        SetStatus("Registro Sales aberto em janela separada.");
    }

    void TrazerDeVolta()
    {
        janela?.Close(); // o FormClosed da janela limpa state.Detached e avisa
        janela = null;
    }

    internal void RegistrarJanela(RegistroSalesWindow win) => janela = win;

    // ===================== teclado =====================

    /// <summary>
    /// Atalhos do Registro Sales — ProcessCmdKey pega as teclas de QUALQUER
    /// campo dentro do painel (só vale com o foco aqui dentro, nunca global).
    /// Ctrl+A/C/V/X/Z e Tab/Shift+Tab não são interceptados.
    /// </summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (ExecutarAtalho(keyData)) return true;
        if (keyData == Keys.Delete) { DescartarAtivo(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    bool ExecutarAtalho(Keys keyData)
    {
        if ((keyData & Keys.Control) == Keys.Control)
        {
            var code = keyData & Keys.KeyCode;
            if (code == Keys.Enter) { CopiarAtivo(); return true; }
            if (code == Keys.Q) { Novo(); return true; }
            if (code == Keys.W) { FinalizarAtivo(); return true; }
            if (code >= Keys.D1 && code <= Keys.D9)
            {
                int idx = code - Keys.D1;
                if (idx < state.Open.Count)
                {
                    state.ActiveIndex = idx;
                    RefreshAll();
                    strip.ScrollToIndex(idx); // a pill selecionada fica visível
                    FocarAtivo();
                    return true;
                }
            }
        }
        return false;
    }

    sealed class AtalhosDaJanela(RegistroSalesPanel painel) : IMessageFilter
    {
        public bool PreFilterMessage(ref Message msg)
        {
            if (msg.Msg != 0x0100 || painel.IsDisposed || !painel.Visible ||
                Form.ActiveForm != painel.FindForm()) return false;
            var key = (Keys)(int)msg.WParam;
            if (key == Keys.A && Control.ModifierKeys == Keys.Control && painel.mostrandoHistorico)
            {
                for (int i = 0; i < painel.historyList.Items.Count; i++) painel.historyList.SetSelected(i, true);
                return true;
            }
            if (key == Keys.Delete && Control.ModifierKeys == Keys.None)
            {
                var focused = Control.FromChildHandle(msg.HWnd);
                if (focused is ColorMessageEditor) return false;
                if (painel.mostrandoHistorico) painel.ExcluirHistoricoSelecionado();
                else painel.DescartarAtivo();
                return true;
            }
            if (Control.ModifierKeys != Keys.Control) return false;
            return painel.ExecutarAtalho(key | Keys.Control);
        }
    }

    // ===================== área de transferência =====================

    /// <summary>Clipboard com retentativas (CLIPBRD_E_CANT_OPEN) e cópia persistente.</summary>
    static void CopiarTexto(string texto)
    {
        for (int i = 0; i < 5; i++)
        {
            try
            {
                Clipboard.SetDataObject(texto, copy: true); // copy=true: dados ficam após fechar o app
                return;
            }
            catch
            {
                System.Threading.Thread.Sleep(50);
            }
        }
        // se falhou, pelo menos tenta sem persistência antes de desistir
        try { Clipboard.SetText(texto); } catch { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Application.RemoveMessageFilter(atalhosJanela);
            storage.SalvarAgora(); // garante gravação ao destruir o painel
            foreach (var ed in editors.Values) ed.Dispose();
            editors.Clear();
        }
        base.Dispose(disposing);
    }
}
