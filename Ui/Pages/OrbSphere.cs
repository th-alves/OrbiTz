namespace TzOrbity;

/// <summary>
/// O Orb em pessoa, na página dele: uma esfera de luz com os olhos da ilha dentro. As cores correm com o que ele está
/// fazendo, a coroa de traços cresce com a voz e os olhos seguem o mouse. Sem ninguém por perto, para e não pede quadros.
/// </summary>
sealed class OrbSphere : FrameworkElement, IFrameSink
{
    /// <summary>Lado do elemento, que é a própria esfera; a luz e a coroa passam dele em até <see cref="Spill"/>.</summary>
    public const double Size = 2 * OrbBody.R, Spill = OrbBody.Spill;
    const double R = OrbBody.R;

    static readonly Point Mid = new(R, R);

    readonly OrbBody _body = new();
    readonly Random _rng = new();

    OrbMood _mood;
    bool _ready, _attached, _shown;
    double _t = 1.3, _flow, _energy = .3, _voice, _hears, _busy, _pop;
    double _open = 1, _openV, _lookX, _lookY, _aimX, _aimY, _lid = -1, _nextBlink = 3, _calm;
    OrbAct _act;
    OrbPose _pose;
    double _actAt, _side = 1;

    public OrbSphere()
    {
        Width = Height = Size;
        Loaded += (_, _) => SyncLoop();
        Unloaded += (_, _) => SyncLoop();
        IsVisibleChanged += (_, _) => SyncLoop();
    }

    static bool Moves => Settings.Current.Animate && !SystemMotion.Snap && IslandWindow.Instance?.RenderOnly != true;
    static bool Eyes => Settings.Current.EyesEnabled;
    // Todo quadro, ou o olhar anda aos trancos. Fixado ao entrar no relógio: ele conta quem pede todos.
    double IFrameSink.MinInterval => _pace;
    double _pace;

    /// <summary>O que ele está fazendo; <paramref name="ready"/> = parado, mas escutando o chamado.</summary>
    public void Set(OrbMood mood, bool ready)
    {
        if (mood != _mood)
        {
            if (mood == OrbMood.Hearing) Act(OrbAct.Perk);
            else if (_mood == OrbMood.Hearing && mood is OrbMood.Thinking or OrbMood.Working) Act(OrbAct.Nod);
            if (_mood == OrbMood.None) _pop = 1;
        }
        (_mood, _ready) = (mood, ready);
        Wake();
    }

    /// <summary>A página abriu: ele acorda.</summary>
    public void Greet()
    {
        _shown = true;
        if (Moves && Eyes) { _open = _openV = 0; _pop = 1; }
        Wake();
    }

    public void Rest() { _shown = false; (_act, _pose) = (OrbAct.None, default); (_aimX, _aimY) = (0, 0); SyncLoop(); }

    /// <summary>Um gesto: comemora, estranha, acena.</summary>
    public void Act(OrbAct act)
    {
        if (!Moves || act == OrbAct.None) return;
        (_act, _actAt, _side) = (act, 0, _rng.Next(2) * 2 - 1);
        if (act is OrbAct.Proud or OrbAct.Cheer) _pop = 1;
        Wake();
    }

    /// <summary>O mouse andou: <paramref name="at"/> nas coordenadas da esfera.</summary>
    public void Look(Point at)
    {
        var (x, y) = EyeBall.Aim(at.X - R, at.Y - R, 130);
        if (Math.Abs(x - _aimX) < .002 && Math.Abs(y - _aimY) < .002) return;
        (_aimX, _aimY) = (x, y);
        Wake();
    }

    void Wake() { _calm = 0; SyncLoop(); InvalidateVisual(); }

    void SyncLoop()
    {
        bool run = _shown && IsLoaded && IsVisible && Moves && (_mood != OrbMood.None || _calm < Tz.Eyes.AwakeFor);
        if (!run) Settle();
        if (run == _attached) return;
        _attached = run;
        if (run) { _pace = Eco.Active ? 1 / 20d : 0; MotionHost.Attach(this); } else MotionHost.Detach(this);
    }

    /// <summary>O estado final na hora: sem animações, na foto ou ao adormecer.</summary>
    void Settle()
    {
        (_energy, _hears, _busy, _voice, _pop) = (Energy, Hears, Busy, _mood == OrbMood.None ? 0 : Svc.Orb.Voice, 0);
        (_open, _openV, _lid) = (1, 0, -1);
        if (!Moves) (_act, _pose, _lookX, _lookY) = (OrbAct.None, default, 0, _mood == OrbMood.Thinking ? -.5 : 0);
        InvalidateVisual();
    }

    double Energy => _mood switch
    {
        OrbMood.None => _ready ? .5 : .34, OrbMood.Waking => .6, OrbMood.Waiting => .78, OrbMood.Hearing => .8 + .2 * _voice, OrbMood.Answering => .7, _ => .9
    };
    double Hears => _mood is OrbMood.Waiting or OrbMood.Hearing ? 1 : 0;
    double Busy => _mood is OrbMood.Thinking or OrbMood.Working ? 1 : 0;

    bool IFrameSink.Step(double dt)
    {
        if (!_attached) return false;
        dt = Math.Min(dt, .1);
        double Near(double from, double to, double rate) => from + (to - from) * (1 - Math.Exp(-dt * rate));
        _t += dt;
        _calm = _mood == OrbMood.None && _act == OrbAct.None ? _calm + dt : 0;
        _voice = Near(_voice, _mood == OrbMood.None ? 0 : Svc.Orb.Voice, 16);
        _energy = Near(_energy, Energy, 5);
        _hears = Near(_hears, Hears, 8);
        _busy = Near(_busy, Busy, 6);
        _pop = Math.Max(0, _pop - dt / .8);
        // Perto de adormecer as cores vão parando, em vez de congelar de repente.
        double drift = Math.Clamp((Tz.Eyes.AwakeFor - _calm) / 3, 0, 1);
        _flow += dt * drift * (.35 + .75 * _energy + 1.5 * _voice + 1.6 * _busy);
        StepEyes(dt, Near);
        InvalidateVisual();
        if (_mood != OrbMood.None || _calm < Tz.Eyes.AwakeFor) return true;
        _attached = false;
        return false;
    }

    void StepEyes(double dt, Func<double, double, double, double> near)
    {
        double to = _mood switch { OrbMood.Waking => .5, OrbMood.Hearing => 1.02 + .3 * _voice, OrbMood.Thinking => .8, OrbMood.Waiting => 1 - .6 * Math.Pow(Svc.Orb.Drowsy, 1.6), _ => 1 };
        _openV += ((to - _open) * 170 - _openV * 15) * dt;
        _open = Math.Max(0, _open + _openV * dt);
        var (x, y) = _mood switch
        {
            OrbMood.Thinking => (.6 * Math.Sin(_t * 2.1), -.5),
            OrbMood.Working => (.6 * Math.Sin(_t * 3.4), 0),
            _ => (_aimX * .8, _aimY * .8)
        };
        OrbPose pose = default;
        if (_act != OrbAct.None)
        {
            _actAt += dt;
            pose = OrbActs.Pose(_act, _actAt, _side);
            if (_actAt >= OrbActs.Length(_act)) _act = OrbAct.None;
        }
        _pose = _pose.Toward(pose, 1 - Math.Exp(-dt * 30));
        _lookX = near(_lookX, x + (pose.LookX - x) * pose.Hold, 12);
        _lookY = near(_lookY, y + (pose.LookY - y) * pose.Hold, 12);
        if (_lid >= 0 && (_lid += dt) > Tz.Eyes.BlinkTime) _lid = -1;
        if (_t > _nextBlink) { _lid = 0; _nextBlink = _t + Tz.Eyes.BlinkMin + _rng.NextDouble() * Tz.Eyes.BlinkSpread; }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double lid = _lid >= 0 ? EyeBall.Lid(_lid) : 1;
        _body.Draw(dc, Mid, 1, new OrbLook(_t, _flow, _energy, _voice, _hears, _busy, _pop, Math.Clamp(_open, 0, 1.4) * lid, _lookX, _lookY, _pose, Eyes));
    }

    // O botão é a esfera inteira; a luz em volta não recebe clique.
    protected override HitTestResult? HitTestCore(PointHitTestParameters p) =>
        (p.HitPoint - Mid).Length <= R ? new PointHitTestResult(this, p.HitPoint) : null;
}
