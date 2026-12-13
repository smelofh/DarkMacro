using System.Text.RegularExpressions;

namespace RegistroSales;

/// <summary>
/// Persistência do Registro Sales — tudo dentro de Registro\ ao lado do exe:
///  • abertos.txt      → atendimentos em andamento (sub-abas), gravação
///                       atômica (.tmp + Move) a cada pausa na digitação;
///  • dd-MM-yyyy.txt   → histórico, um arquivo por dia, só cresce por anexos.
/// Sem JSON e sem %APPDATA%: cada build só enxerga os próprios arquivos.
/// </summary>
internal sealed class RegistroStorage
{
    public const int MaxHistorico = 200;                 // máximo de registros no histórico
    public static readonly TimeSpan MaxIdadeHistorico = TimeSpan.FromDays(30);

    readonly System.Windows.Forms.Timer debounce;
    bool avisoFalha;

    /// <summary>Estado vinculado — permite salvar sem receber o state de novo.</summary>
    public RegistroSalesState? State;

    public RegistroStorage()
    {
        // Timer precisa de thread de UI — criado aqui, usado só na interface.
        debounce = new System.Windows.Forms.Timer { Interval = 500 };
        debounce.Tick += (_, _) => { debounce.Stop(); SalvarAgora(); };
    }

    /// <summary>Vincula o estado uma vez (feito pelo painel).</summary>
    public void Vincular(RegistroSalesState state) => State = state;

    /// <summary>Agenda a gravação para ~500 ms depois de parar de digitar.</summary>
    public void PedirSalvamento()
    {
        try
        {
            debounce.Stop();
            if (State != null) debounce.Start();
            else SalvarAgora();
        }
        catch { SalvarAgora(); }
    }

    /// <summary>Grava imediatamente (usado ao sair do programa).</summary>
    public void SalvarAgora()
    {
        try { if (State != null) Salvar(State); }
        catch (Exception ex) { AvisoFalha(ex); }
    }

    /// <summary>Carrega os atendimentos abertos de abertos.txt.
    /// O histórico NÃO é carregado aqui — vem sempre do TXT diário do dia.</summary>
    public void Carregar(RegistroSalesState state)
    {
        state.Open.Clear();
        CarregarAbertos(state);
        if (state.Open.Count == 0) state.Open.Add(new Atendimento { Id = NovoId() });
    }

    // ---------------- abertos.txt ----------------

    /// <summary>&lt;pasta do exe&gt;\Registro — mesma pasta dos diários.</summary>
    static string PastaDiaria() => Path.Combine(AppContext.BaseDirectory, "Registro");

    /// <summary>Cria Registro\ ao lado do exe já na abertura do programa —
    /// a pasta precisa existir mesmo sem abrir a aba Registro Sales.</summary>
    public static void GarantirPasta() => Directory.CreateDirectory(PastaDiaria());

    static string ArquivoAbertos => Path.Combine(PastaDiaria(), "abertos.txt");

    // Cada atendimento é um bloco "###REGISTRO###" + linhas chave=valor com
    // escape (\ → \\, CR → \r, LF → \n). Valores nunca têm quebra real,
    // então o separador de bloco não pode colidir com o conteúdo.
    static string Esc(string s) =>
        s.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n");

    static string Unesc(string s)
    {
        try { return Regex.Unescape(s); }
        catch { return s; }
    }

    void CarregarAbertos(RegistroSalesState state)
    {
        var path = ArquivoAbertos;
        if (!File.Exists(path)) return;
        try
        {
            var items = new List<Atendimento>();
            Atendimento? cur = null;
            foreach (var line in File.ReadLines(path))
            {
                if (line == "###REGISTRO###")
                {
                    cur = new Atendimento { Id = NovoId() };
                    items.Add(cur);
                    continue;
                }
                if (cur == null) continue;
                if (line.StartsWith("caso=", StringComparison.Ordinal)) cur.Caso = Unesc(line[5..]);
                else if (line.StartsWith("entregador=", StringComparison.Ordinal)) cur.Entregador = Unesc(line[11..]);
                else if (line.StartsWith("motivo=", StringComparison.Ordinal)) cur.Motivo = Unesc(line[7..]);
                else if (line.StartsWith("acao=", StringComparison.Ordinal)) cur.Acao = Unesc(line[5..]);
                else if (line.StartsWith("copiado=", StringComparison.Ordinal)) cur.Copied = line[8..] == "1";
                else if (line.StartsWith("id=", StringComparison.Ordinal) && line.Length > 3) cur.Id = Unesc(line[3..]);
            }
            if (items.Count > 0)
            {
                state.Open.Clear();
                state.Open.AddRange(items);
            }
        }
        catch
        {
            // Arquivo corrompido: preserva uma cópia para inspeção e segue limpo.
            try { File.Copy(path, path + ".bak", overwrite: true); } catch { }
        }
    }

    /// <summary>Grava os atendimentos abertos em abertos.txt (.tmp + Move).</summary>
    void Salvar(RegistroSalesState state)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var item in state.Open)
        {
            sb.Append("###REGISTRO###\n")
              .Append("id=").Append(Esc(item.Id)).Append('\n')
              .Append("caso=").Append(Esc(item.Caso)).Append('\n')
              .Append("entregador=").Append(Esc(item.Entregador)).Append('\n')
              .Append("motivo=").Append(Esc(item.Motivo)).Append('\n')
              .Append("acao=").Append(Esc(item.Acao)).Append('\n')
              .Append("copiado=").Append(item.Copied ? '1' : '0').Append('\n');
        }
        var path = ArquivoAbertos;
        var tmp = path + ".tmp";
        Directory.CreateDirectory(PastaDiaria());
        File.WriteAllText(tmp, sb.ToString(), new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tmp, path, overwrite: true);
        avisoFalha = false;
    }

    /// <summary>Id único por atendimento (string, como no modelo JSON antigo).</summary>
    public static string NovoId() => Guid.NewGuid().ToString("N");

    void AvisoFalha(Exception ex)
    {
        if (avisoFalha) return; // não vira spam de janelas a cada tecla
        avisoFalha = true;
        try
        {
            MessageBox.Show($"Não foi possível gravar o registro em {PastaDiaria()}:\n{ex.Message}",
                "DarkMacro · Registro Sales", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch { }
    }

    // ---------------- diário (TXT por dia) ----------------

    /// <summary>Anexa o caso a Registro\dd-MM-yyyy.txt ao lado do executável
    /// (um arquivo por dia). Falha de gravação vira aviso — nunca silenciosa.</summary>
    public void AnexarDiario(Atendimento item)
    {
        try
        {
            var dir = PastaDiaria();
            Directory.CreateDirectory(dir);
            var arquivo = Path.Combine(dir, $"{DateTime.Now:dd-MM-yyyy}.txt");
            // "Horário: hh:mm" vai como ÚLTIMA linha do bloco — fora do texto
            // que vai para a área de transferência (Format não muda), mas o
            // histórico consegue mostrar a hora real da finalização
            File.AppendAllText(arquivo,
                RegistroFormatter.Format(item).TrimEnd() +
                $"\nHorário: {DateTime.Now:HH:mm}\n\n",
                new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            avisoFalha = false;
        }
        catch (Exception ex) { AvisoFalha(ex); }
    }

    /// <summary>Lê os casos do TXT diário do dia informado
    /// (Registro\dd-MM-yyyy.txt ao lado do executável). O mais novo vem primeiro.</summary>
    public List<AtendimentoHistorico> LerDiario(DateTime dia)
    {
        var lista = new List<AtendimentoHistorico>();
        var path = Path.Combine(PastaDiaria(), $"{dia:dd-MM-yyyy}.txt");
        string original;
        try
        {
            if (!File.Exists(path)) return lista;
            original = File.ReadAllText(path);
        }
        catch { return lista; }

        var blocos = Regex.Split(original.Replace("\r\n", "\n").Trim(), "\\n{2,}(?=N° do pedido:)");
        foreach (var bloco in blocos)
        {
            var item = ParseBlocoDiario(bloco, dia.Date);
            if (item != null) lista.Add(item);
        }
        lista.Reverse(); // o arquivo cresce do mais antigo para o mais novo
        return lista;
    }

    /// <summary>Interpreta um bloco "N° do pedido: …" do TXT diário.
    /// Linhas de continuação (campos multilinha) pertencem ao último rótulo visto.</summary>
    /// <summary>"Horário: hh:mm" só vale como horário do registro quando é a
    /// ÚLTIMA linha não-vazia do bloco — dentro do texto do atendimento uma
    /// linha igual continua sendo conteúdo do usuário.</summary>
    static bool EhLinhaHorario(string linha, out TimeSpan hora)
    {
        hora = default;
        var t = linha.Trim();
        return t.StartsWith("Horário:", StringComparison.Ordinal) &&
               TimeSpan.TryParseExact(t["Horário:".Length..].Trim(), "hh\\:mm",
                   System.Globalization.CultureInfo.InvariantCulture, out hora);
    }

    /// <summary>Remove a linha de horário que NÓS gravamos no fim do bloco —
    /// usada para comparar o bloco com o texto do Format na exclusão.</summary>
    static string SemHorarioFinal(string bloco)
    {
        var linhas = bloco.Replace("\r\n", "\n").Split('\n').ToList();
        for (int i = linhas.Count - 1; i >= 0; i--)
        {
            if (linhas[i].Trim().Length == 0) continue;
            if (EhLinhaHorario(linhas[i], out _)) linhas.RemoveAt(i);
            break; // só a última linha não-vazia pode ser o horário gravado
        }
        return string.Join("\n", linhas).Trim();
    }

    static AtendimentoHistorico? ParseBlocoDiario(string bloco, DateTime dia)
    {
        var item = new AtendimentoHistorico { FinishedAt = dia, Id = NovoId() };
        var linhas = bloco.Replace("\r\n", "\n").Split('\n').ToList();
        // registros novos trazem "Horário: hh:mm" na última linha; registros
        // antigos não têm — nesses FinishedAt fica 00:00 e a UI mostra só a data
        for (int i = linhas.Count - 1; i >= 0; i--)
        {
            if (linhas[i].Trim().Length == 0) continue;
            if (EhLinhaHorario(linhas[i], out var hora))
            {
                item.FinishedAt = dia.Date + hora;
                linhas.RemoveAt(i);
            }
            break;
        }
        string? campo = null;
        bool started = false;
        foreach (var bruta in linhas)
        {
            var linha = bruta.TrimEnd();
            if (linha.StartsWith("N° do pedido:", StringComparison.Ordinal)) { item.Caso = DepoisDoRotulo(linha); campo = "caso"; started = true; }
            else if (linha.StartsWith("Nome do entregador:", StringComparison.Ordinal)) { item.Entregador = DepoisDoRotulo(linha); campo = "nome"; }
            else if (linha.StartsWith("Motivo do contato:", StringComparison.Ordinal)) { item.Motivo = DepoisDoRotulo(linha); campo = "motivo"; }
            else if (linha.StartsWith("Ação tomada:", StringComparison.Ordinal)) { item.Acao = DepoisDoRotulo(linha); campo = "acao"; }
            else if (campo != null && linha.Trim().Length > 0)
            {
                // continuação de campo multilinha (o "Ação tomada" é o caso comum)
                var extra = "\n" + linha;
                if (campo == "caso") item.Caso += extra;
                else if (campo == "nome") item.Entregador += extra;
                else if (campo == "motivo") item.Motivo += extra;
                else item.Acao += extra;
            }
        }
        return started ? item : null;
    }

    static string DepoisDoRotulo(string linha)
    {
        int i = linha.IndexOf(':');
        return i < 0 ? "" : linha[(i + 1)..].TrimStart();
    }

    /// <summary>Dias com registro: união dos FinishedAt do histórico em
    /// memória com os arquivos dd-MM-yyyy.txt existentes na pasta Registro.</summary>
    public HashSet<DateTime> DiasComRegistro(IEnumerable<AtendimentoHistorico> history)
    {
        var dias = new HashSet<DateTime>();
        try { foreach (var h in history) dias.Add(h.FinishedAt.Date); } catch { }
        try
        {
            var dir = PastaDiaria();
            foreach (var file in Directory.EnumerateFiles(dir, "*.txt"))
                if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), "dd-MM-yyyy",
                    System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date))
                    dias.Add(date.Date);
        }
        catch { }
        return dias;
    }

    /// <summary>Exclui itens do histórico: tira da memória da sessão e
    /// reescreve os TXT dos dias afetados. Em falha, restaura a memória.</summary>
    public void ExcluirHistoricos(IReadOnlyCollection<AtendimentoHistorico> items)
    {
        if (State == null) throw new InvalidOperationException("O histórico não está carregado.");
        var removed = new List<AtendimentoHistorico>();
        try
        {
            foreach (var item in items)
            {
                var match = State.History.FirstOrDefault(h => h.FinishedAt.Date == item.FinishedAt.Date &&
                    RegistroFormatter.Format(h) == RegistroFormatter.Format(item));
                if (match != null) { State.History.Remove(match); removed.Add(match); }
            }
            foreach (var group in items.GroupBy(i => i.FinishedAt.Date))
                ExcluirDoDiario(group.Key, group.Select(RegistroFormatter.Format).ToList());
        }
        catch
        {
            State.History.InsertRange(0, removed);
            throw;
        }
    }

    static void ExcluirDoDiario(DateTime data, List<string> registros)
    {
        string dir = PastaDiaria();
        string path = Path.Combine(dir, $"{data:dd-MM-yyyy}.txt");
        if (!File.Exists(path)) return;
        string original = File.ReadAllText(path).Replace("\r\n", "\n");
        var blocks = Regex.Split(original.Trim(), "\\n{2,}(?=N° do pedido:)").ToList();
        foreach (var registro in registros)
        {
            string target = registro.Replace("\r\n", "\n").Trim();
            // blocos novos terminam com "Horário: hh:mm" — ignora essa linha
            // na comparação para a exclusão continuar achando o registro
            int index = blocks.FindIndex(block => SemHorarioFinal(block) == target);
            if (index < 0) throw new IOException($"O atendimento de {data:dd/MM/yyyy} não foi localizado no TXT diário; o histórico foi mantido para evitar exclusão parcial.");
            blocks.RemoveAt(index);
        }
        if (blocks.Count == 0) { File.Delete(path); return; }
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, string.Join("\n\n", blocks) + "\n\n",
            new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>Corta o histórico nos limites: 200 registros e 30 dias.</summary>
    public static void PodarHistorico(List<AtendimentoHistorico> history)
    {
        var limite = DateTime.Now - MaxIdadeHistorico;
        history.RemoveAll(h => h.FinishedAt < limite);
        if (history.Count > MaxHistorico)
            history.RemoveRange(MaxHistorico, history.Count - MaxHistorico); // remove os mais antigos (fim da lista)
    }
}
