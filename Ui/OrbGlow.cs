using System.Windows.Interop;

namespace TzOrbity;

/// <summary>
/// O Orb em cena, do chamado à resposta: a aura em volta da ilha (<see cref="Aura"/>, fora do contorno), o fio de luz
/// por dentro dele (<see cref="Rim"/>) e ele em pessoa no balão (<see cref="Face"/>). Um relógio só move os três; quem manda é o
/// <see cref="OrbMood"/> e o volume da voz. Parado, não pede quadros.
/// <para>A chegada: duas luzes nascem nas pontas do contorno e o acendem até se chocarem embaixo, no meio (<see cref="Meet"/>).
/// Do choque saem ondas e fagulhas para fora e um raio que sobe, vira uma fenda e abre os olhos de uma vez.</para>
/// </summary>
internal sealed class OrbGlow : IFrameSink
{
    /// <summary>Quanto a aura alcança além do contorno (DIP).</summary>
    public const double Reach = 84;
    /// <summary>Altura do balão com a esfera, onde fica o centro dela e o raio.</summary>
    public const double FaceHigh = 166, FaceLine = 59, FaceRadius = 40;
    const double FaceScale = FaceRadius / OrbBody.R;

    public FrameworkElement Aura { get; }
    public FrameworkElement Rim { get; }
    public FrameworkElement Face { get; }
    /// <summary>Volume da voz agora, de 0 a 1.</summary>
    public Func<double> Voice { get; set; } = () => 0;
    /// <summary>Quanto do tempo de espera já passou, de 0 a 1: os olhos vão se fechando de sono.</summary>
    public Func<double> Drowsy { get; set; } = () => 0;
    /// <summary>Cada quadro, antes de desenhar: a ilha confere onde a janela da aura deve estar.</summary>
    public Action? Moving { get; set; }
    /// <summary>Quanto a legenda já apareceu, de 0 a 1.</summary>
    public Action<double>? Words { get; set; }
    /// <summary>Apagou por completo.</summary>
    public Action? Gone { get; set; }

    readonly EdgePath _path = new();
    readonly OrbBody _body = new();
    readonly Random _rng = new();
    double _x, _y;              // onde o contorno começa dentro do elemento da aura
    OrbMood _mood;
    double _drift, _t, _on, _swell, _voice, _turn, _spin, _chase, _burst;
    double _in = Done;          // segundos desde o chamado; Done = sem chegada
    double _open, _openV, _lookX, _lookY, _aimX, _aimY, _nextLook, _nextBlink = 2, _lid = -1;

    public OrbGlow()
    {
        // A névoa é a parte cara, e não tem traço fino: desenhada com metade da resolução e ampliada, custa um quarto e fica igual.
        // Só o que é nítido (as luzes e as fagulhas) vai em resolução cheia.
        _fog = new Layer(DrawFog) { CacheMode = new BitmapCache(FogScale) };
        _lights = new Layer(DrawLights);
        Aura = new Grid { Children = { _fog, _lights } };
        Rim = new Layer(DrawRim);
        Face = new Layer(DrawFace);
        Rim.Visibility = Aura.Visibility = Visibility.Collapsed;
    }

    const double FogScale = .5;
    readonly Layer _fog, _lights;
    void PaintAura() { _fog.InvalidateVisual(); _lights.InvalidateVisual(); }

    sealed class Layer(Action<DrawingContext, Size> draw) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc) => draw(dc, RenderSize);
        protected override HitTestResult? HitTestCore(PointHitTestParameters p) => null;
    }

    static bool Still => !Settings.Current.Animate || SystemMotion.Snap;
    public bool Lit => _on > 0 || _burst > 0;
    // Todo quadro, e a esfera é redesenhada em todos: se um passa em branco, o WPF larga o ritmo da tela e o próximo vem 16 ou
    // 31 ms depois. Era o que fazia as luzes do envio andarem aos trancos. Quem economiza é o contorno e a aura (Repaint).
    // Fixado ao acender, porque o relógio conta quem pede todos os quadros.
    public double MinInterval => _pace;
    double _pace;

    // ---------------- Chegada ----------------

    const double Meet = .42, EyesAt = .17, Peek = .16, Done = 99;       // choque das luzes; depois dele, quando a esfera nasce; e, nela, os olhos abrem
    /// <summary>Tempo desde o choque; negativo enquanto as luzes ainda correm.</summary>
    double Boom => _in - Meet;
    bool Arriving => _in < Meet + 1.25;
    /// <summary>Parte do contorno já acesa, das pontas para o meio. As luzes aceleram até bater.</summary>
    double Drawn { get { double x = Math.Clamp(_in / Meet, 0, 1); return .35 * x + .65 * x * x * x; } }
    /// <summary>Força do choque, que se desfaz.</summary>
    double Hit => Boom < 0 || !Arriving ? 0 : Math.Exp(-Boom * 4.2);
    double Said => Math.Min(_spoken, Math.Clamp((Boom - .34) / .3, 0, 1));
    double _spoken = 1;         // a legenda nova surge no lugar da anterior
    /// <summary>Outra legenda: ela entra subindo.</summary>
    public void Speak() { if (Still || _mood == OrbMood.None) return; _spoken = 0; Words?.Invoke(0); MotionHost.Attach(this); }

    struct Ember { public Point At; public Vector Way; public double Speed, Wait, Life, Size; }
    readonly Ember[] _embers = new Ember[34];
    bool _lit;      // as fagulhas deste chamado já saíram
    double _fire = Done;        // segundos desde que elas saíram

    /// <summary>As fagulhas nascem no contorno e saem para fora, primeiro perto do choque.</summary>
    void Ignite()
    {
        _lit = true;
        _fire = 0;
        double len = _path.Length;
        for (int i = 0; i < _embers.Length; i++)
        {
            double off = (_rng.NextDouble() + _rng.NextDouble() - 1) * .46, s = len * (.5 + off);
            var p = _path.At(s);
            var along = _path.At(Math.Min(len, s + 1)) - _path.At(Math.Max(0, s - 1));
            var way = new Vector(-along.Y, along.X);
            if (way * (p - new Point(_w / 2, _h / 2)) < 0) way = -way;
            if (way.Length > 0) way.Normalize();
            way += new Vector(_rng.NextDouble() - .5, _rng.NextDouble() - .5) * .9;
            // Freia sozinha antes do fim da janela: percorre no máximo Speed / 3.
            _embers[i] = new Ember { At = p, Way = way, Speed = 60 + 110 * _rng.NextDouble(), Wait = Math.Abs(off) * .55, Life = .45 + .6 * _rng.NextDouble(), Size = 3 + 5.5 * _rng.NextDouble() };
        }
    }

    // ---------------- Reação ----------------

    OrbAct _act;
    OrbPose _pose;
    double _actAt, _side = 1, _nextAct = 3, _cheer;
    /// <summary>Um gesto agora, no lugar do que estiver no meio. Comemorar solta fagulhas em volta e papel picado no balão.</summary>
    public void Act(OrbAct act)
    {
        if (Still || act == OrbAct.None || _mood == OrbMood.None) return;
        (_act, _actAt, _side) = (act, 0, _rng.Next(2) * 2 - 1);
        _nextAct = _t + OrbActs.Length(act) + 1.6 + 2.4 * _rng.NextDouble();
        if (act == OrbAct.Cheer) { _cheer = 1; if (_path.Length > 0) Ignite(); Confetti(); }
        MotionHost.Attach(this);
    }

    // ---------------- Estado ----------------

    /// <summary>O que o Orb passou a fazer. Voltar a nada solta um último clarão.</summary>
    public void Set(OrbMood mood)
    {
        if (_mood == mood) return;
        bool woke = _mood == OrbMood.None;
        if (woke && !Lit) { MotionHost.Detach(this); _pace = Eco.Active ? 1 / 30d : 0; _open = _openV = _lookX = _lookY = _aimX = _aimY = 0; _t = 0; _nextLook = 1.6; _nextBlink = 2.9; _lid = -1; _cheer = _hears = _sends = 0; _act = OrbAct.None; _pose = default; _nextAct = 3.4; _fire = _paper = Done; _spoken = 1; Dress(); }
        // Só ao ser chamado por voz: escrever para ele não pede um espetáculo a cada frase.
        if (woke) { _in = !Lit && !Still && mood is OrbMood.Waking or OrbMood.Waiting ? 0 : Done; _lit = false; Words?.Invoke(Said); }
        if (mood == OrbMood.None && _on > .2 && !Still) _burst = 1;
        var from = _mood;
        _mood = mood;
        _since = _t;
        // Percebe que alguém começou a falar, e acena quando a pessoa termina.
        if (mood == OrbMood.Hearing) Act(OrbAct.Perk);
        else if (from == OrbMood.Hearing && mood is OrbMood.Thinking or OrbMood.Working) Act(OrbAct.Nod);
        if (mood != OrbMood.None) Aura.Visibility = Rim.Visibility = Visibility.Visible;
        if (Still) { Settle(); return; }
        MotionHost.Attach(this);
    }

    /// <summary>O estado final na hora: sem animações, ou na foto.</summary>
    public void Settle()
    {
        MotionHost.Detach(this);
        var (on, swell, _, chase) = Aim();
        (_on, _swell, _chase, _burst, _voice) = (on, swell, chase, 0, Voice());
        (_open, _openV, _lid, _in, _fire, _spoken) = (OpenTo(), 0, -1, Done, Done, 1);
        (_hears, _sends, _cheer, _act, _pose, _paper) = (Hears, Sends, 0, OrbAct.None, default, Done);
        Words?.Invoke(1);
        Moving?.Invoke();
        Repaint();
        if (!Lit) Off();
    }

    /// <summary>Folha de quadros: anda à mão, sem relógio.</summary>
    internal void Run(OrbMood mood, double seconds)
    {
        Set(mood);
        MotionHost.Detach(this);
        for (double t = 0; t < seconds; t += 1 / 60d) Step(1 / 60d);
        MotionHost.Detach(this);
    }

    /// <summary>Apaga sem despedida (ilha fechando ou escondida).</summary>
    public void Stop()
    {
        MotionHost.Detach(this);
        _mood = OrbMood.None;
        _on = _burst = 0;
        _in = _fire = _paper = Done;
        (_act, _pose) = (OrbAct.None, default);
        _spoken = 1;
        Words?.Invoke(1);
        Off();
    }

    void Off()
    {
        Aura.Visibility = Rim.Visibility = Visibility.Collapsed;
        Gone?.Invoke();
    }

    /// <summary>Presença, tamanho, giro e luzes que correm, em cada estado.</summary>
    (double On, double Swell, double Spin, double Chase) Aim() => _mood switch
    {
        OrbMood.Waking => (.6, .1, .05, 0),
        OrbMood.Waiting => (.9, .34 + .13 * Math.Sin(_t * 1.7), .07, 0),
        OrbMood.Hearing => (1, .3 + .7 * _voice, .1 + .22 * _voice, 0),
        OrbMood.Thinking => (.95, .3, .5, 1),
        OrbMood.Working => (.8, .24, .32, .7),
        OrbMood.Answering => (.62, .16 + .05 * Math.Sin(_t * 1.5) + .5 * _cheer, .06, 0),
        _ => (0, _swell, _spin, 0)
    };

    double OpenTo() => _mood switch
    {
        OrbMood.Waking => .35, OrbMood.Hearing => 1.02 + .34 * _voice, OrbMood.Thinking => .74, OrbMood.Working => .92, OrbMood.Waiting => 1 - .62 * Math.Pow(Drowsy(), 1.6), _ => 1
    };
    double Hears => _mood is OrbMood.Waiting or OrbMood.Hearing ? 1 - .7 * Drowsy() : 0;
    double Sends => _mood == OrbMood.Working ? 1 : 0;
    double _hears, _sends, _since;

    public bool Step(double dt)
    {
        dt = Math.Min(dt, .1);
        _t += dt;
        if (_in < Done) { _in = Arriving ? _in + dt : Done; if (Boom >= 0 && !_lit) Ignite(); Words?.Invoke(Said); }
        if (_spoken < 1) { _spoken = Math.Min(1, _spoken + dt / .24); Words?.Invoke(Said); }
        if (_fire < Done) _fire = _fire < 1.7 ? _fire + dt : Done;
        if (_paper < Done) _paper = _paper < 2.4 ? _paper + dt : Done;
        if (_cheer > 0) _cheer = Math.Max(0, _cheer - dt / 1.6);
        double Near(double from, double to, double rate) => from + (to - from) * (1 - Math.Exp(-dt * rate));
        _voice = Near(_voice, Voice(), 16);
        var (on, swell, spin, chase) = Aim();
        if (Arriving && _mood != OrbMood.None) on = 1;
        _on = Near(_on, on, _mood == OrbMood.None ? 5.5 : 7);
        _swell = Near(_swell, swell, 9);
        _spin = Near(_spin, spin, 4);
        _chase = Near(_chase, chase, 6);
        _hears = Near(_hears, Hears, 7);
        _sends = Near(_sends, Sends, 5);
        _turn = (_turn + _spin * dt) % 1;
        _drift += dt * (.5 + .7 * _swell + 1.5 * _voice + 1.6 * _chase);
        if (_burst > 0) _burst = Math.Max(0, _burst - dt / .7);
        StepEyes(dt, Near);
        Moving?.Invoke();
        Repaint();
        if (_mood != OrbMood.None || _on > .01 || _burst > 0) return true;
        _on = 0;
        Off();
        return false;
    }

    void StepEyes(double dt, Func<double, double, double, double> near)
    {
        // Mola solta: as pálpebras passam um pouco do ponto ao abrir.
        bool shut = Boom < EyesAt + Peek;
        if (!shut && _in < Done && _open == 0) _openV = 11;       // abre num estalo
        if (shut) _open = _openV = 0;
        else _openV += ((OpenTo() - _open) * 190 - _openV * 15) * dt;
        _open += _openV * dt;
        // Entre um gesto e outro ele olha em volta, encara quem fala, olha para cima pensando, segue o que envia e lê a resposta.
        if (_t > _nextLook)
        {
            bool idle = _mood == OrbMood.Waiting;
            double far = idle ? .6 : .18;
            _aimX = (_rng.NextDouble() * 2 - 1) * far;
            _aimY = (_rng.NextDouble() * 2 - 1) * far * .5;
            _nextLook = _t + (idle ? .8 : 1.4) + _rng.NextDouble() * 1.6;
        }
        double t = _t - _since;
        var (x, y, lean) = _mood switch
        {
            OrbMood.Waiting => (_aimX, _aimY, 2.5 * Math.Sin(_t * .9)),
            OrbMood.Hearing => (_aimX, _aimY + .22 * _voice, 4 * Math.Sin(_t * 1.3)),
            OrbMood.Thinking => (.72 * Math.Sin(_t * 2.1), -.55 + .12 * Math.Cos(_t * 4.2), 6 * Math.Sin(_t * 1.05)),
            // As luzes vão da esquerda para a direita: ele as solta com o olhar e volta para buscar outra.
            OrbMood.Working => (Sweep(_t * .52 * 2.5), .05, 3 * Sweep(_t * .52 * 2.5)),
            // Lê três linhas junto com a pessoa, depois volta a olhar para ela.
            OrbMood.Answering when t is > .5 and < 3.2 && _reads => (Sweep((t - .5) / .9), .5, 0),
            _ => (_aimX, _aimY, 1.5 * Math.Sin(_t * 1.1))
        };
        if (_act == OrbAct.None && _t > _nextAct && !Arriving) Act(OrbActs.Idle(_mood, Drowsy(), _rng.NextDouble()));
        var to = new OrbPose(Tilt: lean);
        if (_act != OrbAct.None)
        {
            _actAt += dt;
            var pose = OrbActs.Pose(_act, _actAt, _side);
            to = pose with { Tilt = pose.Tilt + lean * (1 - pose.Hold) };
            if (_actAt >= OrbActs.Length(_act)) _act = OrbAct.None;
        }
        // Cola no gesto, mas sem salto quando um interrompe o outro.
        _pose = _pose.Toward(to, 1 - Math.Exp(-dt * 34));
        _quiet += ((_act == OrbAct.Confused ? 1 : 0) - _quiet) * (1 - Math.Exp(-dt * 12));
        _lookX = near(_lookX, x + (to.LookX - x) * to.Hold, 14);
        _lookY = near(_lookY, y + (to.LookY - y) * to.Hold, 14);
        if (_lid >= 0 && (_lid += dt) > Tz.Eyes.BlinkTime) _lid = -1;
        if (_t > _nextBlink) { _lid = 0; _nextBlink = _t + Tz.Eyes.BlinkMin + _rng.NextDouble() * Tz.Eyes.BlinkSpread; }
    }

    /// <summary>De -0,7 a 0,7 devagar, e a volta num pulo só: olhos lendo uma linha.</summary>
    static double Sweep(double t) { double p = t - Math.Floor(t); return p < .8 ? -.7 + 1.4 * p / .8 : .7 - 1.4 * (p - .8) / .2; }
    bool _reads;
    /// <summary>A resposta tem texto para ler.</summary>
    public bool Reads { set => _reads = value; }

    double _drawnAt = -1, _rimAt = -1;
    void Repaint()
    {
        // A janela de fora é a parte cara e é só névoa: metade dos quadros basta (e menos ainda na máquina que não acompanha: a esfera vem primeiro). O contorno gira devagar: em tela rápida, um sim, um não.
        if (_t - _drawnAt > 1 / 32d / MotionHost.Quality || Arriving || _t < _drawnAt || Still) { _drawnAt = _t; Turn(_outer, _haloInk); PaintAura(); }
        if (_t - _rimAt > .0095 / (MotionHost.Quality * MotionHost.Quality) || Arriving || _t < _rimAt || Still || !Face.IsVisible) { _rimAt = _t; Turn(_flow, _softInk); Rim.InvalidateVisual(); }
        if (Face.IsVisible) Face.InvalidateVisual();
    }

    // ---------------- Forma ----------------

    /// <summary>A forma da ilha neste quadro, em coordenadas próprias: o contorno começa em (0, 0).</summary>
    public void Body(double w, double h, double radius) { if (_path.Body(0, w, h, radius, radius)) { (_l, _r, _top, _bottom, _tip) = (0, w, radius, radius, 0); Reshape(w, h); } }
    public void Notch(double w, double h, double ear, double bottom, double shoulder, bool closed)
    {
        if (!_path.Notch(w, h, ear, bottom, 0, shoulder, closed)) return;
        (_l, _r, _top, _bottom, _tip) = (ear, w - ear, Math.Max(0, -shoulder), bottom, Math.Max(0, shoulder));
        Reshape(w, h);
    }
    double _l, _r, _top, _bottom, _tip;     // lados, raios e tamanho do ombro
    /// <summary>Onde a ilha está dentro do elemento da aura, e dentro das camadas dela.</summary>
    public void Place(double x, double y, double rim) { _x = x; _y = y; _rimX = rim; }
    double _rimX, _w, _h;

    readonly StreamGeometry _line = new();
    void Reshape(double w, double h)
    {
        _w = w; _h = h;
        using (var ctx = _line.Open()) _path.Trace(ctx, 0, _path.Length);
        Around(_out, 0);
        if (_path.Closed) _fade = null;
        else if (_fade == null || _fade.EndPoint.Y != _tip + 12)
        {
            _fade = new LinearGradientBrush(Colors.Transparent, Colors.Black, new Point(0, 0), new Point(0, _tip + 12)) { MappingMode = BrushMappingMode.Absolute };
            _fade.Freeze();
        }
        if (Lit) { PaintAura(); Rim.InvalidateVisual(); }
    }

    /// <summary>
    /// O contorno visto de fora, afastado <paramref name="d"/>. No Clássico as laterais seguem para além da borda da tela: riscar o
    /// contorno aberto cortava a luz a prumo nas pontas dele, e sobrava um degrau em cada canto de cima.
    /// </summary>
    void Around(StreamGeometry into, double d)
    {
        double l = _l - d, r = _r + d, b = _h + d, low = Math.Max(0, Math.Min(_bottom + d, (r - l) / 2)), high = Math.Max(0, Math.Min(_top + d, (r - l) / 2));
        using var c = into.Open();
        void Bend(double x, double y, double radius) => c.ArcTo(new Point(x, y), new Size(radius, radius), 0, false, SweepDirection.Counterclockwise, true, true);
        if (_path.Closed) { c.BeginFigure(new Point(l + high, -d), false, true); Bend(l, high - d, high); }
        else c.BeginFigure(new Point(l, -Reach), false, false);
        c.LineTo(new Point(l, b - low), true, true);
        Bend(l + low, b, low);
        c.LineTo(new Point(r - low, b), true, true);
        Bend(r, b - low, low);
        if (!_path.Closed) { c.LineTo(new Point(r, -Reach), true, true); return; }
        c.LineTo(new Point(r, high - d), true, true);
        Bend(r - high, -d, high);
    }
    readonly StreamGeometry _out = new(), _lead = new();
    readonly StreamGeometry[] _wave = [new(), new(), new()];
    LinearGradientBrush? _fade;       // Clássico: o fio de luz some antes da borda da tela, em vez de acabar cortado

    // ---------------- Tinta ----------------

    // As cores do cometa do app: acento, céu e violeta. Um degradê reto que gira em volta do centro: ao longo do contorno, as
    // cores correm. Uma caneta por camada, porque o desenho guarda a referência e não o valor.
    // Muitas canetas fracas em vez de poucas fortes: com poucas, a borda de cada uma aparecia como um degrau.
    static readonly double[] Wide = Enumerable.Range(0, 14).Select(i => 66 * Math.Pow(.84, i)).ToArray();
    static readonly double[] Faint = Enumerable.Range(0, 14).Select(i => .018 + .075 * Math.Pow(i / 13d, 2)).ToArray();
    const int Inner = 7;        // canetas do brilho de dentro
    readonly LinearGradientBrush _flow = Flow(), _outer = Flow();
    // Uma tinta por caneta, com a transparência nela: PushOpacity faria uma imagem intermediária para cada camada.
    readonly LinearGradientBrush[] _haloInk = Wide.Select(_ => Flow()).ToArray(), _softInk = Enumerable.Range(0, Inner).Select(i => { var ink = Flow(); ink.Opacity = .045 + .012 * i; return ink; }).ToArray();
    static LinearGradientBrush Flow() => new() { MappingMode = BrushMappingMode.Absolute, SpreadMethod = GradientSpreadMethod.Reflect };
    readonly Pen[] _halo = new Pen[Wide.Length];
    readonly Pen[] _soft = new Pen[Inner];
    readonly Pen[] _shock = new Pen[7];
    static readonly double[] ShockWide = [34, 25, 18, 12, 7.5, 4, 1.6], ShockLight = [.035, .045, .06, .08, .12, .2, .55];
    Brush? _tintA, _tintB;
    Pen? _ray, _ring;
    Pen? _core, _hot;
    Brush[] _mist = [];
    Brush? _spark, _wash;
    Color _dressed;

    void Dress()
    {
        var accent = CometStage.Vivid(K.Accent.Color);
        if (_mist.Length > 0 && accent == _dressed) return;
        _dressed = accent;
        Color sky = ((SolidColorBrush)K.Sky).Color, violet = ((SolidColorBrush)K.Violet).Color, white = ((SolidColorBrush)K.White).Color;
        Color[] ring = [accent, FK.Lerp(accent, sky, .55), sky, FK.Lerp(sky, violet, .5), violet, FK.Lerp(violet, accent, .5)];
        foreach (var flow in _haloInk.Concat(_softInk).Append(_flow).Append(_outer))
        {
            flow.GradientStops.Clear();
            for (int i = 0; i <= ring.Length; i++) flow.GradientStops.Add(new GradientStop(ring[i % ring.Length], (double)i / ring.Length));
        }
        Pen Line(double width) => new(_flow, width) { LineJoin = PenLineJoin.Round };
        for (int i = 0; i < Wide.Length; i++) _halo[i] = new Pen(_haloInk[i], Wide[i]) { LineJoin = PenLineJoin.Round };
        for (int i = 0; i < Inner; i++) _soft[i] = new Pen(_softInk[i], 8) { LineJoin = PenLineJoin.Round };
        for (int i = 0; i < _shock.Length; i++) _shock[i] = new Pen(_outer, ShockWide[i]) { LineJoin = PenLineJoin.Round };
        static Brush Flat(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        _tintA = Flat(accent); _tintB = Flat(violet);
        _paints = [_tintA, Flat(sky), _tintB, Flat(white)];
        _ask ??= Letter("?", 26); _zed ??= Letter("z", 17);
        _ray = new Pen(Flat(FK.Lerp(accent, white, .6)), 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; _ray.Freeze();
        _ring = new Pen(_tintB, 2); _ring.Freeze();
        for (int i = 0; i < Bars; i++)
        {
            double u = (double)i / (Bars - 1) * 2;
            var tint = u < 1 ? FK.Lerp(accent, sky, u) : FK.Lerp(sky, violet, u - 1);
            _bars[i] = new Pen(Flat(tint with { A = (byte)Math.Round(255 * (.25 + .75 * (1 - (double)i / Bars))) }), 3.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            _bars[i].Freeze();
        }
        _core = Line(4.6);
        _hot = new Pen(new SolidColorBrush(white), 1.8);
        static Brush Radial(params (Color C, double A, double At)[] stops)
        {
            var b = new RadialGradientBrush();
            foreach (var (c, a, at) in stops) b.GradientStops.Add(new GradientStop(c with { A = (byte)Math.Round(255 * a) }, at));
            b.Freeze();
            return b;
        }
        const int tones = 24;
        _mist = new Brush[tones];
        for (int i = 0; i < tones; i++)
        {
            double u = (double)i / tones * ring.Length;
            var c = FK.Lerp(ring[(int)u], ring[((int)u + 1) % ring.Length], u - (int)u);
            _mist[i] = Radial((c, .62, 0), (c, .34, .35), (c, .1, .7), (c, 0, 1));
        }
        _spark = Radial((white, 1, 0), (FK.Lerp(accent, white, .75), .62, .18), (accent, .24, .5), (accent, 0, 1));
        _wash = Radial((accent, .26, 0), (violet, .1, .55), (violet, 0, 1));
    }

    void Turn(LinearGradientBrush flow, LinearGradientBrush[] more)
    {
        double a = _turn * 2 * Math.PI, r = Math.Max(1, _w * .32 + _h * .3);
        var d = new Vector(Math.Cos(a) * r, Math.Sin(a) * r);
        var mid = new Point(_w / 2, _h / 2);
        flow.StartPoint = mid - d; flow.EndPoint = mid + d;
        foreach (var ink in more) { ink.StartPoint = flow.StartPoint; ink.EndPoint = flow.EndPoint; }
    }

    // ---------------- Desenho ----------------

    double Flare => _burst > 0 ? Math.Sin(Math.PI * Math.Min(1, (1 - _burst) * 1.1 + .05)) : 0;

    /// <summary>As luzes nítidas da aura, por cima da névoa.</summary>
    void DrawLights(DrawingContext dc, Size size)
    {
        double len = _path.Length;
        if (!Lit || len <= 0 || _mist.Length == 0) return;
        dc.PushTransform(new TranslateTransform(_x, _y));
        dc.PushOpacity(Math.Clamp(Math.Max(_on, Flare * .9), 0, 1));
        Chasers(dc, len, 34);
        if (Arriving) DrawArrival(dc, len);
        DrawEmbers(dc);
        dc.Pop();
        dc.Pop();
    }

    void DrawFog(DrawingContext dc, Size size)
    {
        double len = _path.Length;
        if (!Lit || len <= 0 || _mist.Length == 0) return;
        double flare = Flare;
        dc.PushTransform(new TranslateTransform(_x, _y));
        dc.PushOpacity(Math.Clamp(Math.Max(_on, flare * .9), 0, 1));
        // Névoa: manchas largas que respiram fora de compasso. Com a voz elas crescem para fora.
        int n = Math.Clamp((int)(len / 34), 12, 72);
        double grow = _swell + flare * .55 + .9 * Hit, drawn = Drawn;
        // Além das pontas do contorno aberto a névoa continua, para não rarear junto da borda da tela.
        int extra = _path.Closed ? 0 : 4;
        for (int i = 0; i < n + extra; i++)
        {
            double u = i < n ? (double)i / n : i % 2;
            double seen = drawn >= 1 ? 1 : Math.Clamp((drawn - 2 * Math.Min(u, 1 - u)) * 9, 0, 1);
            if (seen <= 0) continue;
            double wave = .5 + .5 * Math.Sin(2 * Math.PI * 3 * u + _t * 2.3) * Math.Sin(2 * Math.PI * 2 * u - _t * 1.5 + 1.3);
            double r = Math.Min(Reach - 2, 36 + 56 * grow * (.4 + .6 * wave));
            double thick = seen * Math.Clamp(.36 + .55 * grow * (.4 + .6 * wave), 0, 1);
            var at = i < n ? _path.At(u * len) : new Point(i % 2 == 0 ? _l : _r, -34 * (1 + (i - n) / 2));
            dc.DrawEllipse(Dim.Of(_mist[(int)((u + _turn) * _mist.Length) % _mist.Length], thick), null, at, r, r);
        }
        double whole = Math.Clamp(Boom / .1, 0, 1);
        for (int i = 0; whole > 0 && i < _halo.Length; i++)
        {
            _halo[i].Thickness = Wide[i] * (.8 + .5 * Math.Min(1.3, grow));
            _halo[i].Brush.Opacity = Faint[i] * whole;
            dc.DrawGeometry(null, _halo[i], _out);
        }
        dc.Pop();
        dc.Pop();
    }

    /// <summary>Do lado de fora: as luzes que correm, as ondas do choque e as fagulhas.</summary>
    void DrawArrival(DrawingContext dc, double len)
    {
        Racers(dc, len, 40);
        for (int k = 0; k < _wave.Length; k++)
        {
            double p = (Boom - k * .13) / .7;
            if (p is <= 0 or >= 1) continue;
            double far = 1 - Math.Pow(1 - p, 2.4);
            Around(_wave[k], 2 + (Reach - 16) * far);
            for (int i = 0; i < _shock.Length; i++)
            {
                dc.PushOpacity(ShockLight[i] * Math.Pow(1 - p, 1.5) * (1 - .28 * k));
                dc.DrawGeometry(null, _shock[i], _wave[k]);
                dc.Pop();
            }
        }
    }

    void DrawEmbers(DrawingContext dc)
    {
        if (_fire >= Done) return;
        foreach (var e in _embers)
        {
            double t = _fire - e.Wait;
            if (t <= 0 || t >= e.Life) continue;
            double left = 1 - t / e.Life, size = e.Size * (.5 + .5 * left);
            dc.DrawEllipse(Dim.Of(_spark, left * 1.8), null, e.At + e.Way * (e.Speed * (1 - Math.Exp(-3 * t)) / 3), size, size);
        }
    }

    /// <summary>As duas luzes que acendem o contorno, uma de cada ponta, com cauda; no choque viram um clarão só.</summary>
    void Racers(DrawingContext dc, double len, double radius)
    {
        if (Boom >= 0)
        {
            double k = Math.Exp(-Boom * 7);
            if (k < .02) return;
            dc.PushOpacity(k);
            dc.DrawEllipse(_spark, null, _path.At(len / 2), radius * (1.2 + 3.4 * (1 - k)), radius * (.9 + .7 * (1 - k)));
            dc.Pop();
            return;
        }
        const int tail = 12;
        double head = Drawn * len / 2;
        for (int k = tail - 1; k >= 0; k--)
        {
            double s = head - k * (3 + 9 * _in / Meet), u = 1 - (double)k / tail;
            if (s < 0) continue;
            var ink = Dim.Of(_spark, u * u * (k == 0 ? 1 : .45));
            double r = radius * (.3 + .7 * u);
            dc.DrawEllipse(ink, null, _path.At(s), r, r);
            dc.DrawEllipse(ink, null, _path.At(len - s), r, r);
        }
    }

    /// <summary>Pensando: duas luzes opostas correm pelo contorno, com cauda.</summary>
    void Chasers(DrawingContext dc, double len, double radius)
    {
        if (_chase < .01 || _spark == null) return;
        const int tail = 9;
        double head = _t * .42 * len;
        for (int side = 0; side < 2; side++)
            for (int k = tail - 1; k >= 0; k--)
            {
                double u = 1 - (double)k / tail, s = head + side * len / 2 - k * 9;
                // O contorno aberto (Clássico) não dá a volta: a luz vai e vem.
                if (!_path.Closed) { s = ((s % (2 * len)) + 2 * len) % (2 * len); if (s > len) s = 2 * len - s; }
                dc.DrawEllipse(Dim.Of(_spark, _chase * u * u * (k == 0 ? .95 : .4)), null, _path.At(s), radius * (.35 + .65 * u), radius * (.35 + .65 * u));
            }
    }

    void DrawRim(DrawingContext dc, Size size)
    {
        if (!Lit || _path.Length <= 0 || _core == null) return;
        dc.PushTransform(new TranslateTransform(_rimX, 0));
        if (_fade != null) dc.PushOpacityMask(_fade);
        dc.PushOpacity(Math.Clamp(Math.Max(_on, _burst), 0, 1));
        var line = _line;
        if (Boom < 0)
        {
            double to = Drawn * _path.Length / 2;
            using (var c = _lead.Open()) { _path.Trace(c, 0, to); _path.Trace(c, _path.Length - to, _path.Length); }
            line = _lead;
        }
        // Só a metade de dentro aparece: a ilha recorta a outra.
        for (int i = 0; i < Inner; i++)
        {
            _soft[i].Thickness = (14 + 20 * _swell) * (1 - i / (Inner + 1d));
            dc.DrawGeometry(null, _soft[i], line);
        }
        dc.DrawGeometry(null, _core, line);
        double hot = Math.Clamp(.18 + .55 * _voice + .6 * _burst + Hit, 0, 1);
        _hot!.Brush.Opacity = hot; dc.DrawGeometry(null, _hot, line);
        Chasers(dc, _path.Length, 17);
        if (Arriving) Racers(dc, _path.Length, 24);
        if (_fade != null) dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    void DrawFace(DrawingContext dc, Size size)
    {
        if (_wash == null || size.Width <= 0) return;
        double mid = size.Width / 2, boom = Boom, seen = boom - EyesAt;
        double flash = Arriving ? Math.Exp(-Math.Max(0, seen) * 6) : 0, glow = 1 + .22 * _voice + .9 * flash;
        dc.DrawEllipse(Dim.Of(_wash, _on * (.75 + .25 * _voice) * Math.Clamp(seen / .08, 0, 1)), null, new Point(mid, FaceLine), 150 * glow, 58 * glow);
        // Em dúvida, a onda abre lugar para as interrogações.
        DrawSides(dc, mid, Math.Clamp(seen / .3, 0, 1) * _on * (1 - _quiet));
        DrawPaper(dc, mid);
        if (Arriving) Awaken(dc, mid, boom, seen);
        if (seen < 0) return;
        double lid = _lid >= 0 ? EyeBall.Lid(_lid) : 1;
        // Nasce num salto e assenta, como uma bolha.
        double born = Arriving ? 1 - Math.Exp(-seen * 9) * Math.Cos(seen * 15) : 1;
        _body.Draw(dc, new Point(mid, FaceLine), Math.Max(.01, born) * FaceScale, new OrbLook(_t, _drift, Math.Min(1, .62 + .4 * _swell + .3 * flash), _voice, _hears, _chase * (1 - _sends),
            Math.Max(_cheer, flash) * .8, Math.Clamp(_open, 0, 1.4) * lid, _lookX * .8, _lookY * .8, _pose));
        DrawMarks(dc, mid, FaceLine + _pose.Y);
    }

    /// <summary>Gira e estica em volta do meio dos olhos.</summary>
    internal static Matrix Bend(double x, double y, double tilt, double wide, double tall)
    {
        var m = Matrix.Identity;
        m.Scale(wide, tall);
        m.Rotate(tilt);
        m.Translate(x, y);
        return m;
    }

    Geometry? _ask, _zed;
    double _quiet;
    static Geometry Letter(string text, double size)
    {
        var words = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(K.Font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, Brushes.White, 1);
        var g = words.BuildGeometry(new Point(-words.Width / 2, -words.Height / 2));
        g.Freeze();
        return g;
    }

    /// <summary>Em dúvida, interrogações sobem ao lado; com sono, um "z" escapa.</summary>
    void DrawMarks(DrawingContext dc, double mid, double line)
    {
        void Mark(Geometry? what, Brush? ink, double x, double y, double tilt, double size, double a)
        {
            if (what == null || a <= .01) return;
            dc.PushOpacity(Math.Min(1, a));
            dc.PushTransform(new MatrixTransform(Bend(x, y, tilt, size, size)));
            dc.DrawGeometry(ink, null, what);
            dc.Pop(); dc.Pop();
        }
        if (_act == OrbAct.Confused)
            for (int i = 0; i < 2; i++)
            {
                double p = (_actAt - .3 - i * .45) / 1.7;
                if (p is <= 0 or >= 1) continue;
                double way = i == 0 ? _side : -_side, pop = Math.Min(1, p * 7);
                Mark(_ask, i == 0 ? _tintA : _tintB, mid + way * (82 + 12 * p), line + 6 - 22 * p, way * 14 + 8 * Math.Sin(p * 9), (i == 0 ? 1 : .72) * pop * (1.25 - .25 * pop), Math.Min(1, (1 - p) * 3) * _on);
            }
        double nap = Math.Clamp((Drowsy() - .55) / .2, 0, 1);
        if (nap <= 0 || _mood != OrbMood.Waiting) return;
        for (int i = 0; i < 2; i++)
        {
            double p = (_t * .42 + i * .5) % 1;
            Mark(_zed, _tintB, mid + 50 + 18 * p + 3 * Math.Sin(p * 8), line - 26 - 16 * p, 12, .55 + .5 * p, nap * Math.Sin(Math.PI * p) * _on);
        }
    }

    struct Paper { public Vector Way; public double Spin, Size, Wait; public int Ink; }
    readonly Paper[] _papers = new Paper[34];
    double _paper = Done;
    Brush[] _paints = [];

    void Confetti()
    {
        _paper = 0;
        for (int i = 0; i < _papers.Length; i++)
        {
            double a = -Math.PI * (.08 + .84 * _rng.NextDouble());
            _papers[i] = new Paper { Way = new Vector(Math.Cos(a) * 1.5, Math.Sin(a)) * (110 + 210 * _rng.NextDouble()), Spin = (_rng.NextDouble() - .5) * 900, Size = 3 + 2.6 * _rng.NextDouble(), Wait = i % 2 * .48 + .12, Ink = i % 4 };
        }
    }

    /// <summary>Papel picado que sai dos olhos a cada pulo, freia no ar e some antes de cobrir a legenda.</summary>
    void DrawPaper(DrawingContext dc, double mid)
    {
        if (_paper >= Done || _paints.Length == 0) return;
        foreach (var p in _papers)
        {
            double t = _paper - p.Wait;
            if (t is <= 0 or >= 1.5) continue;
            double go = (1 - Math.Exp(-2.6 * t)) / 2.6, x = p.Way.X * go, y = p.Way.Y * go + 34 * t * t;
            double a = Math.Clamp((1.5 - t) * 2.2, 0, 1) * Math.Clamp((44 - y) / 12, 0, 1) * _on;
            if (a <= .01) continue;
            // O giro no ar: a largura abre e fecha.
            dc.PushTransform(new MatrixTransform(Bend(mid + x, FaceLine + y, p.Spin * t, .25 + .75 * Math.Abs(Math.Cos(t * 7 + p.Spin)), 1)));
            dc.DrawRectangle(Dim.Of(_paints[p.Ink], a), null, new Rect(-p.Size / 2, -p.Size * .8, p.Size, p.Size * 1.6));
            dc.Pop();
        }
    }

    const int Bars = 11;
    const double BarFrom = 72, BarGap = 9.5;
    readonly Pen[] _bars = new Pen[Bars];

    /// <summary>
    /// Dos dois lados da esfera. Ouvindo, uma onda que nasce nela e cresce com a voz; em silêncio, uma fila de pontos que
    /// respira. Enviando, luzes que atravessam por trás dela, da esquerda para a direita, sempre no mesmo passo.
    /// </summary>
    void DrawSides(DrawingContext dc, double mid, double light)
    {
        if (light <= .01 || _bars[0] == null) return;
        if (_hears > .01)
        {
            dc.PushOpacity(Math.Min(1, light * _hears));
            for (int i = 0; i < Bars; i++)
            {
                double fade = 1 - (double)i / Bars, wave = .5 + .5 * Math.Sin(_t * 8.5 - i * .95), other = .5 + .5 * Math.Sin(_t * 5.3 - i * 1.7 + 1);
                double tall = 1.1 * (.5 + .5 * Math.Sin(_t * 2.6 - i * .6)) + _voice * (4 + 19 * wave * other) * (.35 + .65 * fade), x = BarFrom + i * BarGap;
                dc.DrawLine(_bars[i], new Point(mid - x, FaceLine - tall), new Point(mid - x, FaceLine + tall));
                dc.DrawLine(_bars[i], new Point(mid + x, FaceLine - tall), new Point(mid + x, FaceLine + tall));
            }
            dc.Pop();
        }
        if (_sends <= .01) return;
        const int flying = 5;
        const double far = 178;
        for (int k = 0; k < flying; k++)
        {
            double p = (_t * .52 + (double)k / flying) % 1, x = -far + 2 * far * p;
            // A esfera é desenhada por cima: a luz entra de um lado e sai do outro.
            double seen = Math.Clamp((far - Math.Abs(x)) / 50, 0, 1) * light * _sends;
            if (seen <= .01) continue;
            for (int j = 5; j >= 0; j--)
            {
                double r = 7.5 - j * .8;
                dc.DrawEllipse(Dim.Of(_spark, seen * (1 - j / 6d) * (j == 0 ? 1 : .5)), null, new Point(mid + x - j * 5, FaceLine), r, r * .8);
            }
        }
    }

    /// <summary>O raio sobe do choque, se abre numa fenda de luz e dela a esfera estala, com raios e um anel que se abre.</summary>
    void Awaken(DrawingContext dc, double mid, double boom, double seen)
    {
        void Light(double x, double y, double rx, double ry, double a)
        {
            if (a <= .01) return;
            dc.DrawEllipse(Dim.Of(_spark, a), null, new Point(x, y), rx, ry);
        }
        double climb = boom / .1;
        if (climb is > 0 and < 1.6)
            for (int k = 0; k < 7; k++)
            {
                double p = Math.Clamp(climb - k * .05, 0, 1);
                Light(mid, FaceHigh + (FaceLine - FaceHigh) * (1 - (1 - p) * (1 - p)), 5, 22, (1 - k / 7d) * Math.Clamp((1.6 - climb) / .5, 0, 1));
            }
        double slit = Math.Clamp((boom - .07) / .12, 0, 1), rest = Math.Clamp(1 - seen / .2, 0, 1);
        if (slit > 0 && rest > 0)
        {
            double wide = 118 * (1 - Math.Pow(1 - slit, 3));
            Light(mid, FaceLine, wide * 1.25, 16, .7 * rest);
            Light(mid, FaceLine, wide, 3.4, rest);
        }
        if (seen < 0) return;
        double q = seen / .5;
        if (q < 1 && _ray != null)
        {
            // Riscos de velocidade em volta do rosto, em elipse: o balão é bem mais largo que alto.
            dc.PushOpacity(Math.Pow(1 - q, 1.8) * .5);
            double near = .5 + .9 * Math.Sqrt(q), len = .34 * (1 - q);
            for (int i = 0; i < 22; i++)
            {
                double a = (i + .5 * (i * 7 % 3) / 3) / 22d * 2 * Math.PI, c = Math.Cos(a) * 128, s = Math.Sin(a) * 50, from = near + .12 * (i * 5 % 4);
                dc.DrawLine(_ray, new Point(mid + c * from, FaceLine + s * from), new Point(mid + c * (from + len), FaceLine + s * (from + len)));
            }
            dc.Pop();
        }
        double wideRing = seen / .45;
        if (wideRing >= 1 || _ring == null) return;
        dc.PushOpacity(Math.Pow(1 - wideRing, 1.6) * .8);
        double r = FaceRadius * (.6 + 1.7 * (1 - Math.Pow(1 - wideRing, 2.2)));
        dc.DrawEllipse(null, _ring, new Point(mid, FaceLine), r, r);
        dc.Pop();
    }
}

/// <summary>
/// A mesma tinta mais transparente. PushOpacity com um desenho só dentro dá a mesma imagem, mas abre uma camada
/// intermediária a cada vez, e o Orb desenha dezenas por quadro. Em 64 degraus: menos do que o olho separa.
/// </summary>
static class Dim
{
    const int Steps = 64;
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Brush, Brush?[]> Made = new();

    public static Brush? Of(Brush? ink, double a)
    {
        int step = (int)Math.Round(Math.Clamp(a, 0, 1) * Steps);
        if (ink == null || step == Steps) return ink;
        if (step == 0) return null;
        ref var made = ref Made.GetValue(ink, static _ => new Brush?[Steps])[step];
        if (made != null) return made;
        made = ink.Clone();
        made.Opacity = ink.Opacity * step / Steps;
        made.Freeze();
        return made;
    }
}

/// <summary>
/// Janela da aura: a da ilha é recortada na silhueta, então a luz de fora mora aqui, logo abaixo dela na ordem Z e
/// transparente ao mouse. Do tamanho da ilha mais a aura: janela em camadas custa pela área. Só existe na tela com o Orb.
/// </summary>
sealed class OrbAuraWindow : Window
{
    IntPtr _hwnd;
    (int L, int T, int W, int H) _at;

    public OrbAuraWindow(UIElement stage)
    {
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
        Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Focusable = false;
        IsHitTestVisible = false; Topmost = true; WindowStartupLocation = WindowStartupLocation.Manual;
        Left = 0; Top = 0; Width = 1; Height = 1; Content = stage;
        ScreenCapture.Watch(this);
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            int ex = Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE);
            Native.SetWindowLong(_hwnd, Native.GWL_EXSTYLE, ex | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
        };
    }

    public IntPtr Handle => _hwnd;

    /// <summary>Retângulo em pixels do sistema, logo abaixo da ilha.</summary>
    public void Follow(IntPtr island, int left, int top, int width, int height, double dpi)
    {
        var at = (left, top, width, height);
        if (IsVisible && at == _at) return;
        if (width != _at.W || height != _at.H) { Width = width / dpi; Height = height / dpi; }
        _at = at;
        if (!IsVisible) Show();
        Native.SetWindowPos(_hwnd, island, left, top, width, height, Native.SWP_NOACTIVATE);
    }
}
