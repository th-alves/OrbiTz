using System.Windows.Threading;

namespace TzOrbity;

/// <summary>
/// Um serviço vigiado. O app fica sempre ligado e um serviço pode parar sem lançar exceção
/// (SMTC que não responde, listener de notificações morto, rádio Bluetooth que nega acesso):
/// sem isso não havia como saber. Cada um registra aqui o último sucesso e o último erro, e
/// declara a própria condição de "quebrado" — só reinicia quem sabe se reiniciar.
/// </summary>
public sealed class ServiceWatch
{
    /// <summary>Depois disto, reiniciar não adianta: para de tentar (e de escrever no log).</summary>
    public const int MaxAttempts = 6;

    readonly Func<bool>? _enabled;
    readonly Func<bool>? _broken;
    readonly Func<Task>? _restart;
    Task? _restartTask;

    internal ServiceWatch(string name, string title, Func<bool>? enabled, Func<bool>? broken, Func<Task>? restart)
    {
        Name = name; Title = title; _enabled = enabled; _broken = broken; _restart = restart;
    }

    public string Name { get; }
    public string Title { get; }
    public DateTime? LastOk { get; private set; }
    public string LastError { get; private set; } = "";
    public DateTime? LastErrorAt { get; private set; }
    /// <summary>Tentativas de reinício desde a última recuperação confirmada.</summary>
    public int Restarts { get; internal set; }
    internal DateTime? LastRestartAt { get; set; }

    public bool CanRestart => _restart != null;
    internal bool RestartPending => _restartTask is { IsCompleted: false };
    public bool GaveUp => Restarts >= MaxAttempts;

    /// <summary>Módulo ligado nas configurações? Desligado não é problema nem motivo de reinício.</summary>
    public bool Enabled
    {
        get
        {
            try { return _enabled?.Invoke() ?? true; }
            catch { return true; }
        }
    }

    /// <summary>O serviço está sem funcionar agora? Quem responde é o próprio serviço.</summary>
    public bool Broken
    {
        get
        {
            if (!Enabled) return false;
            try { return _broken?.Invoke() == true; }
            catch (Exception e) { Fail(e.Message); return true; }
        }
    }

    internal void Ok() => LastOk = DateTime.Now;

    internal void Fail(string error)
    {
        LastError = error.Length <= 120 ? error : error[..120] + "…";
        LastErrorAt = DateTime.Now;
    }

    /// <summary>
    /// Reinício com prazo: um SMTC travado faria `StartAsync` nunca voltar, e o supervisor
    /// ficaria preso nessa tentativa para sempre. Passado o prazo, conta como falha e a
    /// próxima tentativa segue o backoff.
    /// </summary>
    internal async Task RestartAsync()
    {
        if (_restart == null || RestartPending) return;
        try
        {
            _restartTask = _restart();
            await _restartTask.WaitAsync(Health.RestartTimeout);
        }
        catch (TimeoutException)
        {
            Fail($"reinício sem resposta em {Health.RestartTimeout.TotalSeconds:0.#} s");
            // WaitAsync limita a espera, mas a tarefa real continua. Observe falhas tardias e
            // mantenha a tentativa em curso até ela terminar, sem disparar reinícios sobrepostos.
            if (_restartTask is { } pending)
                _ = pending.ContinueWith(t => Log.Write("supervisor " + Name + ": " + t.Exception!.GetBaseException().Message),
                    CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
        catch (Exception e) { Fail(e.Message); Log.Write("supervisor " + Name + ": " + e.Message); }
    }

    /// <summary>Uma linha para o Diagnóstico e para o relatório copiável.</summary>
    public string Summary(DateTime now)
    {
        if (!Enabled) return Title + " · desligado";

        bool broken = Broken;
        var parts = new List<string>
        {
            Title,
            broken ? (GaveUp ? "sem resposta (desisti de reiniciar)" : "sem resposta") : LastOk == null ? "sem leitura" : "ok"
        };
        if (LastOk is { } t) parts.Add("há " + Ago(now - t));
        if (Restarts > 0) parts.Add($"{Restarts} reinício(s)");
        if (broken && LastErrorAt is { } e) parts.Add($"falha {e:HH:mm}: {LastError}");
        return string.Join(" · ", parts);
    }

    static string Ago(TimeSpan d) =>
        d.TotalMinutes < 1 ? "agora" : d.TotalMinutes < 60 ? $"{(int)d.TotalMinutes} min" : $"{(int)d.TotalHours} h";
}

/// <summary>
/// Supervisor dos serviços do <see cref="Svc"/>: um passo por minuto. Só mexe em quem declarou
/// como reiniciar; a espera dobra a cada tentativa (1, 2, 4, 8… até 15 min), volta ao início
/// quando o serviço dá sinal de vida de novo e para depois de <see cref="ServiceWatch.MaxAttempts"/>.
/// </summary>
public static class Health
{
    static readonly List<ServiceWatch> _all = new();
    static readonly Dictionary<string, ServiceWatch> _byName = new(StringComparer.OrdinalIgnoreCase);
    static DispatcherTimer? _timer;
    static int _ticking, _generation;

    /// <summary>Quanto um reinício pode demorar antes de contar como falha (ajustável no teste).</summary>
    public static TimeSpan RestartTimeout { get; set; } = TimeSpan.FromSeconds(30);

    public static IReadOnlyList<ServiceWatch> All => _all;

    public static ServiceWatch Track(string name, string title, Func<bool>? enabled = null, Func<bool>? broken = null, Func<Task>? restart = null)
    {
        var w = new ServiceWatch(name, title, enabled, broken, restart);
        _all.Add(w);
        _byName[name] = w;
        return w;
    }

    public static ServiceWatch? Get(string name) => _byName.TryGetValue(name, out var w) ? w : null;

    public static void Ok(string name) => Get(name)?.Ok();

    public static void Fail(string name, string error) => Get(name)?.Fail(error);

    /// <summary>Espera antes da próxima tentativa: 1, 2, 4, 8… minutos, no máximo 15.</summary>
    public static TimeSpan Backoff(int attempt) =>
        TimeSpan.FromSeconds(Math.Min(60 * Math.Pow(2, Math.Max(0, attempt - 1)), 900));

    public static void Start()
    {
        if (_timer != null) return;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _timer.Tick += OnTick;
        _timer.Start();
    }

    static async void OnTick(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, _timer)) await TickAsync(DateTime.Now);
    }

    public static void Stop()
    {
        Interlocked.Increment(ref _generation);
        if (_timer != null)
        {
            _timer.Stop();
            _timer.Tick -= OnTick;
        }
        _timer = null;
    }

    /// <summary>Um passo do supervisor. Separado do timer para poder ser testado.</summary>
    public static async Task TickAsync(DateTime now)
    {
        int generation = Volatile.Read(ref _generation);
        if (Interlocked.Exchange(ref _ticking, 1) != 0) return;
        try
        {
            foreach (var w in _all.ToArray())
            {
                if (generation != Volatile.Read(ref _generation)) break;
                if (!w.CanRestart || !w.Enabled || w.RestartPending) continue;

                if (!w.Broken)
                {
                    // Deu sinal de vida depois da última tentativa: recuperou de verdade, zera o backoff.
                    if (w.Restarts > 0 && w.LastOk is { } ok && (w.LastRestartAt == null || ok > w.LastRestartAt)) w.Restarts = 0;
                    continue;
                }

                if (w.GaveUp) continue;
                if (w.LastRestartAt is { } last && now - last < Backoff(w.Restarts)) continue;

                w.Restarts++;
                w.LastRestartAt = now;
                Log.Write($"supervisor: {w.Name} sem resposta, reiniciando (tentativa {w.Restarts}/{ServiceWatch.MaxAttempts})");
                await w.RestartAsync();
                if (generation != Volatile.Read(ref _generation)) break;
                if (w.GaveUp) Log.Write($"supervisor: {w.Name} continuou sem resposta — desisti de reiniciar");
            }
        }
        finally { Volatile.Write(ref _ticking, 0); }
    }
}
