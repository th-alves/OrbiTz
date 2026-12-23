namespace TzIsland;

/// <summary>
/// Água do Timer e do Pomodoro: um tanque só, visto pelas janelas das barras de cinco minutos. Fica por cima das
/// células e não recebe clique; os botões continuam embaixo.
/// </summary>
internal sealed class TimerWater : FrameworkElement, IFrameSink
{
    internal const int Nodes = 8;
    internal const double Radius = 8;
    static readonly Brush Back = AyaKit.Soft(K.Orange, 0x72), Vessel = AyaKit.Soft(K.Orange, 0x1A),
        Light = AyaKit.Soft(K.Fg, 0x8C);
    readonly FrameworkElement[] _cells;
    readonly Rect[] _windows;
    readonly WaterWave _front, _back;
    readonly double[] _veil;
    readonly Sea _sea;
    StreamGeometry? _clip;
    bool _ready, _started;

    internal TimerWater(FrameworkElement[] cells)
    {
        _cells = cells;
        _windows = new Rect[cells.Length];
        _veil = new double[cells.Length];
        Tank = new WaterTank(cells.Length, Nodes);
        _front = new WaterWave(cells.Length * Nodes, true);
        _back = new WaterWave(cells.Length * Nodes, false);
        _sea = new Sea(this);
        IsHitTestVisible = false;
        Unloaded += (_, _) => Resolve();
    }

    internal WaterTank Tank { get; }

    static bool Live => Settings.Current.Animations && !SystemMotion.Snap;

    internal void Set(int windows, double level, bool started, bool running, bool visible)
    {
        bool live = visible && Live;
        bool instant = !_ready || !live;
        _ready = true;
        int filled = Tank.Filled;
        double was = Tank.Level, swell = Tank.Swell;
        bool moving = Tank.Moving, veiled = _started;
        _started = started;
        Tank.Pour(windows, level);
        if (instant)
        {
            Tank.Tide(false);
            Tank.Settle();
        }
        // Um fio de tempo sobre a água parada não pede quadro próprio: sem isto o relógio rápido ligaria a cada tique.
        else if (!moving && Tank.Filled == filled && Math.Abs(Tank.Level - was) < Tz.Water.Seep) Tank.Settle();

        bool sea = running && live && !Eco.Active;
        Tank.Tide(sea);
        if (instant || !Tank.Moving) SnapVeil();
        // Os dois entram por aqui, nunca de dentro do Step do outro: o host pararia o relógio com o novo na fila.
        if (Tank.Moving) MotionHost.Attach(this); else MotionHost.Detach(this);
        if (sea) MotionHost.Attach(_sea); else MotionHost.Detach(_sea);

        if (Tank.Filled != filled || Tank.Level != was || started != veiled || (instant && (moving || swell > 0)))
            InvalidateVisual();
    }

    public bool Step(double dt)
    {
        if (!Live)
        {
            Resolve();
            return false;
        }
        double fade = dt / (Tz.Water.Calm / 3);
        for (int i = 0; i < _veil.Length; i++)
            _veil[i] += Math.Clamp(VeilTarget(i) - _veil[i], -fade, fade);
        bool moving = Tank.Step(dt);
        if (!moving) SnapVeil();
        InvalidateVisual();
        return moving;
    }

    double VeilTarget(int window) => _started && window < Tank.Filled ? 1 : 0;

    void SnapVeil()
    {
        for (int i = 0; i < _veil.Length; i++) _veil[i] = VeilTarget(i);
    }

    void Resolve()
    {
        Tank.Tide(false);
        Tank.Settle();
        SnapVeil();
        MotionHost.Detach(this);
        MotionHost.Detach(_sea);
        InvalidateVisual();
    }

    // As janelas são as células já arrumadas pelo layout: as larguras variam um pixel pelo arredondamento.
    bool ReadWindows()
    {
        var own = VisualTreeHelper.GetOffset(this);
        bool changed = false;
        for (int i = 0; i < _cells.Length; i++)
        {
            var at = VisualTreeHelper.GetOffset(_cells[i]);
            var size = _cells[i].RenderSize;
            var window = new Rect(at.X - own.X, at.Y - own.Y, size.Width, size.Height);
            changed |= window != _windows[i];
            _windows[i] = window;
        }
        bool ready = _windows.Length > 0 && _windows[0].Width > 0 && _windows[0].Height > 0;
        if (changed && ready) _clip = Outline(_windows);
        return ready;
    }

    // Um contorno só, congelado: com um GeometryGroup de doze retângulos o WPF alocava ~57 KB a mais por quadro.
    static StreamGeometry Outline(Rect[] windows)
    {
        var shape = new StreamGeometry { FillRule = FillRule.Nonzero };
        var corner = new Size(Radius, Radius);
        using (var ctx = shape.Open())
            foreach (var r in windows)
            {
                ctx.BeginFigure(new Point(r.Left + Radius, r.Top), true, true);
                ctx.LineTo(new Point(r.Right - Radius, r.Top), true, false);
                ctx.ArcTo(new Point(r.Right, r.Top + Radius), corner, 0, false, SweepDirection.Clockwise, true, false);
                ctx.LineTo(new Point(r.Right, r.Bottom - Radius), true, false);
                ctx.ArcTo(new Point(r.Right - Radius, r.Bottom), corner, 0, false, SweepDirection.Clockwise, true, false);
                ctx.LineTo(new Point(r.Left + Radius, r.Bottom), true, false);
                ctx.ArcTo(new Point(r.Left, r.Bottom - Radius), corner, 0, false, SweepDirection.Clockwise, true, false);
                ctx.LineTo(new Point(r.Left, r.Top + Radius), true, false);
                ctx.ArcTo(new Point(r.Left + Radius, r.Top), corner, 0, false, SweepDirection.Clockwise, true, false);
            }
        shape.Freeze();
        return shape;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!ReadWindows()) return;
        if (!Tank.Moving) SnapVeil();
        // Cheia e parada: laranja chapado, sem recorte nem onda.
        if (!Tank.Moving && Tank.Swell == 0 && Tank.Level >= 1)
        {
            for (int i = 0; i < Tank.Filled; i++)
                dc.DrawRoundedRectangle(K.Orange, null, _windows[i], Radius, Radius);
            return;
        }
        for (int i = 0; i < _veil.Length; i++)
        {
            if (_veil[i] <= 0) continue;
            dc.PushOpacity(_veil[i]);
            dc.DrawRoundedRectangle(Vessel, null, _windows[i], Radius, Radius);
            dc.Pop();
        }
        if (!Tank.Moving && (Tank.Filled == 0 || Tank.Level <= 0)) return;

        double left = _windows[0].Left, right = _windows[_windows.Length - 1].Right, floor = _windows[0].Bottom;
        _front.Frame(left, right, floor);
        _back.Frame(left, right, floor);
        for (int w = 0; w < _windows.Length; w++)
        {
            var window = _windows[w];
            for (int k = 0; k < Nodes; k++)
            {
                double x = window.X + window.Width * k / (Nodes - 1);
                _front.Put(w * Nodes + k, x, Tank.Height(w, k), window.Y, window.Height);
                _back.Put(w * Nodes + k, x, Tank.Height(w, k, true), window.Y, window.Height);
            }
        }
        _front.Commit();
        _back.Commit();
        dc.PushClip(_clip);
        dc.DrawGeometry(Back, null, _back.Body);
        dc.DrawGeometry(K.Orange, null, _front.Body);
        dc.DrawGeometry(Light, null, _front.Glint);
        dc.Pop();
    }

    /// <summary>Mar de fundo com o tanque já assentado: o mesmo desenho, no ritmo lento.</summary>
    sealed class Sea(TimerWater water) : IFrameSink
    {
        public double MinInterval => Tz.Water.Pace;

        public bool Step(double dt)
        {
            if (!Live)
            {
                water.Resolve();
                return false;
            }
            // Enquanto a água anda, quem move o tanque é o consumidor rápido.
            if (water.Tank.Moving) return true;
            water.Tank.Step(dt);
            water.InvalidateVisual();
            return true;
        }
    }
}

/// <summary>
/// Superfície de água reutilizada a cada quadro: o corpo e o fio de luz. Os pontos são escritos numa coleção solta
/// e trocados de uma vez, para a geometria não ser avisada ponto a ponto. Os contornos passam um pouco das bordas
/// porque quem dá a forma é o recorte.
/// </summary>
internal sealed class WaterWave
{
    const double Bleed = 2, Thread = 1.2, Fade = .08;
    readonly int _nodes;
    readonly Shape _body;
    readonly Shape? _glint;

    internal WaterWave(int nodes, bool glint)
    {
        _nodes = nodes;
        _body = new Shape(nodes + 3);
        if (glint) _glint = new Shape(2 * (nodes + 2));
    }

    internal Geometry Body => _body.Geometry;
    internal Geometry? Glint => _glint?.Geometry;

    /// <summary>Limites do quadro; vem antes dos pontos.</summary>
    internal void Frame(double left, double right, double floor)
    {
        _body.Start(left - Bleed, floor + Bleed);
        _body.Put(_nodes + 2, right + Bleed, floor + Bleed);
        _glint?.Start(left - Bleed, floor + 5 * Bleed);
    }

    /// <summary>Ponto da superfície; <paramref name="height"/> vai de 0 (fundo) a 1 (borda de cima).</summary>
    internal void Put(int node, double x, double height, double top, double size)
    {
        double y = height >= 1 ? top - Bleed : height <= 0 ? top + size + Bleed : top + size * (1 - height);
        // O fio afina até sumir ao encostar na borda de cima ou no fundo.
        double thread = Thread * Math.Clamp(Math.Min(height, 1 - height) / Fade, 0, 1);
        Edge(node + 1, x, y, thread);
        if (node == 0) Edge(0, x - Bleed, y, thread);
        if (node == _nodes - 1) Edge(_nodes + 1, x + Bleed, y, thread);
    }

    // O fio é uma fita: vai pela superfície e volta logo abaixo dela.
    void Edge(int i, double x, double y, double thread)
    {
        _body.Put(i, x, y);
        if (_glint == null) return;
        _glint.Put(i, x, y);
        _glint.Put(2 * _nodes + 3 - i, x, y + thread);
    }

    internal void Commit()
    {
        _body.Commit();
        _glint?.Commit();
    }

    sealed class Shape
    {
        readonly PathFigure _figure = new() { IsClosed = true, IsFilled = true };
        readonly PolyLineSegment _line = new();
        PointCollection _shown, _next;

        internal Shape(int count)
        {
            _shown = Points(count);
            _next = Points(count);
            _line.Points = _shown;
            _figure.Segments.Add(_line);
            Geometry.Figures.Add(_figure);
        }

        internal PathGeometry Geometry { get; } = new();

        static PointCollection Points(int count)
        {
            var points = new PointCollection(count);
            for (int i = 0; i < count; i++) points.Add(default);
            return points;
        }

        internal void Start(double x, double y)
        {
            var at = new Point(x, y);
            if (_figure.StartPoint != at) _figure.StartPoint = at;
        }

        internal void Put(int i, double x, double y) => _next[i] = new Point(x, y);

        internal void Commit()
        {
            _line.Points = _next;
            (_shown, _next) = (_next, _shown);
        }
    }
}
