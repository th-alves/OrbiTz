namespace TzIsland;

/// <summary>Barra de cinco minutos do Timer e do Pomodoro.</summary>
internal sealed class TimerBar : FrameworkElement, IFrameSink
{
    const double Duration = .86, Radius = 8;
    static readonly StreamGeometry Crest = MakeCrest();
    static readonly Brush Trail = AyaKit.Soft(K.Orange, 0x72);
    readonly RectangleGeometry _clip = new() { RadiusX = Radius, RadiusY = Radius };
    readonly MatrixTransform _front = new(), _back = new();
    double _phase, _elapsed, _from, _target, _level;
    bool _active;

    internal TimerBar(int index)
    {
        _phase = index * .14;
        IsHitTestVisible = false;
        Unloaded += (_, _) => Set(_target > 0, false);
    }

    // Dois períodos de uma crista assimétrica. Apenas as matrizes mudam por quadro.
    static StreamGeometry MakeCrest()
    {
        var shape = new StreamGeometry();
        using (var ctx = shape.Open())
        {
            ctx.BeginFigure(new Point(0, 3), true, true);
            for (int i = 0; i <= 96; i++)
            {
                double x = i / 48d, a = Math.Tau * x;
                ctx.LineTo(new Point(x, .82 * Math.Sin(a) + .18 * Math.Sin(2 * a)), true, false);
            }
            ctx.LineTo(new Point(2, 3), true, false);
        }
        shape.Freeze();
        return shape;
    }

    internal void Set(bool filled, bool animate, double delay = 0)
    {
        double next = filled ? 1 : 0;
        if (next == _target && (animate || !_active)) return;
        _from = _level;
        _target = next;
        if (!animate || _from == next)
        {
            if (_active) MotionHost.Detach(this);
            Settle();
            return;
        }
        // Uma inversão começa na altura e fase atuais, sem repetir a espera.
        _elapsed = _active ? 0 : -delay;
        if (_active) return;
        _active = true;
        MotionHost.Attach(this);
    }

    void Settle()
    {
        _active = false;
        _level = _target;
        InvalidateVisual();
    }

    public bool Step(double dt)
    {
        if (!_active) return false;
        _elapsed += dt;
        if (_elapsed >= Duration || SystemMotion.Snap || !Settings.Current.Animations)
        {
            Settle();
            return false;
        }
        if (_elapsed <= 0) return true;
        double t = _elapsed / Duration;
        _level = _from + (_target - _from) * t * t * (3 - 2 * t);
        _phase = (_phase + Math.Min(_elapsed, dt) * 1.55) % 1;
        InvalidateVisual();
        return true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0 || _level <= 0) return;
        var bounds = new Rect(0, 0, w, h);
        if (_level >= 1)
        {
            dc.DrawRoundedRectangle(K.Orange, null, bounds, Radius, Radius);
            return;
        }
        _clip.Rect = bounds;
        double y = h * (1 - _level);
        double amp = Math.Min(w * .34, h * .16) * Math.Sin(Math.PI * _level);
        dc.PushClip(_clip);
        DrawLayer(dc, _back, Trail, w, y - amp * .28, amp * .75, (_phase * 2) % 1);
        DrawLayer(dc, _front, K.Orange, w, y, amp, 1 - _phase);
        // Sobreponha a base à parte opaca para evitar uma linha de antialiasing.
        if (y + amp < h)
            dc.DrawRectangle(K.Orange, null, new Rect(0, y + amp, w, h - (y + amp)));
        dc.Pop();
    }

    static void DrawLayer(DrawingContext dc, MatrixTransform transform, Brush brush,
        double w, double y, double amp, double offset)
    {
        transform.Matrix = new Matrix(w, 0, 0, amp, -offset * w, y);
        dc.PushTransform(transform);
        dc.DrawGeometry(brush, null, Crest);
        dc.Pop();
    }
}
