namespace OrbiTz;

/// <summary>
/// Barras de voz decorativas ao lado do microfone (o serviço não informa o nível de áudio). Só andam com
/// <see cref="Live"/>, a ~30 fps no relógio único; paradas, são uma linha baixa e não custam quadro algum.
/// </summary>
sealed class VoiceWave : FrameworkElement, IFrameSink
{
    const int Bars = 12;
    const double BarW = 3, Gap = 4;

    readonly bool _leftSide;
    bool _live, _attached;
    double _t;

    public VoiceWave(bool leftSide)
    {
        _leftSide = leftSide;
        Width = Bars * BarW + (Bars - 1) * Gap;
        Height = 40;
        IsHitTestVisible = false;
        Loaded += (_, _) => SyncLoop();
        Unloaded += (_, _) => SyncLoop();
        IsVisibleChanged += (_, _) => SyncLoop();
    }

    public bool Live
    {
        get => _live;
        set
        {
            if (_live != value) { _live = value; _t = 0; InvalidateVisual(); }
            SyncLoop();   // a preferência de movimento pode ter mudado com o mesmo estado
        }
    }

    void SyncLoop()
    {
        bool run = _live && IsLoaded && IsVisible && Settings.Current.Animate && !SystemMotion.Snap
            && IslandWindow.Instance?.RenderOnly != true;
        if (run == _attached) return;
        _attached = run;
        if (run) MotionHost.Attach(this);
        else { MotionHost.Detach(this); _t = 0; InvalidateVisual(); }
    }

    double IFrameSink.MinInterval => 1.0 / 30;

    bool IFrameSink.Step(double dt)
    {
        if (!_attached) return false;
        _t += dt;
        InvalidateVisual();
        return true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var brush = _live ? K.Accent : K.Muted;
        double h = ActualHeight;
        for (int i = 0; i < Bars; i++)
        {
            int d = _leftSide ? Bars - 1 - i : i;              // distância do microfone: os dois lados se espelham
            double near = 1 - 0.65 * d / (Bars - 1);
            double bar = _live
                ? 4 + (h - 4) * near * (0.25 + 0.75 * Math.Abs(Math.Sin(_t * 5.3 + d * 0.9) * Math.Cos(_t * 2.1 + d * 0.47)))
                : 3 + 4 * near * (d % 2 == 0 ? 1 : 0.5);
            dc.DrawRoundedRectangle(brush, null, new Rect(i * (BarW + Gap), (h - bar) / 2, BarW, bar), BarW / 2, BarW / 2);
        }
    }
}
