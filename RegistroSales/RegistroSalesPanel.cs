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
    readonly Panel editorCard;
    readonly PillStrip strip;
    readonly Label statusLabel, placeholderLabel;
    readonly FlatListBox historyList;
    readonly Label emptyHist;
    NoteScrollBar? histScroll;
    readonly Button btnDescartar, btnHistorico, btnDestacar, btnVoltarJanela;
    readonly Button btnDataHistorico;
    readonly Dictionary<Atendimento, AtendimentoEditor> editors = new();
    readonly List<AtendimentoHistorico> filtrados = new();
    readonly System.Windows.Forms.Timer statusTimer;
    readonly IMessageFilter atalhosJanela;
    readonly ToolTip pillToolTip = new() { AutomaticDelay = 400,
        BackColor = Theme.Card, ForeColor = Theme.Text }; // balão no tema escuro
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
        this.state.CarregarUmaVez(storage); // restaura uma única vez — aba e janela usam os mesmos objetos
        atalhosJanela = new AtalhosDaJanela(this);
        Application.AddMessageFilter(atalhosJanela);

        // NÃO usar Dock=Fill aqui: quem posiciona é o pai
        // (PanelWindow via Bounds; RegistroSalesWindow define Dock=Fill ao hospedar).
        BackColor = Theme.Canvas;

        // ---------- barra de ferramentas (topo) ----------
        // sem cartão cinza: a barra some no fundo da aba, só os botões aparecem
        toolbar = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Theme.Canvas, Padding = Padding.Empty };

        // grupos de ação: "+ Novo" à esquerda; Copiar (principal) + Copiar
        // todos + Finalizar juntos; Descartar/Histórico/Destacar à direita
        // (posição calculada em LayoutToolbar — borda direita = borda do cartão)
        // x=0: o 1º pixel dos botões alinha com o 1º pixel do título/cartão
        Theme.Button(toolbar, "+ Novo atendimento", 0, 11, 140, 30, Novo);
        Theme.Button(toolbar, "Copiar", 146, 11, 84, 30, CopiarAtivo, primary: true);
        Theme.Button(toolbar, "Copiar todos", 236, 11, 100, 30, CopiarTodos);
        Theme.Button(toolbar, "Finalizar", 342, 11, 88, 30, FinalizarAtivo);
        btnDescartar = Theme.Button(toolbar, "Descartar", 0, 11, 88, 30, DescartarAtivo);
        btnHistorico = Theme.Button(toolbar, "Histórico", 0, 11, 88, 30, AlternarHistorico);
        btnDestacar = Theme.Button(toolbar, "Destacar", 0, 11, 84, 30, Destacar);
        if (naJanela) btnDestacar.Visible = false; // dentro da janela não há para onde destacar
        LayoutToolbar();
        toolbar.Resize += (_, _) => LayoutToolbar();

        void LayoutToolbar()
        {
            int right = toolbar.Width; // borda direita do cartão do formulário
            if (btnDestacar.Visible) { btnDestacar.Left = right - btnDestacar.Width; right -= btnDestacar.Width + 8; }
            btnHistorico.Left = right - btnHistorico.Width; right -= btnHistorico.Width + 8;
            btnDescartar.Left = right - btnDescartar.Width;
        }

        // ---------- faixa de sub-abas ----------
        // só as pills — os atalhos ficam uma única vez, discretos, no rodapé
        stripHost = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Canvas };
        strip = new PillStrip { Dock = DockStyle.Fill };
        stripHost.Controls.Add(strip);

        // ---------- conteúdo: editor ativo dentro de um cartão ----------
        // margem 0 = bordas do cartão alinhadas ao título e à borda direita
        editorHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Canvas, Padding = Padding.Empty };
        editorCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 8) };
        editorHost.Controls.Add(editorCard);

        // ---------- histórico ----------
        historyHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Canvas, Padding = Padding.Empty, Visible = false };

        var histBottom = new Panel { Dock = DockStyle.Bottom, Height = 44, BackColor = Theme.Canvas };
        Theme.Button(histBottom, "Copiar", 0, 4, 100, 32, CopiarHistoricoSelecionado);
        Theme.Button(histBottom, "Reabrir", 108, 4, 100, 32, ReabrirSelecionado);
        // "Data:" grudado na borda direita em qualquer largura (aba ou janela)
        var dataWrap = new Panel { Dock = DockStyle.Right, Width = 196, BackColor = Theme.Canvas };
        histBottom.Controls.Add(dataWrap);
        btnDataHistorico = Theme.Button(dataWrap, "", 0, 0, 0, 0, AbrirCalendario);
        btnDataHistorico.Dock = DockStyle.Fill;
        btnDataHistorico.Margin = new Padding(0, 4, 0, 4);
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
        // placeholder de lista vazia — adicionado ANTES da lista (fica atrás
        // no docking); visível só quando não há registros no dia
        emptyHist = Theme.Label(listArea, "Nenhum registro neste dia.", 0, 0, 10, 24, Theme.Muted, 10);
        emptyHist.Dock = DockStyle.Fill;
        emptyHist.TextAlign = ContentAlignment.MiddleCenter;
        emptyHist.Visible = false;
        listArea.Controls.Add(emptyHist);
        listArea.Controls.Add(historyList);
        // barra de rolagem no tema (mesma NoteScrollBar das Notas): sem ela
        // o histórico só rolava pela roda do mouse, sem indicador visual
        histScroll = new NoteScrollBar(
            () => (historyList.TopIndex,
                Math.Max(1, historyList.ClientSize.Height / Math.Max(1, historyList.ItemHeight)),
                historyList.Items.Count),
            offset => { historyList.TopIndex = offset; HideHistoryScrollBar(); })
        { Dock = DockStyle.Right, Width = 14, BackColor = Theme.Canvas };
        listArea.Controls.Add(histScroll);
        historyList.Resize += (_, _) => histScroll.Invalidate();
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
        placeholderLabel.AutoEllipsis = true;
        btnVoltarJanela = Theme.Button(placeholder, "Trazer de volta", 0, 0, 150, 36, TrazerDeVolta, primary: true);

        // ---------- barra de status ----------
        // atalhos: amarelo em negrito, uma única vez, alinhados à margem do cartão
        statusBar = new Panel { Dock = DockStyle.Bottom, Height = 28, BackColor = Theme.Canvas, Padding = Padding.Empty };
        statusLabel = Theme.Label(statusBar, "", 0, 0, 10, 28, Theme.Muted, 9);
        statusLabel.AutoSize = false; statusLabel.AutoEllipsis = true; statusLabel.Dock = DockStyle.Fill;
        statusBar.Controls.Add(statusLabel);
        if (naJanela)
        {
            // "Sempre visível" mora no rodapé à direita — a barra de título
            // nativa da janela destacada não tem espaço para a chave
            var sempre = new Panel { Dock = DockStyle.Right, Width = 140, BackColor = Theme.Canvas };
            var switchSempre = new MacroSwitch("Sempre visível") { Bounds = new Rectangle(10, 2, 39, 24) };
            var rotuloSempre = Theme.Label(sempre, "Sempre visível", 54, 0, 82, 28, Theme.Muted, 9);
            switchSempre.SetActive(this.state.AlwaysOnTop);
            switchSempre.Click += (_, _) =>
            {
                this.state.AlwaysOnTop = !this.state.AlwaysOnTop;
                switchSempre.SetActive(this.state.AlwaysOnTop);
                if (FindForm() is Form f) f.TopMost = this.state.AlwaysOnTop;
                storage.PedirSalvamento();
            };
            sempre.Controls.Add(switchSempre);
            sempre.Controls.Add(rotuloSempre);
            statusBar.Controls.Add(sempre);
        }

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
        // suspende o layout dos containers durante a sincronização — evita
        // a "piscada" ao fechar uma sub-aba (item: não recriar tudo)
        editorHost.SuspendLayout();
        editorCard.SuspendLayout();
        strip.SuspendLayout();
        try
        {
            RebuildEditorsCore();
        }
        finally
        {
            editorCard.ResumeLayout(true);
            editorHost.ResumeLayout(true);
            strip.ResumeLayout(true);
        }
    }

    void RebuildEditorsCore()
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
            editorCard.Controls.Add(editor);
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
        // faixa de sub-abas — sincronização CIRÚRGICA: remove só a pill do
        // atendimento que saiu e adiciona as novas no fim (Open só cresce
        // no fim). Antes limpava tudo → a tela "piscava" a cada ×.
        // Tag = Atendimento permite achar a pill certa sem depender do índice.
        foreach (Control c in strip.Items.Cast<Control>().ToList())
            if (c.Tag is Atendimento saida && !state.Open.Contains(saida)) c.Dispose();
        foreach (var item in state.Open)
        {
            if (strip.Items.Cast<Control>().Any(c => ReferenceEquals(c.Tag, item))) continue;
            string titulo = TituloPill(item, state.Open.IndexOf(item));
            // largura limitada: muitas sub-abas continuam alinhadas (texto corta com …);
            // +46 reserva espaço do pontinho de estado e do "×"
            int w = Math.Clamp(TextRenderer.MeasureText(titulo, Theme.Font(9)).Width + 46, 78, 118);
            var alvo = item;
            var tab = new SubTabButton
            {
                Text = titulo, Width = w, Height = 30,
                Margin = new Padding(0, 8, 4, 8), ShowClose = true, Tag = item
            };
            tab.CloseRequested += () => Descartar(alvo); // "×" descarta ESTA sub-aba
            // índice resolvido NA HORA do clique — posições mudam após remover pills
            tab.Click += delegate {
                int idx = state.Open.IndexOf(alvo);
                if (idx < 0) return;
                state.ActiveIndex = idx;
                mostrandoHistorico = false;
                RefreshAll();
                strip.ScrollToIndex(idx);
                FocarAtivo();
            };
            strip.Items.Add(tab);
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

    const string MensagemPadrao = "Ctrl+Enter copia · Ctrl+Q novo · Ctrl+W finaliza e copia · Ctrl+1..9 troca de atendimento";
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
        // dica de estado: atalhos em amarelo/negrito; mensagens temporárias em cinza
        bool dica = aviso.Length == 0 && ultimaMensagem == MensagemPadrao;
        statusLabel.ForeColor = dica ? Theme.Shortcut : Theme.Muted;
        statusLabel.Font = dica ? Theme.Font(9, true) : Theme.Font(9);
        statusLabel.Text = aviso + ultimaMensagem;
        // repinta os títulos das sub-abas (✓ / ⚠ / nome do caso)
        RepaintTabs();
    }

    /// <summary>Texto da sub-aba: nome do entregador; sem nome, o N° do pedido;
    /// sem os dois, "Novo N". Mesmo entregador em outro atendimento aberto
    /// desambigua: "Pedro · #4234" (4 últimos dígitos do pedido) ou
    /// "Pedro (2)" quando não há número. ✓ = já copiado,
    /// ⚠ = N° do pedido duplicado.</summary>
    string TituloPill(Atendimento item, int index)
    {
        string nome = item.Entregador.Trim(), pedido = item.Caso.Trim();
        string titulo = nome.Length > 0 ? nome
            : pedido.Length > 0 ? pedido
            : $"Novo {index + 1}";
        if (nome.Length > 0)
        {
            var iguais = state.Open.Where(o => o.Entregador.Trim() == nome).ToList();
            if (iguais.Count > 1)
            {
                int pos = iguais.IndexOf(item) + 1;
                // 4 últimos dígitos do pedido; sem dígitos finais, os 4 últimos caracteres
                string digitos = new string(pedido.Reverse().TakeWhile(char.IsDigit).Reverse().ToArray());
                string final = digitos.Length > 0 ? digitos
                    : pedido.Length > 4 ? pedido[^4..] : pedido;
                if (final.Length > 0) titulo += " · #" + final;
                else if (pos > 1) titulo += $" ({pos})";
            }
        }
        if (item.Copied) titulo = "✓ " + titulo;
        if (state.TemCasoDuplicado(item)) titulo += " ⚠";
        return titulo;
    }

    /// <summary>Dica da sub-aba (tooltip): nome completo + N° do pedido.</summary>
    string DicaPill(Atendimento item, int index)
    {
        string nome = item.Entregador.Trim(), pedido = item.Caso.Trim();
        if (nome.Length == 0 && pedido.Length == 0) return $"Novo {index + 1}";
        return nome.Length > 0 && pedido.Length > 0 ? $"{nome} · pedido {pedido}"
            : nome.Length > 0 ? nome : pedido;
    }

    /// <summary>O texto da pill está sendo truncado ("…")? Reserva ~46px
    /// para o pontinho de estado e o "×" além da margem do texto.</summary>
    static bool PillCortada(Control pill, string texto)
    {
        int reserva = pill is SubTabButton st && st.ShowClose ? 46 : 26;
        return TextRenderer.MeasureText(texto, Theme.Font(9)).Width > pill.Width - reserva;
    }

    void RepaintTabs()
    {
        int i = 0;
        foreach (Control c in strip.Items)
        {
            if (i >= state.Open.Count) break;
            var item = state.Open[i];
            c.Text = TituloPill(item, i);
            c.Width = Math.Clamp(TextRenderer.MeasureText(c.Text, Theme.Font(9)).Width + 46, 78, 118);
            // tooltip escuro SÓ quando o texto está cortado com "…" —
            // repetir "Novo 3" num balão branco destoa do tema
            pillToolTip.SetToolTip(c, PillCortada(c, c.Text) ? DicaPill(item, i) : "");
            if (c is SubTabButton pill)
            {
                pill.MarkSelected(!mostrandoHistorico && i == state.ActiveIndex);
                // ponto de estado: roxo = copiado; âmbar = incompleto (falta campo)
                pill.DotColor = item.Copied ? Theme.Accent
                    : !item.IsEmpty && RegistroFormatter.CamposVazios(item).Length > 0
                        ? Color.FromArgb(255, 205, 80)
                        : Color.Empty;
            }
            i++;
        }
        strip.Reflow(); // largura/texto mudou → realinha as pills sem sobrepor
        // aba ativa sempre visível (relevante com muitas sub-abas)
        if (state.Open.Count > 0) strip.ScrollToIndex(Math.Clamp(state.ActiveIndex, 0, state.Open.Count - 1));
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
        state.Notify(); // espelha o ✓ na outra superfície na hora
        RefreshChrome();
    }

    /// <summary>Copiar TODOS os atendimentos abertos de uma vez, separados por
    /// linha em branco. Atendimentos totalmente vazios são ignorados.</summary>
    void CopiarTodos()
    {
        var itens = state.Open.Where(a => !a.IsEmpty).ToList();
        if (itens.Count == 0) { SetStatus("Nenhum atendimento preenchido para copiar."); return; }
        CopiarTexto(string.Join("\n\n", itens.Select(RegistroFormatter.Format)));
        foreach (var a in itens) a.Copied = true;
        SetStatus($"Copiados {itens.Count} atendimento{(itens.Count == 1 ? "" : "s")} às {DateTime.Now:HH:mm}");
        storage.PedirSalvamento();
        state.Notify();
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
        if (item != null) Descartar(item);
    }

    /// <summary>Descarta um atendimento qualquer (ativo ou pelo "×" da pill),
    /// com confirmação quando há texto digitado.</summary>
    void Descartar(Atendimento item)
    {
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

    /// <summary>Remove o atendimento; sempre mantém pelo menos um aberto.
    /// Fechar o ativo devolve a fila ao primeiro; fechar outro pelo "×"
    /// preserva a sub-aba que estava selecionada.</summary>
    void FecharAtendimento(Atendimento item)
    {
        int idx = state.Open.IndexOf(item);
        bool eraAtivo = idx >= 0 && idx == state.ActiveIndex;
        state.Open.Remove(item);
        if (editors.TryGetValue(item, out var editor)) { editor.Dispose(); editors.Remove(item); }
        if (state.Open.Count == 0)
        {
            state.Open.Add(new Atendimento { Id = RegistroStorage.NovoId() });
            state.ActiveIndex = 0;
        }
        else if (eraAtivo) state.ActiveIndex = 0; // após encerrar o ativo, a fila volta ao primeiro
        else
        {
            if (idx >= 0 && idx < state.ActiveIndex) state.ActiveIndex--;
            state.ActiveIndex = Math.Clamp(state.ActiveIndex, 0, state.Open.Count - 1);
        }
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
            // semana começando na segunda — siglas cabem nos 34px da célula
            string[] week = ["Seg", "Ter", "Qua", "Qui", "Sex", "Sáb", "Dom"];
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
        // lista vazia → esconde a ListBox para o placeholder Fill ocupar o espaço
        emptyHist.Visible = filtrados.Count == 0;
        historyList.Visible = filtrados.Count > 0;
    }

    void HideHistoryScrollBar()
    {
        if (!historyList.IsDisposed && historyList.IsHandleCreated)
            historyList.HideNativeScrollBar();
        histScroll?.Invalidate();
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
        // confirmação: apaga do JSON e reescreve o TXT diário — irreversível
        if (!Dialogs.Notice(FindForm(), "Apagar do histórico?",
            "Os registros selecionados serão removidos do histórico e do arquivo diário.",
            items.Length == 1 ? "Apagar" : $"Apagar {items.Length}"))
            return;
        try
        {
            storage.ExcluirHistoricos(items);
            RefiltrarHistorico();
            SetStatus(items.Length == 1 ? "Atendimento apagado do histórico e do arquivo diário." :
                $"{items.Length} atendimentos apagados do histórico e dos arquivos diários.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Dialogs.Notice(FindForm(), "Não foi possível apagar", error.Message);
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
    /// Ctrl+A/C/V/X/Z e Tab/Shift+Tab não são interceptados — e Delete
    /// TAMBÉM não: apagá-lo aqui impedia o Scintilla de receber a tecla
    /// (Delete dentro dos campos disparava "Descartar atendimento").
    /// O Delete como atalho fica só no IMessageFilter, que já isenta
    /// campos de texto.
    /// </summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (ExecutarAtalho(keyData)) return true;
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
                // dentro de QUALQUER campo de texto o Delete apaga caractere —
                // nunca descarta atendimento nem mexe no histórico
                if (focused is ColorMessageEditor or TextBoxBase) return false;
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
            pillToolTip.Dispose();
            storage.SalvarAgora(); // garante gravação ao destruir o painel
            foreach (var ed in editors.Values) ed.Dispose();
            editors.Clear();
        }
        base.Dispose(disposing);
    }
}
