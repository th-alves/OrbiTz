namespace TzOrbity;

/// <summary>
/// Barrinhas de espectro de áudio (equalizador). Só consome o espectro e só redesenha enquanto Running = true;
/// ao desligar, libera a captura de áudio.
/// </summary>
public sealed class EqBars : FrameworkElement, IFrameSink
{
    readonly int _n;
    readonly double[] _v;
    bool _running;
    double _gain = 1;   // pico recente do nível cru: a altura é desenhada em relação a ele
    bool _primed;       // o primeiro bloco de som define a escala: sem isto o começo da música desenha baixo
    public Brush Fill { get; set; } = Brushes.White;
    public double BarWidth { get; set; } = 3;
    public double Gap { get; set; } = 2.5;
    /// <summary>Usado só quando a captura de áudio não está disponível (animação decorativa em vez do espectro real).</summary>
    public bool Playing { get; set; } = true;

    public EqBars(int bars = 5) { _n = bars; _v = new double[bars]; IsHitTestVisible = false; Height = 16; }

    public bool Running
    {
        get => _running;
        set
        {
            if (value == _running) return;
            _running = value;
            if (value) { Svc.Spectrum.Acquire(); MotionHost.Attach(this); }
            else { MotionHost.Detach(this); Svc.Spectrum.Release(); Array.Clear(_v, 0, _n); InvalidateVisual(); }
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(_n * BarWidth + (_n - 1) * Gap, Height);

    double _acc;

    /// <summary>30 fps: com só consumidores assim, o MotionHost deixa o vsync e usa um timer (ver IFrameSink.MinInterval).</summary>
    public double MinInterval => 1.0 / 30;

    public bool Step(double dt)
    {
        // 30 fps bastam para barrinhas de 3 px: metade dos quadros, metade do custo em repouso.
        // O limiar fica abaixo de 1/30 porque o timer do modo lento dispara com ~31–34 ms de jitter: com 1/30 exato
        // um tique de 31 ms seria pulado e o espectro cairia para 15 fps.
        _acc += dt;
        if (_acc < 0.028) return _running;
        dt = _acc;
        _acc = 0;
        long now = Stopwatch.GetTimestamp();
        var sp = Svc.Spectrum;
        var levels = sp.Levels;
        bool recent = sp.Live && (now - sp.LastPacket) / (double)Stopwatch.Frequency < 0.12;
        // Ganho automático: o nível cru da captura depende muito do conteúdo — chuva calma dá pico ~0,35 e música
        // dá ~0,9. Sem isto o mesmo desenho fica cheio com música e vira tracinho com som calmo. A escala segue o
        // pico dos últimos segundos (cai 0,35 por segundo) e nunca amplifica mais que 2,5×.
        if (sp.Live && recent)
        {
            double top = 0;
            for (int b = 0; b < SpectrumService.Bands; b++) top = Math.Max(top, levels[b]);
            if (!_primed) { _gain = top; _primed = true; }
            else _gain = Math.Max(top, _gain - dt * 0.35);
        }
        double gain = Math.Clamp(_gain, 0.4, 1);
        for (int i = 0; i < _n; i++)
        {
            double t;
            if (sp.Live) t = recent ? Math.Min(1, Band(levels, i) / gain) : 0;
            // Fase no relógio global: trocar de superfície (pílula ↔ página) não reinicia o espectro.
            else t = Playing ? 0.3 + 0.35 * (0.5 + 0.5 * Math.Sin(MotionHost.Now * (3.1 + i * 0.9) + i * 1.7)) : 0;
            // Ataque ~23%/quadro (chega na metade em 3 quadros) e queda ~8,5%/quadro (10% em ~0,9 s). Queda mais
            // lenta que isso lia como atraso; mais rápida lia como tremor.
            double k = t > _v[i] ? 1 - Math.Pow(0.0004, dt) : 1 - Math.Pow(0.07, dt);
            _v[i] += (t - _v[i]) * k;
        }
        InvalidateVisual();
        return _running;
    }

    /// <summary>
    /// Nível da barra i entre as duas bandas vizinhas. Antes cada barra pegava a banda mais próxima: como as 40
    /// barras da página caem em ~20 bandas, duas barras vizinhas viviam no mesmo degrau e o desenho saltava. A
    /// interpolação faz a altura variar sem degrau de uma barra para a outra.
    /// </summary>
    double Band(float[] levels, int i)
    {
        int last = SpectrumService.Bands - 1;
        if (_n < 2) return levels[0];
        double p = i * last / (double)(_n - 1);
        int i0 = Math.Clamp((int)Math.Floor(p), 0, last), i1 = Math.Min(i0 + 1, last);
        double a = levels[i0];
        return a + (levels[i1] - a) * (p - i0);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double h = ActualHeight, w = BarWidth;
        for (int i = 0; i < _n; i++)
        {
            // Gamma na altura: o nível cru da captura fica baixo em conteúdo calmo (chuva a 80% de volume dá ~0,25)
            // e as barras viravam tracinhos — o "apagado" que se via na pílula. O gamma levanta o meio da escala
            // sem mexer no topo (1 continua 1).
            double v = Math.Pow(Math.Clamp(_v[i], 0, 1), 0.6);
            double bh = Math.Max(w, h * Math.Clamp(0.10 + 0.90 * v, 0, 1));
            dc.DrawRoundedRectangle(Fill, null, new Rect(i * (w + Gap), (h - bh) / 2, w, bh), w / 2, w / 2);
        }
    }
}
