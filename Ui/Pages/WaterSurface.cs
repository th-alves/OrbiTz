namespace TzIsland;

// Duas superfícies com fases opostas, recortadas pelo interior do contador.
internal sealed class WaterSurface : FrameworkElement, IFrameSink
{
    // Três períodos permitem transladar a mesma curva sem reconstruir pontos a cada quadro.
    static readonly StreamGeometry Wave = CreateWave();
    readonly MatrixTransform[] _motion = { new(), new() };
    const double Duration = 2 * Tz.Glide.Duration;
    readonly Geometry _clip;
    readonly Brush _ink;
    readonly double _radius;
    double _delay;
    double _level, _from, _target, _time, _phase, _strength;
    bool _active;

    public WaterSurface() : this(AyaKit.Soft(K.Sky), 0) { }

    public WaterSurface(Brush ink, double radius)
    {
        _ink = ink;
        _radius = radius;
        _clip = radius > 0 ? new RectangleGeometry() : new EllipseGeometry();
        IsHitTestVisible = false;
        Unloaded += (_, _) => Set(_target, false);
    }

    static StreamGeometry CreateWave()
    {
        var wave = new StreamGeometry();
        using (var ctx = wave.Open())
        {
            ctx.BeginFigure(new Point(-1, 2), true, true);
            for (int i = -48; i <= 96; i++)
            {
                double x = i / 48d;
                ctx.LineTo(new Point(x, Math.Sin(Math.Tau * x)), true, false);
            }
            ctx.LineTo(new Point(2, 2), true, false);
        }
        wave.Freeze();
        return wave;
    }

    public void Set(double level, bool animate, double delay = 0)
    {
        if (!double.IsFinite(level)) return;
        if (level == _target && (animate || !_active)) return;
        _from = _level;
        _target = level;
        _time = 0;
        if (animate && (level > 0 || _radius > 0) && Math.Abs(_from - level) > 0.0001)
        {
            _delay = _active ? 0 : delay;
            _active = true;
            MotionHost.Attach(this);
            return;
        }
        if (_active) MotionHost.Detach(this);
        Settle();
    }

    void Settle()
    {
        _active = false;
        _level = _target;
        _strength = 0;
        InvalidateVisual();
    }

    public bool Step(double dt)
    {
        if (_delay > 0)
        {
            double wait = Math.Min(dt, _delay);
            dt -= wait;
            _delay -= wait;
            if (_delay > 0 && !SystemMotion.Reduced && Settings.Current.Animations) return true;
        }
        _time += dt;
        if (_time >= (_radius > 0 ? Tz.Glide.Duration : Duration) || SystemMotion.Reduced || !Settings.Current.Animations)
        {
            Settle();
            return false;
        }
        double t = _time / Duration;
        _phase += dt / Tz.Glide.Duration;
        _level = _from + (_target - _from) * Tz.Glide.Progress(Math.Min(1, _time / Tz.Glide.Duration), true, null);
        _strength = Math.Min(_strength + dt / Tz.Glide.Delay, Math.Min(1, 2 * (1 - t)));
        InvalidateVisual();
        return true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0 || _level <= 0) return;
        if (_clip is RectangleGeometry rect)
        {
            if (!_active)
            {
                dc.DrawRoundedRectangle(_ink, null, new Rect(0, 0, w, h), _radius, _radius);
                return;
            }
            rect.Rect = new Rect(0, 0, w, h);
            rect.RadiusX = rect.RadiusY = _radius;
        }
        else if (_clip is EllipseGeometry ellipse)
        {
            ellipse.Center = new Point(w / 2, h / 2);
            ellipse.RadiusX = w / 2;
            ellipse.RadiusY = h / 2;
        }
        double amplitude = K.Gap * _strength / 2;
        if (_radius > 0) amplitude = Math.Min(amplitude, h * Math.Min(_level, 1 - _level));
        dc.PushClip(_clip);
        double y = h * (1 - _level);
        for (int k = 0; k < _motion.Length; k++)
        {
            if (amplitude > 0)
            {
                double offset = (k == 0 ? -_phase : _phase * .7) % 1;
                _motion[k].Matrix = new Matrix(w, 0, 0, amplitude, offset * w, y);
                dc.PushTransform(_motion[k]);
                dc.DrawGeometry(_ink, null, Wave);
                dc.Pop();
            }
            // Na barra opaca, sobreponha a base à crista para evitar uma costura de antialiasing.
            double bottom = y + (_radius > 0 ? 1 : 2) * amplitude;
            if (bottom < h) dc.DrawRectangle(_ink, null, new Rect(0, bottom, w, h - bottom));
        }
        dc.Pop();
    }
}
