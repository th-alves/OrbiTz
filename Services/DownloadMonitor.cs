namespace TzOrbity;

/// <summary>
/// Acompanha downloads em andamento na pasta configurada (Chrome/Edge/Brave: .crdownload · Firefox: .part · Opera: .opdownload).
///
/// IMPORTANTE (honestidade dos dados): a pasta não diz qual será o tamanho final do arquivo. Quem sabe é o navegador, e
/// <see cref="DownloadSize"/> pergunta a ele. Sem essa resposta não há porcentagem, e a ilha mostra só que está em andamento.
/// O fim só aparece quando o arquivo realmente termina.
/// </summary>
public sealed class DownloadMonitor
{
    static readonly string[] Extensions = { ".crdownload", ".part", ".opdownload", ".partial", ".download" };
    static readonly TimeSpan ActiveWindow = TimeSpan.FromSeconds(6), CompletionWindow = TimeSpan.FromSeconds(45);
    static readonly CultureInfo Br = new("pt-BR");
    static Dispatcher Ui => Application.Current.Dispatcher;

    sealed class Entry
    {
        public string Path = "";
        public long Size;
        public long Ts;                 // Stopwatch do último cálculo
        public double Speed;            // bytes/s (suavizada)
        public DateTime FirstSeen, LastGrowth;
        public long? Total;             // tamanho final, dito pelo navegador
        public int Asked;
    }

    readonly Dictionary<string, Entry> _e = new(StringComparer.OrdinalIgnoreCase);
    // O arquivo temporário pode desaparecer de uma varredura antes de o watcher conseguir abrir o final.
    readonly Dictionary<string, DateTime> _removed = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, DateTime> _finals = new(StringComparer.OrdinalIgnoreCase);
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromMilliseconds(700) };
    bool _busy;
    volatile bool _stopped;
    volatile string? _directory;
    int _idleScans, _failedScans, _wakeQueued;

    internal int Generation { get; private set; }
    internal bool IsIdle => _idleScans >= 4;

    public event Action? Changed;

    public int Count { get; private set; }
    public long TotalBytes { get; private set; }
    public double TotalSpeed { get; private set; }
    /// <summary>Tamanho final de tudo o que está baixando; null = falta o de algum.</summary>
    public long? Expected { get; private set; }
    /// <summary>Quanto já baixou (0 a 1); null = não dá para saber. Enquanto o arquivo não termina, não passa de 99%.</summary>
    public double? Progress => Expected is > 0 and var all ? Math.Min(.99, TotalBytes / (double)all) : null;
    internal Func<string, long?> SizeOf { get; set; } = DownloadSize.Of;
    public string FirstName { get; private set; } = "";
    /// <summary>Momento em que o último download terminou (para a barra "encher" e sumir).</summary>
    public DateTime FinishedAt { get; private set; } = DateTime.MinValue;
    public bool JustFinished => Count == 0 && (DateTime.UtcNow - FinishedAt).TotalSeconds < 1.8;
    public bool Active => Count > 0;

    public DownloadMonitor() { _t.Tick += OnTick; }

    void OnTick(object? sender, EventArgs e) => Scan();

    public void Stop()
    {
        _stopped = true;
        Reconfigure(null);
        _t.Tick -= OnTick;
    }

    // Só muda quando o watcher troca de pasta ou quando o progresso é ligado/desligado.
    internal bool Reconfigure(string? directory)
    {
        if (string.Equals(_directory, directory, StringComparison.OrdinalIgnoreCase)) return false;
        _directory = directory;
        Generation++;
        ResetTracking();
        return true;
    }

    /// <summary>Chamado pelos eventos do FileSystemWatcher (qualquer thread): liga a verificação periódica.</summary>
    public void Wake(CancellationToken token = default)
    {
        if (_stopped || token.IsCancellationRequested || _directory == null) return;
        void Run()
        {
            if (_stopped || token.IsCancellationRequested || _directory == null) return;
            EnsureRunning();
        }
        if (Ui.CheckAccess()) Run();
        else if (Interlocked.Exchange(ref _wakeQueued, 1) == 0)
            Ui.InvokeAsync(() => { Interlocked.Exchange(ref _wakeQueued, 0); Run(); });
    }

    /// <summary>Chamado quando o arquivo final apareceu na pasta (download concluído).</summary>
    public void Completed(string finalPath, string? oldPath = null, CancellationToken token = default)
    {
        if (_stopped || token.IsCancellationRequested || _directory == null) return;
        void Run()
        {
            if (_stopped || token.IsCancellationRequested || _directory == null) return;
            if (ApplyCompletion(finalPath, oldPath, DateTime.UtcNow)) EnsureRunning();
        }
        if (Ui.CheckAccess()) Run(); else Ui.InvokeAsync(Run);
    }

    void EnsureRunning()
    {
        if (_t.IsEnabled) return;
        _idleScans = _failedScans = 0;
        _t.Start();
        Scan();
    }

    static bool IsTemporary(string path) => Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    void Scan()
    {
        if (_stopped || _busy || _directory is not { } dir) return;
        int generation = Generation;
        _busy = true;
        _ = ScanAsync(dir, generation);
    }

    async Task ScanAsync(string dir, int generation)
    {
        try
        {
            // O navegador anota o tamanho segundos depois de criar o arquivo: insiste no começo e, sem resposta, de vez em quando.
            var ask = _e.Values.Where(e => e.Total == null && (e.Asked++ < 12 || e.Asked % 15 == 0)).Select(e => e.Path).ToList();
            var (found, sizes) = await Task.Run(() =>
            {
                var totals = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                foreach (string one in ask) if (SizeOf(one) is { } size) totals[one] = size;
                return (List(dir), totals);
            });
            static List<(string path, long len)> List(string dir)
            {
                var files = new List<(string path, long len)>();
                if (!Directory.Exists(dir)) return files;
                foreach (var f in Directory.EnumerateFiles(dir))
                {
                    if (!IsTemporary(f)) continue;
                    try { files.Add((f, new FileInfo(f).Length)); }
                    catch (FileNotFoundException) { } // renomeado durante a varredura
                }
                return files;
            }
            if (!_stopped && generation == Generation)
            {
                _failedScans = 0;
                ApplyTotals(sizes);
                ApplySnapshot(generation, found, DateTime.UtcNow, Stopwatch.GetTimestamp());
            }
        }
        catch (Exception e)
        {
            if (!_stopped && generation == Generation)
            {
                Log.Write(e);
                if (++_failedScans >= 4) ResetTracking();
            }
        }
        finally
        {
            _busy = false;
            // Uma varredura antiga nunca publica dados da pasta anterior nem repõe um temporário renomeado.
            if (!_stopped && generation != Generation && _t.IsEnabled) Scan();
        }
    }

    internal void ApplyTotals(IReadOnlyDictionary<string, long> totals)
    {
        foreach (var (path, total) in totals) if (_e.TryGetValue(path, out var e)) e.Total = total;
    }

    internal bool ApplySnapshot(int generation, IReadOnlyList<(string path, long len)> found, DateTime now, long ticks)
    {
        if (_stopped || _directory == null || generation != Generation) return false;
        PruneHints(now);
        bool completed = false;
        var live = new HashSet<string>(found.Select(f => f.path), StringComparer.OrdinalIgnoreCase);
        foreach (var k in _e.Keys.Where(k => !live.Contains(k)).ToArray())
        {
            _e.Remove(k);
            if (_finals.Remove(k)) completed = true;
            else _removed[k] = now;
        }

        foreach (var (path, len) in found)
        {
            _removed.Remove(path);
            if (!_e.TryGetValue(path, out var e))
            {
                _e[path] = new Entry { Path = path, Size = len, Ts = ticks, FirstSeen = now, LastGrowth = now };
                continue;
            }
            double dt = (ticks - e.Ts) / (double)Stopwatch.Frequency;
            if (dt < 0.2) continue;
            if (len > e.Size) { e.LastGrowth = now; double inst = (len - e.Size) / dt; e.Speed = e.Speed <= 0 ? inst : e.Speed * 0.55 + inst * 0.45; }
            else e.Speed *= 0.5;
            e.Size = len; e.Ts = ticks;
        }

        Publish(now, completed);
        _idleScans = Count == 0 && FinishedAt == DateTime.MinValue ? _idleScans + 1 : 0;
        if (IsIdle) _t.Stop();  // conserva a baseline dos temporários pausados até outro evento do watcher
        return true;
    }

    internal bool ApplyCompletion(string finalPath, string? oldPath, DateTime now)
    {
        if (_stopped || _directory == null || IsTemporary(finalPath)) return false;
        PruneHints(now);
        if (oldPath != null && IsTemporary(oldPath))
        {
            // Renamed é uma confirmação do temporário, mesmo que ele tenha surgido entre duas varreduras.
            _e.Remove(oldPath);
            _removed.Remove(oldPath);
            _finals.Remove(oldPath);
            Generation++;
            Publish(now, completed: true);
            return true;
        }

        bool pending = false, completed = false;
        foreach (string extension in Extensions)
        {
            string temp = finalPath + extension;
            if (_e.ContainsKey(temp)) { _finals[temp] = now; pending = true; }
            else if (_removed.Remove(temp)) completed = true;
        }
        // Um arquivo final sem temporário correspondente (ex.: copiado manualmente) não conclui downloads.
        if (completed) Publish(now, completed: true);
        return pending || completed;
    }

    void PruneHints(DateTime now)
    {
        foreach (var hints in new[] { _removed, _finals })
            foreach (var path in hints.Where(pair => now - pair.Value > CompletionWindow).Select(pair => pair.Key).ToArray())
                hints.Remove(path);
    }

    void Publish(DateTime now, bool completed)
    {
        // "Em andamento" = cresceu nos últimos 6 s (ou acabou de aparecer). Download pausado sai da ilha e volta se retomar.
        var active = _e.Values.Where(x => now - x.LastGrowth < ActiveWindow).OrderByDescending(x => x.FirstSeen).ToList();
        int oldCount = Count;
        long oldBytes = TotalBytes;
        double oldSpeed = TotalSpeed;
        string oldName = FirstName;
        long? oldExpected = Expected;
        DateTime oldFinished = FinishedAt;
        Count = active.Count;
        TotalBytes = active.Sum(x => x.Size);
        TotalSpeed = active.Sum(x => x.Speed);
        // Um tamanho menor que o que já chegou está errado (outro download com o mesmo nome): melhor não dizer nada.
        if (Count > 0) Expected = active.All(x => x.Total >= x.Size) ? active.Sum(x => x.Total) : null;
        else if (!completed && now - FinishedAt >= TimeSpan.FromSeconds(1.8)) Expected = null;
        FirstName = active.Count > 0 ? Path.GetFileNameWithoutExtension(active[0].Path) : "";
        if (Count > 0 || (now - FinishedAt).TotalSeconds >= 1.8) FinishedAt = DateTime.MinValue;
        if (completed && Count == 0) FinishedAt = now;
        if (Count != oldCount || TotalBytes != oldBytes || TotalSpeed != oldSpeed || FirstName != oldName || Expected != oldExpected || FinishedAt != oldFinished)
            Changed?.Invoke();
    }

    void ResetTracking()
    {
        _t.Stop();
        _e.Clear(); _removed.Clear(); _finals.Clear();
        _idleScans = _failedScans = 0;
        Expected = null;
        Publish(DateTime.UtcNow, completed: false);
        if (FinishedAt != DateTime.MinValue) { FinishedAt = DateTime.MinValue; Changed?.Invoke(); }
    }

    public static string FormatBytes(long b)
    {
        double v = b; string[] u = { "B", "KB", "MB", "GB", "TB" }; int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return (i <= 1 ? v.ToString("0", Br) : v.ToString(v >= 100 ? "0" : "0.#", Br)) + " " + u[i];
    }

    public static string FormatSpeed(double bps) => FormatBytes((long)bps) + "/s";
}
