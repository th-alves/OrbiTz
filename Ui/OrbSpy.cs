namespace TzOrbity;

/// <summary>
/// O Orb bisbilhotando a resposta: sai de trás do seu balão, segue o texto com os olhos, é empurrado quando o balão cresce e
/// corre atrás quando ele encolhe. Ri, estranha e se anima com o que lê; com o mouse em cima, disfarça. Só enfeite: o texto
/// não sai daqui nem fica guardado. Cobre o cartão inteiro e se desenha onde estiver.
/// </summary>
internal sealed class OrbSpy : FrameworkElement, IFrameSink
{
    /// <summary>Raio da esfera, distância até o balão e quanto o conjunto pede à esquerda dele (DIP).</summary>
    internal const double Ball = 14, Gap = 7, Room = 2 * Ball + Gap;
    /// <summary>Chegada (s): espera o balão nascer, põe meio rosto para fora, espia e sai de vez.</summary>
    internal const double Wait = .62, Peek = .3, Slip = .95, Out = 1.45;
    /// <summary>Sem novidade por esse tempo, para de pedir quadros (s).</summary>
    const double Rests = 8;

    readonly OrbBody _body = new();
    readonly Random _rng = new();
    bool _here, _attached;
    double _t = 1.3, _flow, _born = Out, _x, _vx, _y, _left, _foot, _calm, _pause, _pop;
    double _lookX = .5, _lookY, _lid = -1, _nextBlink = 3, _actAt, _side = 1;
    int _erased, _hinted;
    OrbAct _act;
    OrbPose _pose;
    Rect _hide;
    string _read = "";
    ReplyStage _stage;

    /// <summary>Para onde ele olha, nas coordenadas do cartão: o cursor do texto.</summary>
    public Func<Point>? Watch;

    public OrbSpy()
    {
        Unloaded += (_, _) => Rest();
        IsVisibleChanged += (_, _) => { if (!IsVisible) Rest(); };
        MouseEnter += (_, _) => { if (_born >= Out) Act(OrbAct.Innocent, 1); };
        // Clicar nele não pode tirar o teclado do campo.
        MouseLeftButtonDown += (_, e) => { e.Handled = true; Act(OrbAct.Giggle, 1); };
    }

    internal static bool Wanted => Settings.Current is { OrbSnoops: true, EyesEnabled: true };
    static bool Moves => Settings.Current.Animate && !SystemMotion.Snap && IslandWindow.Instance?.RenderOnly != true;
    double IFrameSink.MinInterval => _pace;
    double _pace;

    internal OrbAct Doing => _act;
    internal bool Awake => _attached;
    internal bool Here => _here;
    internal Point At => new(_x, _y);

    /// <summary>A resposta mudou de ponto.</summary>
    public void Follow(ReplyStage stage, bool live)
    {
        bool was = _here;
        _stage = stage;
        _here = stage != ReplyStage.Ask && Wanted;
        if (!_here) { Rest(); InvalidateVisual(); return; }
        if (!live || !Moves) { Rest(); return; }
        if (!was) { _born = -Wait; _vx = 0; _lookX = .7; _lookY = 0; _x = _left; }
        Wake();
        switch (stage)
        {
            case ReplyStage.Sending: Act(OrbAct.Perk, 1); break;
            case ReplyStage.Sent: Act(OrbAct.Cheer, 1); break;
            case ReplyStage.Failed: Act(OrbAct.Refuse, 1); break;
            case ReplyStage.Choose: Act(OrbAct.Confused, 1); break;
        }
    }

    /// <summary>O texto mudou. <paramref name="typing"/> falso = foi a ilha que pôs, sem reação.</summary>
    public void Read(string text, bool typing)
    {
        string before = _read;
        _read = text;
        _pause = 0; _hinted = 0;
        if (!typing || !_here) { _erased = 0; return; }
        _erased = text.Length < before.Length ? _erased + before.Length - text.Length : 0;
        var act = OrbActs.Reading(before, text);
        if (act == OrbAct.None && _erased >= 10) { act = OrbAct.Confused; _erased = int.MinValue / 2; }
        if (act != OrbAct.None) Act(act, 1); else Wake();
    }

    /// <summary>Onde está o seu balão agora.</summary>
    public void Place(Rect mine)
    {
        _left = mine.Left; _foot = mine.Bottom; _hide = mine;
        // O balão empurra: nunca passa por cima dele.
        if (_born >= Out && _x > Limit) { _x = Limit; _vx = Math.Min(_vx, 0); }
        if (!_attached) Settle();
        InvalidateVisual();
    }

    double Goal => _left - Gap - Ball;
    double Limit => _left - Ball - 1;

    void Act(OrbAct act, double side)
    {
        if (!_here || !Moves || Settings.Current.MotionIntensity == MotionIntensity.Discreet) return;
        (_act, _actAt, _side) = (act, 0, side);
        if (act is OrbAct.Cheer) _pop = 1;
        Wake();
    }

    void Wake()
    {
        _calm = 0;
        if (_attached || !_here || !Moves) return;
        _attached = true;
        _pace = Eco.Active ? 1 / 30d : 0;
        MotionHost.Attach(this);
    }

    /// <summary>Para onde estiver, já no lugar final.</summary>
    public void Rest()
    {
        if (_attached) { _attached = false; MotionHost.Detach(this); }
        Settle();
        InvalidateVisual();
    }

    void Settle()
    {
        (_born, _x, _vx, _y, _act, _pose, _lid, _pop) = (Out, Goal, 0, _foot - ChatCard.Row / 2, OrbAct.None, default, -1, 0);
        if (!_here) return;
        var (x, y) = Aim();
        (_lookX, _lookY) = (x, y);
    }

    (double X, double Y) Aim()
    {
        var at = Watch?.Invoke() ?? new Point(_left + 60, _foot - ChatCard.Row / 2);
        return EyeBall.Aim(at.X - _x, at.Y - _y, 70);
    }

    public bool Step(double dt)
    {
        if (!_attached) return false;
        dt = Math.Min(dt, .1);
        double Near(double from, double to, double rate) => from + (to - from) * (1 - Math.Exp(-dt * rate));
        _t += dt; _calm += dt; _born += dt; _pause += dt;
        _pop = Math.Max(0, _pop - dt / .8);
        _flow += dt * .7 * Math.Clamp((Rests - _calm) / 2, 0, 1);       // as cores vão parando antes de ele dormir

        _y = _born < 0 ? _foot - ChatCard.Row / 2 : Near(_y, _foot - ChatCard.Row / 2, 20);
        if (_born < Out) { _x = _left + Emerge(_born); _vx = 0; }
        else
        {
            _vx += ((Goal - _x) * 210 - _vx * 20) * dt;
            _x += _vx * dt;
            if (_x > Limit) { _x = Limit; _vx = Math.Min(_vx, 0); }
        }

        // Você parou de escrever: ele lê o que ficou e, sem nada novo, finge que não estava olhando.
        if (_stage == ReplyStage.Write && _born >= Out && _act == OrbAct.None)
        {
            bool some = _read.Trim().Length > 0;
            if (_hinted == 0 && _pause > (some ? 1.1 : 2.2)) { _hinted = 1; Hint(some ? OrbAct.Read : OrbAct.Curious); }
            else if (_hinted == 1 && _pause > (some ? 4 : 5.5)) { _hinted = 2; Hint(OrbAct.Innocent); }
        }
        void Hint(OrbAct act) { double calm = _calm; Act(act, 1); _calm = calm; }

        OrbPose pose = default;
        if (_act != OrbAct.None)
        {
            _actAt += dt;
            pose = OrbActs.Pose(_act, _actAt, _side);
            if (_actAt >= OrbActs.Length(_act)) _act = OrbAct.None;
        }
        _pose = _pose.Toward(pose, 1 - Math.Exp(-dt * 30));
        var (x, y) = Aim();
        _lookX = Near(_lookX, x + (pose.LookX - x) * pose.Hold, 16);
        _lookY = Near(_lookY, y + (pose.LookY - y) * pose.Hold, 16);
        if (_lid >= 0 && (_lid += dt) > Tz.Eyes.BlinkTime) _lid = -1;
        if (_t > _nextBlink) { _lid = 0; _nextBlink = _t + Tz.Eyes.BlinkMin + _rng.NextDouble() * Tz.Eyes.BlinkSpread; }
        InvalidateVisual();

        if (_calm < Rests || _act != OrbAct.None || _born < Out || _stage == ReplyStage.Sending) return true;
        _attached = false;
        return false;
    }

    /// <summary>Do balão até o lugar dele, contado da borda esquerda do balão: escondido, meio rosto, inteiro.</summary>
    internal static double Emerge(double t)
    {
        const double hidden = Ball + 4, half = -3, rest = -Gap - Ball;
        if (t <= 0) return hidden;
        if (t < Slip) return hidden + (half - hidden) * Goo.Ease(t / Peek);
        return half + (rest - half) * Goo.Bounce(t - Slip);
    }

    /// <summary>Folha de quadros: <paramref name="born"/> segundos da chegada, ou um gesto num ponto.</summary>
    internal void Shot(double born, OrbAct act = OrbAct.None, double at = 0)
    {
        Rest();
        _born = Math.Min(born, Out); _x = _left + Emerge(_born);
        _act = act; _actAt = at;
        _pose = OrbActs.Pose(act, at, 1);
        var (x, y) = Aim();
        (_lookX, _lookY) = (x + (_pose.LookX - x) * _pose.Hold, y + (_pose.LookY - y) * _pose.Hold);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!_here || _born < 0 || ActualWidth <= 0) return;
        var card = new Rect(0, 0, ActualWidth, ActualHeight);
        // Atrás do balão: nem ele nem a luz dele passam por cima do texto.
        var clip = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(card), new RectangleGeometry(_hide, ChatCard.Row / 2, ChatCard.Row / 2));
        clip.Freeze();
        dc.PushClip(clip);
        bool peeking = _born < Slip;
        // Inclina para o texto, e rola um pouco quando corre ou é empurrado.
        double lean = (peeking ? -9 : 5) + Math.Clamp(_vx * .11, -16, 16), lid = _lid >= 0 ? EyeBall.Lid(_lid) : 1;
        var pose = _pose with { Tilt = _pose.Tilt + lean, X = _pose.X * .6, Y = _pose.Y * .55 };
        _body.Draw(dc, new Point(_x, _y), Ball / OrbBody.R, new OrbLook(_t, _flow, .5, 0, 0, 0, _pop, (peeking ? 1.25 : 1.05) * lid, _lookX, _lookY, pose) { Face = 1.08 });
        dc.Pop();
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters p) =>
        _here && _born >= Out && (p.HitPoint - new Point(_x, _y)).Length <= Ball + 1 ? new PointHitTestResult(this, p.HitPoint) : null;
}
