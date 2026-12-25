namespace TzOrbity;

public enum AgentState { Offline, Idle, Working, NeedsInput, Done, Unavailable }

public record AgentEvent(string AgentId, string? State, string? Message, double? Progress, double? UsageSession, double? UsageWeekly);

public class AgentStatus
{
    public string Id = "", Name = "", Letter = "", ColorHex = "#888888";
    public AgentState State = AgentState.Offline;
    public string Message = "";
    public string Note = "";                 // origem/limitação da informação, mostrada na interface
    public double? Progress;                 // 0..100, só se o agente informar
    public double? UsageSession;             // 0..100, só se uma fonte real informar
    public double? UsageWeekly;
    public DateTime Updated = DateTime.Now;
}

/// <summary>Resultado de uma sondagem de um provedor.</summary>
/// <param name="At">Momento (UTC) do último passo conhecido, quando a fonte informa.</param>
public record Probe(AgentState State, string Message, string Note, DateTime? At = null);

/// <summary>Cada provedor é um adaptador independente: basta implementar esta interface e registrá-lo no AgentMonitor.</summary>
public interface IAgentAdapter
{
    string Id { get; }
    string Name { get; }
    string Letter { get; }
    string ColorHex { get; }
    bool NeedsNetwork { get; }
    Task<Probe> PollAsync();
}

/// <summary>Detecta se o programa está aberto pelo nome do processo.</summary>
public class ProcessAdapter : IAgentAdapter
{
    readonly string[] _names;
    public string Id { get; }
    public string Name { get; }
    public string Letter { get; }
    public string ColorHex { get; }
    public virtual bool NeedsNetwork => false;

    public ProcessAdapter(string id, string name, string letter, string color, params string[] processNames)
    { Id = id; Name = name; Letter = letter; ColorHex = color; _names = processNames; }

    protected bool IsRunning() => _names.Any(n =>
    {
        var found = Process.GetProcessesByName(n);
        foreach (var p in found) p.Dispose();
        return found.Length > 0;
    });

    public virtual Task<Probe> PollAsync() => Task.FromResult(IsRunning()
        ? new Probe(AgentState.Idle, "Aberto", "Detectado pelo processo. Para ver o andamento, conecte em Configurações, Integrações.")
        : new Probe(AgentState.Offline, "Não está em execução", ""));
}

/// <summary>
/// Codex: processo + hora da última gravação das sessões (~/.codex/sessions/ano/mês/dia). O conteúdo não é lido: a hora só diz que
/// ele voltou a andar depois de um pedido de permissão, ou que ainda trabalha num pedido longo.
/// </summary>
public sealed class CodexAdapter : ProcessAdapter
{
    readonly string _root;
    public CodexAdapter() : this(Path.Combine(Path.GetDirectoryName(AgentHooks.Codex.FilePath)!, "sessions")) { }
    internal CodexAdapter(string root) : base("codex", "OpenAI Codex", "X", "#10A37F", "codex") => _root = root;

    public override async Task<Probe> PollAsync()
    {
        var probe = await base.PollAsync();
        return probe.State == AgentState.Offline ? probe : probe with { At = LastWrite(DateTime.Now) };
    }

    /// <summary>Null com mais de uma sessão ativa: não dá para saber qual delas pediu permissão.</summary>
    internal DateTime? LastWrite(DateTime now)
    {
        DateTime? last = null;
        try
        {
            for (int back = 0; back < 3; back++)
            {
                var day = now.AddDays(-back);
                string dir = Path.Combine(_root, $"{day:yyyy}", $"{day:MM}", $"{day:dd}");
                if (!Directory.Exists(dir)) continue;
                foreach (var file in new DirectoryInfo(dir).EnumerateFiles("*.jsonl"))
                {
                    if (now.ToUniversalTime() - file.LastWriteTimeUtc > TimeSpan.FromHours(1)) continue;
                    if (last != null) return null;
                    last = file.LastWriteTimeUtc;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        return last;
    }
}

/// <summary>Claude Code: processo + leitura do fim dos arquivos de sessão (~/.claude/projects). Hooks dão o estado exato.</summary>
public sealed class ClaudeCodeAdapter : ProcessAdapter
{
    const string SessionNote = "Lido da sessão local do Claude Code. Pedidos de permissão só aparecem com hooks.";
    const int MinGapMs = 700;
    static readonly TimeSpan Forget = TimeSpan.FromHours(1);

    sealed class Session
    {
        public required ClaudeSession.Tail Tail;
        public long Size = -1;
        public DateTime Write;
        public ClaudeSession.Snapshot Snapshot;
        public AgentState? Last;
    }

    readonly string _root;
    readonly object _gate = new();   // watcher: criado no pool, solto na UI
    /// <summary>Conclusões e perguntas de cada sessão, uma vez cada. O cartão mostra só a mais importante.</summary>
    internal readonly System.Collections.Concurrent.ConcurrentQueue<(AgentState State, string Message)> Notices = new();
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _changed = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Session> _sessions = new(StringComparer.OrdinalIgnoreCase);   // só o PollAsync mexe
    FileSystemWatcher? _w;
    volatile bool _rescan = true;
    long _lastRefresh = -MinGapMs, _lastPulse = -MinGapMs;
    volatile bool _stopped;
    public void StopWatching()
    {
        lock (_gate) { _stopped = true; _w?.Dispose(); _w = null; Pulse = null; }
    }
    public event Action? Pulse;

    public ClaudeCodeAdapter() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "projects")) { }
    internal ClaudeCodeAdapter(string root) : base("claude", "Claude Code", "C", "#D97757", "claude") => _root = root;

    public void StartWatching()
    {
        lock (_gate)
        try
        {
            if (_stopped || _w != null || !Directory.Exists(_root)) return;
            _w = new FileSystemWatcher(_root, "*.jsonl") { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
            _w.Changed += (_, e) => OnFile(e.FullPath);
            _w.Created += (_, e) => OnFile(e.FullPath);
            _w.Renamed += (_, e) => OnFile(e.FullPath);
            _w.Error += (_, _) => _rescan = true;    // eventos perdidos: a próxima sondagem varre de novo
            _w.EnableRaisingEvents = true;
        }
        catch (Exception e) { Log.Write(e); }
    }

    // Só <pasta>/<guid>.jsonl: os arquivos de subagentes ficam mais fundo.
    void OnFile(string path)
    {
        if (!path.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase) ||
            Path.GetRelativePath(_root, path).Split(Path.DirectorySeparatorChar).Length != 2) return;
        _changed[path] = 0;
        long now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _lastPulse) < MinGapMs) return;   // o timer do monitor cobre a última mudança
        Interlocked.Exchange(ref _lastPulse, now);
        Pulse?.Invoke();
    }

    public override Task<Probe> PollAsync()
    {
        bool running = IsRunning();
        var now = DateTime.UtcNow;
        try { Refresh(now); }
        catch (Exception e) { Log.Write(e); }

        ClaudeSession.Reading? best = null;
        DateTime bestWrite = default, lastWrite = default;
        DateTime? bestAt = null;
        int bestRank = 0, alive = 0;
        foreach (var s in _sessions.Values)
        {
            if (s.Write > lastWrite) lastWrite = s.Write;
            if (!s.Snapshot.Found || now - s.Write > Forget) continue;
            var r = ClaudeSession.Evaluate(s.Snapshot, s.Write, now);
            // Ocioso -> concluído também conta: um pedido curto cabe inteiro entre duas sondagens.
            if (s.Last != null && r.State != s.Last && (r.State is AgentState.Done or AgentState.NeedsInput))
                Notices.Enqueue((r.State, Tell(r)));
            s.Last = r.State;
            alive++;
            int rank = Rank(r.State, now - s.Write);
            if (best != null && (rank > bestRank || rank == bestRank && s.Write <= bestWrite)) continue;
            (best, bestRank, bestWrite, bestAt) = (r, rank, s.Write, s.Snapshot.At);
        }

        // Instalado pelo npm o processo se chama "node": uma sessão no meio de um passo vale por mais tempo.
        double grace = best?.State is AgentState.Working or AgentState.NeedsInput ? 120 : 8;
        if (!running && (now - lastWrite).TotalSeconds >= grace)
            return Task.FromResult(new Probe(AgentState.Offline, "Não está em execução", ""));
        if (best is { } reading)
            return Task.FromResult(new Probe(reading.State, Tell(reading), SessionNote, alive == 1 ? bestAt : null));
        return Task.FromResult(running
            ? new Probe(AgentState.Idle, "Aberto", "Estado exato disponível via hooks (veja o README).")
            : new Probe(AgentState.Offline, "Não está em execução", ""));
    }

    static string Tell(ClaudeSession.Reading r) => r.Project.Length > 0 ? $"{r.Message} · {r.Project}" : r.Message;

    // Calada há mais de 5 min, a sessão pode ter sido abandonada: não encobre outra que está viva.
    static int Rank(AgentState s, TimeSpan silence) => s switch
    {
        AgentState.NeedsInput => silence.TotalMinutes < 5 ? 0 : 3,
        AgentState.Working => silence.TotalMinutes < 5 ? 1 : 4,
        AgentState.Done => 2,
        _ => 5
    };

    void Refresh(DateTime now)
    {
        long tick = Environment.TickCount64;
        if (tick - _lastRefresh < MinGapMs) return;
        _lastRefresh = tick;

        // Claude Code instalado (ou aberto pela primeira vez) com a ilha já rodando.
        bool there = Directory.Exists(_root);
        if (!there) lock (_gate) { _w?.Dispose(); _w = null; }
        else if (_w == null && !_stopped) { StartWatching(); _rescan = true; }
        if (_rescan)
        {
            _rescan = false;
            if (there)
                foreach (var dir in Directory.EnumerateDirectories(_root))
                    try
                    {
                        foreach (var file in Directory.EnumerateFiles(dir, "*.jsonl"))
                            if (now - File.GetLastWriteTimeUtc(file) <= Forget) _changed[file] = 0;
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // uma pasta não impede as outras
        }
        foreach (var path in _changed.Keys)
            if (_changed.TryRemove(path, out _)) _sessions.TryAdd(path, new Session { Tail = new(path) });

        // Confere também as já conhecidas, caso o watcher não avise de uma escrita.
        foreach (var (path, s) in _sessions.ToList())
        {
            var file = new FileInfo(path);
            if (!file.Exists || now - file.LastWriteTimeUtc > Forget) { _sessions.Remove(path); continue; }
            long size = file.Length;
            var write = file.LastWriteTimeUtc;
            if (size == s.Size && write == s.Write) continue;
            if (!s.Tail.Read()) continue;   // tenta de novo na próxima
            s.Snapshot = s.Tail.Now;
            s.Size = size;
            s.Write = write;
        }
    }
}

/// <summary>Servidores locais compatíveis com HTTP (Ollama, LM Studio, endpoints personalizados).</summary>
public class HttpAdapter : IAgentAdapter
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMilliseconds(900), MaxResponseContentBufferSize = 4 << 20 };
    readonly string _url;
    readonly Func<JsonElement, string?> _describe;
    public string Id { get; }
    public string Name { get; }
    public string Letter { get; }
    public string ColorHex { get; }
    public bool NeedsNetwork => true;

    public HttpAdapter(string id, string name, string letter, string color, string url, Func<JsonElement, string?> describe)
    { Id = id; Name = name; Letter = letter; ColorHex = color; _url = url; _describe = describe; }

    public async Task<Probe> PollAsync()
    {
        try
        {
            var sw = Stopwatch.StartNew();
            using var resp = await Http.GetAsync(_url);
            if (!resp.IsSuccessStatusCode)
                return new Probe(AgentState.Unavailable, $"Respondeu HTTP {(int)resp.StatusCode}", _url);
            string body = await resp.Content.ReadAsStringAsync();
            string? detail = null;
            try { using var doc = JsonDocument.Parse(body); detail = _describe(doc.RootElement.Clone()); } catch { }
            return new Probe(AgentState.Idle, detail ?? $"Online ({sw.ElapsedMilliseconds} ms)", "Servidor acessível. Estado de geração em andamento não é exposto pela API.");
        }
        catch { return new Probe(AgentState.Offline, "Servidor não encontrado", _url); }
    }

    public static string? Models(JsonElement root, string arrayName, string nameProp)
    {
        if (!root.TryGetProperty(arrayName, out var arr) || arr.ValueKind != JsonValueKind.Array) return null;
        var names = arr.EnumerateArray().Select(m => m.TryGetProperty(nameProp, out var n) ? n.GetString() : null).Where(n => n != null).ToList();
        return names.Count == 0 ? "Online, nenhum modelo carregado" : "Modelos: " + string.Join(", ", names.Take(2)) + (names.Count > 2 ? $" +{names.Count - 2}" : "");
    }
}

public sealed class AgentMonitor
{
    readonly List<IAgentAdapter> _adapters = new();
    readonly Dictionary<string, AgentStatus> _status = new();
    readonly Dictionary<string, (AgentState state, string msg, DateTime at)> _hook = new();
    readonly Dictionary<string, (bool w80, bool w95)> _alerts = new();
    readonly Dictionary<string, (AgentState state, DateTime at)> _passive = new();   // avisos já dados sem hook
    int _pulsePending;
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromSeconds(2) };
    int _tick;
    bool _busy, _suspended, _started, _stopped;

    /// <summary>Modo jogo: para as sondagens periódicas; eventos de hook continuam chegando.</summary>
    public void Suspend() { _suspended = true; _t.Stop(); }
    public void Resume()
    {
        if (_stopped || !_suspended) return;
        _suspended = false;
        if (_adapters.Count == 0) return;
        if (!_t.IsEnabled) _t.Start();
        _ = PollAsync();
    }
    ClaudeCodeAdapter? _claude;
    public void Stop()
    {
        if (!_started || _stopped) return;
        _stopped = true;
        _t.Stop();
        _claude?.StopWatching();
        Hub.AgentEventRaised -= OnEvent;
    }

    public event Action? Changed;
    internal IReadOnlyList<AgentStatus>? Fixture;   // harness (--demo)
    public IReadOnlyList<AgentStatus> Statuses => Fixture ?? _adapters.Select(a => _status[a.Id]).ToList();

    public AgentStatus? Attention => Statuses.FirstOrDefault(s => s.State == AgentState.NeedsInput);
    public AgentStatus? Working => Statuses.FirstOrDefault(s => s.State == AgentState.Working);

    public void Start()
    {
        if (_started || _stopped) return;
        _started = true;
        _claude = new ClaudeCodeAdapter();
        _claude.StartWatching();
        _claude.Pulse += OnPulse;
        _adapters.Add(_claude);
        _adapters.Add(new CodexAdapter());
        _adapters.Add(new ProcessAdapter("cursor", "Cursor", "▲", "#C9C9C9", "Cursor"));
        _adapters.Add(new HttpAdapter("ollama", "Ollama", "O", "#E5E5E5", "http://localhost:11434/api/ps",
            r => HttpAdapter.Models(r, "models", "name")));
        _adapters.Add(new HttpAdapter("lmstudio", "LM Studio", "L", "#7B61FF", "http://localhost:1234/v1/models",
            r => HttpAdapter.Models(r, "data", "id")));
        foreach (var e in Settings.Current.Endpoints.Where(e => !string.IsNullOrWhiteSpace(e.Url)))
            _adapters.Add(new HttpAdapter("custom:" + e.Name + (_adapters.Any(a => a.Id == "custom:" + e.Name) ? "#" + _adapters.Count : ""), string.IsNullOrWhiteSpace(e.Name) ? e.Url : e.Name, "◆", "#5AC8FA", e.Url, _ => null));

        foreach (var a in _adapters)
            _status[a.Id] = new AgentStatus { Id = a.Id, Name = a.Name, Letter = a.Letter, ColorHex = a.ColorHex };

        Hub.AgentEventRaised += OnEvent;
        _t.Tick += async (_, _) => await PollAsync();
        if (!_suspended) _t.Start();
        _ = PollAsync();
    }

    // Chega da thread do watcher: no máximo uma sondagem pendente no Dispatcher.
    void OnPulse()
    {
        if (Interlocked.Exchange(ref _pulsePending, 1) == 1) return;
        Application.Current?.Dispatcher.InvokeAsync(async () =>
        {
            Interlocked.Exchange(ref _pulsePending, 0);
            try { await PollAsync(); }
            catch (Exception e) { Log.Write(e); }
        });
    }

    async Task PollAsync()
    {
        if (_busy || _suspended) return;
        _busy = true;
        _tick++;
        bool changed = false;
        try
        {
            foreach (var a in _adapters)
            {
                if (a.NeedsNetwork && _tick % 3 != 1) continue;   // HTTP a cada ~6 s, processos a cada 2 s
                var p = await Task.Run(a.PollAsync);
                var st = _status[a.Id];
                var (state, msg) = Merge(a.Id, p);
                if (a is ClaudeCodeAdapter claude) DrainNotices(claude, st);   // depois do Merge: um hook vencido não cala o aviso
                bool hooked = _hook.ContainsKey(a.Id);
                string note = hooked ? HookNote : p.Note;
                if (st.State != state || st.Message != msg || st.Note != note)
                {
                    st.State = state; st.Message = msg; st.Note = note; st.Updated = DateTime.Now;
                    changed = true;
                }
            }
        }
        catch (Exception e) { Log.Write(e); }
        finally { _busy = false; }
        if (changed) Changed?.Invoke();
        _t.Interval = Working != null ? TimeSpan.FromSeconds(1) : TimeSpan.FromSeconds(2);
    }

    void DrainNotices(ClaudeCodeAdapter claude, AgentStatus st)
    {
        while (claude.Notices.TryDequeue(out var n))
        {
            if (_hook.ContainsKey(claude.Id)) continue;   // com hook, é ele quem avisa
            _passive[claude.Id] = (n.State, DateTime.Now);
            Notify(st.Name, n.State, n.Message);
        }
    }

    const string HookNote = "Estado informado por hook (exato).";

    static void Notify(string name, AgentState state, string msg)
    {
        if (state == AgentState.NeedsInput) Hub.Notify(name, "Precisa da sua ação", msg, true);
        else if (state == AgentState.Done) Hub.Notify(name, "Tarefa concluída", msg, false);
    }

    // Eventos de hook têm prioridade sobre a detecção passiva.
    (AgentState, string) Merge(string id, Probe polled)
    {
        if (_hook.TryGetValue(id, out var h))
        {
            if (Keep(id, h.state, h.at.ToUniversalTime(), polled.At, DateTime.UtcNow)) return (h.state, h.msg);
            _hook.Remove(id);
            // Permissão respondida: o Claude mostra o passo atual pela sessão; o Codex só diz que voltou a trabalhar.
            if (h.state == AgentState.NeedsInput && id == "codex" && polled.At > h.at.ToUniversalTime().AddSeconds(2))
            {
                _hook[id] = (AgentState.Working, Busy, DateTime.Now);
                return (AgentState.Working, Busy);
            }
        }
        return (polled.State, polled.Message);
    }

    const string Busy = "Trabalhando…";

    /// <summary>Por quanto tempo um aviso de hook vale. <paramref name="step"/>: último passo visto na sessão (UTC).</summary>
    internal static bool Keep(string id, AgentState state, DateTime at, DateTime? step, DateTime now)
    {
        double age = (now - at).TotalSeconds;
        return state switch
        {
            AgentState.Working => age < 600 || step is { } s && (now - s).TotalSeconds < 120,
            // Respondido: a sessão (se for a única; o hook não diz de qual veio) já deu outro passo depois do aviso.
            // Só o Claude tem a sessão lida por inteiro; nos outros, um pedido esquecido some antes.
            AgentState.NeedsInput => age < (id == "claude" ? 3600 : 600) && !(step > at.AddSeconds(2)),
            AgentState.Done => age < 45,
            _ => false
        };
    }

    void OnEvent(AgentEvent e)
    {
        if (!_status.TryGetValue(e.AgentId, out var st)) return;
        var state = ParseState(e.State);
        if (state != null)
        {
            string msg = e.Message ?? state switch
            {
                AgentState.Working => Busy,
                AgentState.NeedsInput => "Precisa da sua ação",
                AgentState.Done => "Tarefa concluída",
                _ => "Ocioso"
            };
            // O Cursor pode avisar duas vezes do mesmo fim: pelo hook dele e pelo do Claude Code, que ele também roda.
            bool again = state == AgentState.Done && _hook.TryGetValue(e.AgentId, out var before) && before.state == state
                && (DateTime.Now - before.at).TotalSeconds < 3;
            _hook[e.AgentId] = (state.Value, msg, DateTime.Now);
            st.State = state.Value; st.Message = msg; st.Note = HookNote; st.Updated = DateTime.Now;
            // O hook pode chegar logo depois de a sessão já ter gerado o mesmo aviso.
            bool notified = _passive.Remove(e.AgentId, out var seen) && seen.state == state && (DateTime.Now - seen.at).TotalSeconds < 15;
            if (!notified && !again) Notify(st.Name, state.Value, msg);
            if (state != AgentState.Working) st.Progress = null;
        }
        if (e.Progress != null) st.Progress = Math.Clamp(e.Progress.Value, 0, 100);
        if (e.UsageSession != null || e.UsageWeekly != null) ApplyUsage(st, e);
        Changed?.Invoke();
    }

    static AgentState? ParseState(string? s) => s?.ToLowerInvariant() switch
    {
        "working" or "busy" => AgentState.Working,
        "needs_input" or "input" or "attention" => AgentState.NeedsInput,
        "done" or "finished" or "complete" => AgentState.Done,
        "idle" => AgentState.Idle,
        _ => null
    };

    void ApplyUsage(AgentStatus st, AgentEvent e)
    {
        double? old = st.UsageSession;
        if (e.UsageSession != null) st.UsageSession = Math.Clamp(e.UsageSession.Value, 0, 100);
        if (e.UsageWeekly != null) st.UsageWeekly = Math.Clamp(e.UsageWeekly.Value, 0, 100);
        _alerts.TryGetValue(st.Id, out var al);
        foreach (var (label, v) in new[] { ("sessão", st.UsageSession), ("semanal", st.UsageWeekly) })
        {
            if (v == null) continue;
            if (v >= 95 && !al.w95) { al.w95 = true; Hub.Notify(st.Name, $"Limite {label} quase esgotado", $"{v:0}% utilizado.", true); }
            else if (v >= 80 && !al.w80) { al.w80 = true; Hub.Notify(st.Name, $"Limite {label} próximo", $"{v:0}% utilizado.", false); }
        }
        if (old != null && st.UsageSession != null && old - st.UsageSession > 30)
        {
            al = (false, false);
            Hub.Notify(st.Name, "Limite de sessão renovado", $"Uso voltou para {st.UsageSession:0}%.", false);
        }
        _alerts[st.Id] = al;
    }
}
