namespace TzIsland;

/// <summary>Quem pede um passo por quadro. Devolve false quando assentou (sai do laço).</summary>
public interface IFrameSink
{
    bool Step(double dt);
    /// <summary>
    /// Intervalo mínimo entre passos (s). 0 = precisa de todo quadro do vsync. Enquanto TODOS os consumidores ativos
    /// declaram um intervalo, o relógio sai do CompositionTarget.Rendering (que mantém a UI acordando na taxa do
    /// monitor) e passa a um timer de thread de 33 ms postando no dispatcher: o espectro a 30 fps deixa de custar 144
    /// acordadas por segundo.
    /// <para>O valor NÃO é usado como intervalo: o host só distingue "precisa de todo quadro" de "tolera o relógio
    /// lento", e o passo lento é de 33 ms fixos. Quem declara 1/30 conta o próprio acumulado (ver EqBars.Step).</para>
    /// </summary>
    double MinInterval => 0;
}

/// <summary>
/// Dono único do relógio de animação: uma assinatura de CompositionTarget.Rendering para o app inteiro,
/// um dt calculado por quadro e distribuído a todos os consumidores (molas, tracks, medidores).
/// Zero custo quando ninguém precisa de quadros — o laço se desliga sozinho.
/// </summary>
public static class MotionHost
{
    static readonly List<IFrameSink> Sinks = new();
    static readonly List<IFrameSink> Buffer = new();
    static readonly HashSet<IFrameSink> Set = new();   // pertinência em O(1): Contains na lista era O(n) por consumidor, por quadro
    static bool _on;
    static long _last;
    static bool _paused;
    static bool _stepping;      // já dentro de um passo por quadro (ver OnRender)
    static bool _slow;          // relógio em modo lento (timer) em vez de CompositionTarget.Rendering
    static bool _render;        // há assinatura de Rendering ativa
    static int _fast;           // consumidores que pedem todo quadro (MinInterval = 0)
    static System.Threading.Timer? _slowT;
    static System.Windows.Threading.Dispatcher? _ui;
    static int _tickQueued;     // um passo por tique: o dispatcher não acumula pedidos atrasados
    static readonly Action TickOnce = () => { _tickQueued = 0; OnRender(null, EventArgs.Empty); };   // sem closure nova a cada 33 ms

    /// <summary>
    /// Pausado quando a ilha está oculta, a sessão está bloqueada ou a máquina dormindo —
    /// nada de animar o que ninguém vê (é o maior gasto de bateria de uma app sempre-ligada).
    /// </summary>
    public static bool Paused
    {
        get => _paused;
        set
        {
            if (_paused == value) return;
            _paused = value;
            if (value) Stop(); else Kick();
        }
    }

    /// <summary>Tempo acumulado de animação (s). Fases de respiração/espectro usam este relógio para continuar entre superfícies.</summary>
    public static double Now { get; private set; }

    public static int SinksCount => Sinks.Count;
    /// <summary>Nomes dos consumidores ativos: o "quem" por trás dos quadros de um estado em repouso.</summary>
    public static string Active => Sinks.Count == 0
        ? "nenhum"
        : string.Join(", ", Sinks.GroupBy(s => s.GetType().Name).Select(g => g.Count() == 1 ? g.Key : $"{g.Key}×{g.Count()}"));
    public static bool Running => _on;
    public static int RenderSubscriptions => _render ? 1 : 0;

    public static void Attach(IFrameSink sink)
    {
        if (sink == null || !Set.Add(sink)) return;
        Sinks.Add(sink);
        if (sink.MinInterval <= 0) _fast++;
        Kick();
    }

    static void Drop(IFrameSink s)
    {
        if (!Set.Remove(s)) return;
        Sinks.Remove(s);
        if (s.MinInterval <= 0) _fast--;
    }

    public static void Detach(IFrameSink sink)
    {
        Drop(sink);
        if (!_stepping && _on && Sinks.Count > 0 && (_fast == 0) != _slow) Kick();
    }

    static void StopDriver()
    {
        if (_render) { CompositionTarget.Rendering -= OnRender; _render = false; }
        try { _slowT?.Change(Timeout.Infinite, Timeout.Infinite); } catch { }
    }

    public static void Kick()
    {
        if (Paused || Sinks.Count == 0) return;
        bool slow = _fast == 0;
        if (_on && _slow == slow) return;
        StopDriver();
        _on = true; _slow = slow;
        _last = Stopwatch.GetTimestamp();
        if (slow)
        {
            // O DispatcherTimer anda no WM_TIMER, que o Windows 11 coalesce: 33 ms viravam 46,8 ms e o espectro caía
            // para 21 fps. Um timer de thread entrega os 33 ms e o passo continua no dispatcher, em prioridade Render.
            // O dispatcher da UI, não o da thread que chamou: um Attach vindo de evento de serviço numa thread de
            // pool pegaria o dispatcher dela (sem laço), e o passo nunca rodaria.
            _ui ??= System.Windows.Application.Current?.Dispatcher ?? System.Windows.Threading.Dispatcher.CurrentDispatcher;
            _slowT ??= new System.Threading.Timer(_ => PostTick(), null, Timeout.Infinite, Timeout.Infinite);
            _slowT.Change(33, 33);
        }
        else { CompositionTarget.Rendering += OnRender; _render = true; }
    }

    public static void Stop()
    {
        if (!_on) return;
        StopDriver();
        _on = false;
        _last = 0;
    }

    static void PostTick()
    {
        if (Interlocked.Exchange(ref _tickQueued, 1) == 1) return;
        var d = _ui;
        if (d == null) { _tickQueued = 0; return; }
        try { d.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, TickOnce); }
        catch { _tickQueued = 0; }
    }

    static void OnRender(object? sender, EventArgs e)
    {
        // Tique que já estava na fila do dispatcher quando o laço parou (Stop/Pause): com _last zerado, o dt cairia
        // no teto de 0,25 s e avançaria as molas de um quarto de segundo de uma vez.
        if (!_on) return;
        // Um SetWindowPos/UpdateLayout DENTRO de um passo (o canvas que encolhe quando o recolhimento assenta)
        // faz o WPF processar o WM_SIZE na hora e voltar aqui pelo MediaContext.Resize: o segundo passo limpava
        // o Buffer no meio da enumeração do primeiro ("Collection was modified"). Um passo por quadro, sempre.
        if (_stepping) return;
        _stepping = true;
        try
        {
            long now = Stopwatch.GetTimestamp();
            double dt = (now - _last) / (double)Stopwatch.Frequency;
            _last = now;
            dt = Math.Clamp(dt, 0, 0.25);      // volta de suspensão: não teleporta o estado
            MotionStats.Sample(dt);
            // Um passo por quadro entregue pelo vsync: acumular espera aqui vira soluço entre quadros.
            Now += dt;

            // Custo do app por quadro (não o intervalo do vsync): é o número que compara máquinas, taxas de
            // atualização e versões. O intervalo diz quando o quadro chegou; este diz quanto trabalho houve.
            long work0 = Stopwatch.GetTimestamp();
            Buffer.AddRange(Sinks);
            bool any = false;
            foreach (var s in Buffer)
            {
                if (!Set.Contains(s)) continue;          // foi detachado no meio do quadro
                if (s.Step(dt)) any = true;
                else Drop(s);
            }
            if (!any || Sinks.Count == 0) Stop();
            else if ((_fast == 0) != _slow) Kick();      // o último consumidor rápido saiu (ou entrou um): troca de relógio
            MotionStats.SampleWork((Stopwatch.GetTimestamp() - work0) / (double)Stopwatch.Frequency);
        }
        finally
        {
            Buffer.Clear(); // não reter os consumidores do último quadro em repouso
            _stepping = false;
        }
    }
}

/// <summary>
/// Instrumentação mínima (Etapa 0): tempo de quadro p50/p95, quadros longos e quantos consumidores
/// estão ativos. Ligada por atalho na ilha (Ctrl+Shift+M); custo desprezível quando ninguém lê.
/// </summary>
public static class MotionStats
{
    const int Cap = 180;
    static readonly double[] Samples = new double[Cap];
    static readonly double[] Work = new double[Cap];
    static int _n, _i, _wn, _wi;

    public static long Frames { get; private set; }
    public static long LongFrames { get; private set; }
    public static double LastMs { get; private set; }

    public static void Sample(double dt)
    {
        double ms = dt * 1000;
        LastMs = ms;
        Samples[_i] = ms;
        _i = (_i + 1) % Cap;
        if (_n < Cap) _n++;
        Frames++;
        if (ms > 20) LongFrames++;
    }

    /// <summary>Tempo gasto dentro do passo de animação (todas as molas e tracks), separado da cadência do vsync.</summary>
    public static void SampleWork(double seconds)
    {
        Work[_wi] = seconds * 1000;
        _wi = (_wi + 1) % Cap;
        if (_wn < Cap) _wn++;
    }

    public static double WorkPercentile(double p)
    {
        if (_wn == 0) return 0;
        var a = new double[_wn];
        Array.Copy(Work, a, _wn);
        Array.Sort(a);
        return a[(int)Math.Round((a.Length - 1) * Math.Clamp(p, 0, 1))];
    }

    public static double Percentile(double p)
    {
        if (_n == 0) return 0;
        var a = new double[_n];
        Array.Copy(Samples, a, _n);
        Array.Sort(a);
        int idx = (int)Math.Round((a.Length - 1) * Math.Clamp(p, 0, 1));
        return a[idx];
    }

    public static void Reset()
    {
        _n = _i = _wn = _wi = 0;
        Frames = LongFrames = 0;
        LastMs = 0;
    }

    public static string Line() =>
        $"quadro {LastMs:0.0} ms · p50 {Percentile(0.5):0.0} · p95 {Percentile(0.95):0.0} · trabalho p95 {WorkPercentile(0.95):0.00} ms · longos {LongFrames}/{Frames} · sinks {MotionHost.SinksCount} ({MotionHost.Active}) · render {MotionHost.RenderSubscriptions}";
}
