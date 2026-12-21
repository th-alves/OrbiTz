namespace TzIsland;

public sealed partial class IslandWindow
{
    bool ShowTopEyes => S.EyesEnabled && !Game.HideEyes;

    bool _overEyes;
    long _nextGreeting;

    (bool playing, bool low, bool idle, DateTime finished)? _eyeSample;
    long _nextAmbientEye, _ambientUntil;
    EyeMood? _ambientEye;

    void OnEyeSignal() => Dispatcher.InvokeAsync(ObserveEyeEvents);

    void ObserveEyeEvents()
    {
        if (RenderOnly || !IsLoaded) return;
        var battery = Svc.Battery;
        bool low = battery.HasBattery && !battery.Charging && battery.Percent is >= 0 and <= 20;
        bool playing = Svc.Media.HasSession && Svc.Media.Playing;
        bool idle = Native.IdleSeconds() >= Tz.Blink.SleepyAfterSeconds;
        var finished = Svc.Downloads.FinishedAt;
        var previous = _eyeSample;
        _eyeSample = (playing, low, idle, finished);
        long now = Environment.TickCount64;

        // Durante o foco, consuma as mudanças sem reproduzi-las depois.
        if (previous is not { } last || !IsVisible || _asleep || !ShowTopEyes ||
            !S.Animate || Game.QuietAnimations || EyesQuiet || _palette.Visibility == Visibility.Visible ||
            _pendingMood.HasValue || now < _nextAmbientEye || now < _nextGreeting)
        {
            _ambientEye = null;
            return;
        }

        // A faixa de download e o HUD podem ocupar temporariamente a pílula.
        if (now >= _ambientUntil) _ambientEye = null;
        EyeMood? mood = low && !last.low ? EyeMood.Sleepy
            : S.WatchDownloads && Svc.Downloads.JustFinished && finished != last.finished ? EyeMood.Happy
            : last.idle && !idle ? EyeMood.Curious
            : playing != last.playing && Svc.Media.HasSession ? (playing ? EyeMood.Happy : EyeMood.Blink)
            : null;
        if (mood.HasValue && !_ambientEye.HasValue)
        {
            _ambientEye = mood;
            _ambientUntil = now + 12_000;
        }
        if (_ambientEye is not { } reaction || !CanBlink || _blinking) return;
        _ambientEye = null;
        StartEyeMood(reaction);
        _nextAmbientEye = now + 12_000;
    }

    // Coordenadas de _exp. A margem de saída evita rearmar com tremores do mouse.
    void GreetOnEyeHover(Point p)
    {
        double h = _topEyes.ActualHeight;
        double dx = Math.Abs(p.X - _exp.ActualWidth / 2);
        double pad = _overEyes ? h / 2 : 0;
        if (h <= 0 || dx > 1.5 * h + pad || p.Y < -pad || p.Y > EyeBand + pad)
        {
            _overEyes = false;
            return;
        }
        if (_overEyes || _st != St.Expanded || !CanBlink) return;
        _overEyes = true;
        long now = Environment.TickCount64;
        if (now < _nextGreeting || _blinking || _pendingMood.HasValue || EyesQuiet ||
            _palette.Visibility == Visibility.Visible || !_exp.IsMouseOver) return;

        var mood = _lastMood == EyeMood.Happy ? EyeMood.Curious : EyeMood.Happy;
        StartEyeMood(mood);
        _moodSpeed *= .96 + .08 * _rng.NextDouble();
        _nextGreeting = now + (long)(Tz.Blink.Length(mood) * 3000 / _moodSpeed);
    }

    void UpdateTopEyes()
    {
        if (!ShowTopEyes || Game.QuietAnimations || !S.Animate) ResetGaze();
        _topEyes.Visibility = ShowTopEyes ? Visibility.Visible : Visibility.Collapsed;
        _pageHost.Margin = new Thickness(10, ShowTopEyes ? EyeBand : 6, 10, 10);
    }

    void PaintTopEyes(double open = 1, double happy = 0, double squint = 0, double glance = 0)
    {
        double x = Math.Clamp(_lookX.Value + glance * .45, -1, 1), y = _lookY.Value;
        _topEyes.SetPose(open * (1 + .1 * (1 - y)), x, happy, squint + .28 * Math.Abs(x), y);
    }

    bool CanBlink => !RenderOnly && IsVisible && !_asleep && (_st == St.Collapsed || _st == St.Expanded) && ShowTopEyes && !Game.QuietAnimations
        && _phase == Phase.Settled && S.Animate
        && !_hudT.IsEnabled && _hud.Opacity <= .001 && (_st == St.Expanded || _live is not (Live.Agenda or Live.Download));

    /// <summary>Trabalho ou jogo em primeiro plano: só pisca, com o dobro do intervalo.</summary>
    bool EyesQuiet => _noExpand || Svc.Focus.Pomo.Running;

    void StartEyeMood(EyeMood mood, double target = double.NaN)
    {
        if (!CanBlink || _blinking) return;
        _mood = _lastMood = mood;
        _moodGaze = target;
        _moodSpeed = Tz.Blink.SpeedNow(DateTime.Now);
        _blinking = true;
        _blinkTime = 0;
        MotionHost.Attach(this);
    }

    /// <summary>Olhos curiosos: o ponteiro pousou na pílula recolhida e eles olham para o cursor.</summary>
    void PeekCurious()
    {
        if (_st == St.Collapsed && _palette.Visibility != Visibility.Visible) StartEyeMood(EyeMood.Curious);   // StartEyeMood exige recolhida e parada
    }

    /// <summary>Reação curta (tarefa concluída, timer finalizado): fica pendente até a pílula estar parada.</summary>
    public void React(EyeMood mood)
    {
        if (RenderOnly || !S.EyesEnabled || Game.HideEyes || !S.Animate) return;
        _ambientEye = null;
        _nextAmbientEye = Environment.TickCount64 + 12_000;
        _pendingMood = mood;
        _pendingUntil = Environment.TickCount64 + 12_000;
        if (CanBlink && !_blinking) Dispatcher.InvokeAsync(TryStartPending, DispatcherPriority.Background);
    }

    // Os dois eventos nascem na thread da interface (DispatcherTimer e ações das páginas); React é que adia.
    void OnFocusFinished() => React(EyeMood.Startled);
    void OnTaskCompleted(TaskItem _) => React(EyeMood.Happy);

    void TryStartPending()
    {
        if (_pendingMood is not { } mood || Environment.TickCount64 > _pendingUntil) { _pendingMood = null; return; }
        if (!CanBlink || _blinking) return;
        _pendingMood = null;
        StartEyeMood(mood);
    }

    void NextBlinkAt() => _nextBlink = Environment.TickCount64 + (long)(S.EyesEnabled
        ? Tz.Blink.NextInterval(S.EyesFrequency, EyesQuiet, DateTime.Now) * 1000 : 86_400_000);

    void StartScheduledMood()
    {
        bool idle = Native.IdleSeconds() >= Tz.Blink.SleepyAfterSeconds;
        var mood = Tz.Blink.PickMood(_lastMood, idle, EyesQuiet, _rng);
        double target = mood is EyeMood.Glance or EyeMood.Suspicious ? (_rng.Next(2) == 0 ? -1 : 1) : double.NaN;
        StartEyeMood(mood, target);
    }

    void PaintBlink(double elapsed)
    {
        double target = _mood == EyeMood.Curious ? CursorEyeGaze() : _moodGaze;
        var (open, alpha, gaze, happy, squint) = Tz.Blink.Sample(_mood, elapsed * _moodSpeed, target);
        if (_st == St.Expanded)
        {
            PaintTopEyes(1 + (open - 1) * alpha, happy * alpha, squint * alpha, gaze * alpha);
            return;
        }
        // Com atividade lateral, limite o desenho ao espaço já reservado ao relógio.
        double width = _live == Live.None ? double.PositiveInfinity : _miniClock.DesiredSize.Width + LiveClockGap;
        if (_eyes.MaxWidth != width) _eyes.MaxWidth = width;
        _eyes.SetPose(open, gaze, happy, squint);
        _eyes.Opacity = alpha;
        _miniClock.Opacity = 1 - alpha;
    }

    /// <summary>Olhar curioso: direção do cursor em relação ao centro da pílula; longe dela, fica o último olhar.</summary>
    double CursorEyeGaze()
    {
        if (!Native.GetCursorPos(out var pt) || _hwnd == IntPtr.Zero) return _moodGaze;
        var p = PointFromScreen(new Point(pt.X, pt.Y));
        if (p.Y < -60 || p.Y > Height + 60) return _moodGaze;
        return _moodGaze = Math.Clamp((p.X - Width / 2) / Math.Max(30, CollapsedWidthNow * .6), -1, 1);
    }

    void StopBlink()
    {
        if (!_blinking) return;
        _blinking = false;
        MotionHost.Detach(this);
        _eyes.Opacity = 0;
        PaintTopEyes();
        _miniClock.Opacity = 1;
    }

    bool IFrameSink.Step(double dt)
    {
        _blinkTime += dt;
        if (!CanBlink || _blinkTime * _moodSpeed >= Tz.Blink.Length(_mood))
        {
            StopBlink();
            if (_pendingMood.HasValue) Dispatcher.InvokeAsync(TryStartPending, DispatcherPriority.Background);
            return false;
        }
        PaintBlink(_blinkTime);
        return true;
    }
}
