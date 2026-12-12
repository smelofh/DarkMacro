using System.Text.Json;

namespace RegistroSales;

/// <summary>
/// Salva/carrega tudo em %APPDATA%\RegistroSales\registro.json.
/// Gravação atômica (arquivo temporário + substituição) e cópia .bak se o
/// JSON estiver corrompido. Autosave com debounce de ~500 ms.
/// </summary>
internal sealed class RegistroStorage
{
    public const int MaxHistorico = 200;          // máximo de registros no histórico
    public static readonly TimeSpan MaxIdadeHistorico = TimeSpan.FromDays(30);

    static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };

    readonly string pasta;
    readonly string arquivo;
    readonly System.Windows.Forms.Timer debounce;

    /// <summary>Estado vinculado — permite salvar sem receber o state de novo.</summary>
    public RegistroSalesState? State;

    public RegistroStorage()
    {
        pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RegistroSales");
        arquivo = Path.Combine(pasta, "registro.json");
        // Timer precisa de thread de UI — criado aqui, usado só na thread da interface.
        debounce = new System.Windows.Forms.Timer { Interval = 500 };
        debounce.Tick += (_, _) => { debounce.Stop(); SalvarAgora(); };
    }

    /// <summary>Vincula o estado uma vez (feito pelo painel da aba).</summary>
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
        try { if (State != null) Salvar(State); } catch { /* nunca derrubar o app por causa do autosave */ }
    }

    /// <summary>Carrega o estado salvo; JSON corrompido vira .bak e começa limpo.</summary>
    public void Carregar(RegistroSalesState state)
    {
        try
        {
            if (!File.Exists(arquivo)) return;
            string json = File.ReadAllText(arquivo);
            var dados = JsonSerializer.Deserialize<Persistido>(json);
            if (dados == null) { Backup(); return; }
            state.Open.Clear(); state.Open.AddRange(dados.Open ?? new());
            state.History.Clear(); state.History.AddRange(dados.History ?? new());
            state.ActiveIndex = Math.Clamp(dados.ActiveIndex, 0, Math.Max(0, state.Open.Count - 1));
            state.AlwaysOnTop = dados.AlwaysOnTop;
            state.WindowX = dados.WindowX; state.WindowY = dados.WindowY;
            state.WindowW = dados.WindowW; state.WindowH = dados.WindowH;
            foreach (var a in state.Open) if (string.IsNullOrEmpty(a.Id)) a.Id = NovoId();
            foreach (var h in state.History) if (string.IsNullOrEmpty(h.Id)) h.Id = NovoId();
            if (state.Open.Count == 0) state.Open.Add(new Atendimento { Id = NovoId() });
        }
        catch
        {
            Backup();
        }
    }

    void Backup()
    {
        try { if (File.Exists(arquivo)) File.Copy(arquivo, arquivo + ".bak", overwrite: true); } catch { }
    }

    void Salvar(RegistroSalesState state)
    {
        Directory.CreateDirectory(pasta);
        var dados = new Persistido
        {
            Version = 1,
            Open = state.Open.ToList(),
            History = state.History.ToList(),
            ActiveIndex = state.ActiveIndex,
            AlwaysOnTop = state.AlwaysOnTop,
            WindowX = state.WindowX, WindowY = state.WindowY,
            WindowW = state.WindowW, WindowH = state.WindowH,
        };
        string json = JsonSerializer.Serialize(dados, JsonOpts);
        string tmp = arquivo + ".tmp";
        File.WriteAllText(tmp, json, System.Text.Encoding.UTF8);
        File.Move(tmp, arquivo, overwrite: true); // atômico: nunca deixa JSON pela metade
    }

    public static string NovoId() => Guid.NewGuid().ToString("N");

    /// <summary>Anexa o caso a Registro\dd-MM-yyyy.txt ao lado do executável (um arquivo por dia).</summary>
    public void AnexarDiario(Atendimento a)
    {
        try
        {
            // pasta Registro ao lado do executável
            var dir = Path.Combine(AppContext.BaseDirectory, "Registro");
            Directory.CreateDirectory(dir);
            var arquivo = Path.Combine(dir, $"{DateTime.Now:dd-MM-yyyy}.txt");
            File.AppendAllText(arquivo, RegistroFormatter.Format(a) + "\n\n",
                new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch { /* nunca derrubar o app por causa do txt diário */ }
    }

    /// <summary>
    /// Lê os casos do TXT diário de HOJE (Registro\dd-MM-yyyy.txt ao lado do
    /// executável). O arquivo é gravado na hora do "Finalizar", então sobrevive
    /// mesmo se o app for encerrado antes do autosave do JSON.
    /// </summary>
    public List<AtendimentoHistorico> LerDiario(DateTime data)
    {
        var lista = new List<AtendimentoHistorico>();
        try
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "Registro");
            var arquivo = Path.Combine(dir, $"{data:dd-MM-yyyy}.txt");
            if (!File.Exists(arquivo)) return lista;
            var quando = File.GetLastWriteTime(arquivo);
            string conteudo = File.ReadAllText(arquivo).Replace("\r\n", "\n");
            var blocos = System.Text.RegularExpressions.Regex.Split(conteudo.Trim(), "\\n{2,}(?=N° do pedido:)");
            foreach (var bloco in blocos.Reverse())
            {
                string caso = "", nome = "", motivo = "", acao = "", campo = "";
                foreach (var bruta in bloco.Replace("\r\n", "\n").Split('\n'))
                {
                    var linha = bruta.TrimEnd();
                    if (linha.StartsWith("N° do pedido:")) { caso = DepoisDoRotulo(linha); campo = "caso"; }
                    else if (linha.StartsWith("Nome do entregador:")) { nome = DepoisDoRotulo(linha); campo = "nome"; }
                    else if (linha.StartsWith("Motivo do contato:")) { motivo = DepoisDoRotulo(linha); campo = "motivo"; }
                    else if (linha.StartsWith("Ação tomada:")) { acao = DepoisDoRotulo(linha); campo = "acao"; }
                    else if (campo.Length > 0)
                    {
                        switch (campo)
                        {
                            case "motivo": motivo += "\n" + linha; break;
                            case "acao": acao += "\n" + linha; break;
                        }
                    }
                }
                if (caso.Length + nome.Length + motivo.Length + acao.Length > 0)
                    lista.Add(new AtendimentoHistorico
                    {
                        Id = NovoId(), FinishedAt = quando,
                        Caso = caso, Entregador = nome, Motivo = motivo, Acao = acao
                    });
            }
        }
        catch { /* arquivo em uso/ausente: histórico do dia simplesmente vazio */ }
        return lista;
    }

    public HashSet<DateTime> DiasComRegistro(IEnumerable<AtendimentoHistorico> history)
    {
        var dias = history.Select(h => h.FinishedAt.Date).ToHashSet();
        try
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "Registro");
            if (Directory.Exists(dir))
                foreach (var file in Directory.EnumerateFiles(dir, "*.txt"))
                    if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), "dd-MM-yyyy",
                        System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date))
                        dias.Add(date.Date);
        }
        catch { }
        return dias;
    }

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
            Salvar(State);
            foreach (var group in items.GroupBy(i => i.FinishedAt.Date))
                ExcluirDoDiario(group.Key, group.Select(RegistroFormatter.Format).ToList());
        }
        catch
        {
            State.History.InsertRange(0, removed);
            try { Salvar(State); } catch { }
            throw;
        }
    }

    static void ExcluirDoDiario(DateTime data, List<string> registros)
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "Registro");
        string path = Path.Combine(dir, $"{data:dd-MM-yyyy}.txt");
        if (!File.Exists(path)) return;
        string original = File.ReadAllText(path).Replace("\r\n", "\n");
        var blocks = System.Text.RegularExpressions.Regex.Split(original.Trim(), "\\n{2,}(?=N° do pedido:)").ToList();
        foreach (var registro in registros)
        {
            string target = registro.Replace("\r\n", "\n").Trim();
            int index = blocks.FindIndex(block => block.Trim() == target);
            if (index < 0) throw new IOException($"O atendimento de {data:dd/MM/yyyy} não foi localizado no TXT diário; o histórico foi mantido para evitar exclusão parcial.");
            blocks.RemoveAt(index);
        }
        if (blocks.Count == 0) { File.Delete(path); return; }
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, string.Join("\n\n", blocks) + "\n\n",
            new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temporary, path, overwrite: true);
    }

    static string DepoisDoRotulo(string linha)
    {
        int i = linha.IndexOf(':');
        return i < 0 ? "" : linha[(i + 1)..].TrimStart();
    }

    /// <summary>Corta o histórico nos limites: 200 registros e 30 dias.</summary>
    public static void PodarHistorico(List<AtendimentoHistorico> history)
    {
        var limite = DateTime.Now - MaxIdadeHistorico;
        history.RemoveAll(h => h.FinishedAt < limite);
        if (history.Count > MaxHistorico)
            history.RemoveRange(MaxHistorico, history.Count - MaxHistorico); // remove os mais antigos (fim da lista)
    }

    sealed class Persistido
    {
        public int Version { get; set; } = 1;
        public List<Atendimento> Open { get; set; } = new();
        public List<AtendimentoHistorico> History { get; set; } = new();
        public int ActiveIndex { get; set; }
        public bool AlwaysOnTop { get; set; }
        public int WindowX { get; set; } = -1;
        public int WindowY { get; set; } = -1;
        public int WindowW { get; set; }
        public int WindowH { get; set; }
    }
}
