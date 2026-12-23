namespace TzIsland;

/// <summary>Água do copo: a mesma física dos timers, num tanque de uma janela só e sem mar de fundo.</summary>
internal sealed class WaterSurface : FrameworkElement, IFrameSink
{
    const int Nodes = 24;
    // Num gole comum a ondulação que sobra aqui é de uns 0,6 DIP: assenta em vez de gastar quadros na cauda.
    const double Rest = 1.8;
    static readonly Brush Ink = AyaKit.Soft(K.Sky), Light = AyaKit.Soft(K.Fg, 0x40);
    readonly WaterTank _tank = new(1, Nodes, Tz.Water.Cup);
    readonly WaterWave _front = new(Nodes, true), _back = new(Nodes, false);
    readonly EllipseGeometry _clip = new();
    double _age;

    public WaterSurface()
    {
        IsHitTestVisible = false;
        Unloaded += (_, _) => Set(_tank.Level, false);
    }

    internal WaterTank Tank => _tank;

    public void Set(double level, bool animate)
    {
        if (!double.IsFinite(level)) return;
        level = Math.Clamp(level, 0, 1);
        animate &= Settings.Current.Animations && !SystemMotion.Snap;
        double was = _tank.Level;
        if (level == was && (animate || !_tank.Moving)) return;
        _tank.Pour(1, level);
        // Zerar é resolvido na hora.
        if (animate && level > 0)
        {
            _age = 0;
            if (level > was) _tank.Splash(.5, Tz.Water.Splash);
            MotionHost.Attach(this);
            return;
        }
        MotionHost.Detach(this);
        _tank.Settle();
        InvalidateVisual();
    }

    public bool Step(double dt)
    {
        _age += dt;
        bool moving = _age < Rest && Settings.Current.Animations && !SystemMotion.Snap && _tank.Step(dt);
        if (!moving) _tank.Settle();
        InvalidateVisual();
        return moving;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0 || (!_tank.Moving && _tank.Level <= 0)) return;
        var center = new Point(w / 2, h / 2);
        if (_clip.Center != center)
        {
            _clip.Center = center;
            _clip.RadiusX = center.X;
            _clip.RadiusY = center.Y;
        }
        _front.Frame(0, w, h);
        _back.Frame(0, w, h);
        for (int k = 0; k < Nodes; k++)
        {
            double x = w * k / (Nodes - 1);
            _front.Put(k, x, _tank.Height(0, k), 0, h);
            _back.Put(k, x, _tank.Height(0, k, true), 0, h);
        }
        _front.Commit();
        _back.Commit();
        dc.PushClip(_clip);
        dc.DrawGeometry(Ink, null, _back.Body);
        dc.DrawGeometry(Ink, null, _front.Body);
        dc.DrawGeometry(Light, null, _front.Glint);
        dc.Pop();
    }
}
