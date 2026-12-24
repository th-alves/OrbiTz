using System.Windows.Automation;

namespace OrbiTz;

/// <summary>
/// Um widget do Início. Cada instância assina os próprios eventos em <see cref="Start"/> e solta tudo em
/// <see cref="Stop"/>; a página só liga os widgets da aba visível.
/// </summary>
internal abstract class HomeTile
{
    public const double Wide = 230.0 / 190;

    public abstract string Id { get; }
    public FrameworkElement View { get; protected set; } = null!;
    /// <summary>Peso da coluna; a mídia é mais larga que os demais.</summary>
    public virtual double Weight => 1;
    /// <summary>O Pomodoro abre a aba Trabalho na coluna larga (geometria do padrão e limiares compactos).</summary>
    public virtual bool WideWhenFirst => false;
    protected bool Active { get; private set; }
    protected static bool MotionOn => Settings.Current.Animate && IslandWindow.Instance?.RenderOnly != true;

    public void Start()
    {
        if (Active) return;
        Active = true;
        OnStart();
        Update();
    }

    public void Stop()
    {
        if (!Active) return;
        Active = false;
        OnStop();
    }

    public virtual void Refresh() { }
    /// <summary>
    /// Desenho do widget para o painel de edição. Nunca passa por <see cref="Start"/>; sem dado real, o widget que
    /// ficaria vazio mostra um exemplo, só nesta instância e sem gravar nada.
    /// </summary>
    public virtual void Preview() => Refresh();
    protected virtual void OnStart() { }
    protected virtual void OnStop() { }

    /// <summary>Handler dos serviços: só atualiza ligado, e a falha de um widget não derruba os outros.</summary>
    protected void Update()
    {
        if (Active) HomePage.RefreshComponent(Id, Refresh);
    }

    protected static TextBlock Heading(string text)
    {
        var t = K.T(text, 11.5, K.Fg, true);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        return t;
    }

    protected static TextBlock Caption(string text)
    {
        var t = K.T(text, 11, K.Dim);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.TextAlignment = TextAlignment.Center;
        return t;
    }

    /// <summary>O estilo Ghost centraliza o conteúdo: a linha precisa da largura do botão.</summary>
    protected static void Span(Button button, FrameworkElement content, double inset)
    {
        button.SizeChanged += (_, e) => { if (e.WidthChanged) content.Width = Math.Max(0, e.NewSize.Width - inset); };
    }

    public static HomeTile? Create(string id) => id switch
    {
        "media" => new MediaTile(),
        "calendar" => new CalendarTile(),
        "weather" => new WeatherTile(),
        "water" => new WaterTile(),
        "pomodoro" => new PomodoroTile(),
        "tasks" => new TasksTile(),
        "shelf" => new ShelfTile(),
        "worldclock" => new WorldClockTile(),
        "system" => new SystemTile(),
        "timer" => new QuickTimerTile(),
        "notes" => new NotesTile(),
        "shortcuts" => new ShortcutsTile(),
        "sound" => new SoundTile(),
        "ambience" => new AmbienceTile(),
        "devices" => new DevicesTile(),
        "mirror" => new MirrorTile(),
        "inbox" => new InboxTile(),
        "controls" => new ControlsTile(),
        "monitors" => new MonitorsTile(),
        _ => null
    };
}

internal sealed class MediaTile : HomeTile
{
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly Image _cover = new() { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    readonly Grid _coverHost = new();
    readonly Border _coverIcon = new() { Child = Ico.Make("music", 26, K.Faint, 1.6) };
    string _coverIconId = "music";
    readonly Border _coverBox;
    readonly TextBlock _title = K.T("Nada tocando", 13, K.Fg, true), _sub = K.T("", 10.5, K.Dim);
    readonly PillSlider _prog = new PillSlider { ReadOnly = true, Fill = K.AccentGradient, Height = 10, TrackHeight = 3, Snake = true }.Named("Progresso da música");
    readonly Button _play;
    bool _trackReady;
    bool? _playing;

    public override string Id => "media";
    public override double Weight => Wide;
    public Border CoverBox => _coverBox;
    public TextBlock Title => _title;
    public Button Play => _play;
    public bool HasCover => _cover.Source != null;
    public bool TimerRunning => _t.IsEnabled;
    public void ReleaseCover() => _cover.Source = null;

    public MediaTile()
    {
        RenderOptions.SetBitmapScalingMode(_cover, BitmapScalingMode.HighQuality);
        _play = AyaKit.Circle("play", "Reproduzir/Pausar", () => Svc.Media.PlayPause(), 28, K.CardStrong, K.Fg, 12);
        // Sem capa, o ícone de música/vídeo/plataforma aparece no lugar (a capa ocupa o quadrado inteiro quando existe, cobrindo o ícone).
        _coverIcon.Vc();
        _coverIcon.HorizontalAlignment = HorizontalAlignment.Center;
        _coverHost.Children.Add(_coverIcon);
        _coverHost.Children.Add(_cover);
        _coverBox = new Border
        {
            Width = 82, Height = 82, CornerRadius = new CornerRadius(12), Background = K.CardStrong,
            VerticalAlignment = VerticalAlignment.Top, Child = _coverHost, Cursor = Cursors.Hand
        };
        K.RoundClip(_coverBox, 12);
        _coverBox.MouseLeftButtonUp += (_, _) => HomePage.Open("media");
        _title.TextWrapping = TextWrapping.NoWrap; _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _sub.TextWrapping = TextWrapping.NoWrap; _sub.TextTrimming = TextTrimming.CharacterEllipsis;
        _title.Cursor = Cursors.Hand;
        _title.MouseLeftButtonUp += (_, _) => HomePage.Open("media");
        FK.Focusable(_coverBox, "Abrir Mídia");
        _coverBox.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { e.Handled = true; HomePage.Open("media"); } };
        var media = K.Cols("auto", "*");
        media.VerticalAlignment = VerticalAlignment.Center;
        media.Children.Add(_coverBox);
        var info = K.Rows("auto", "auto", "*", "auto");
        info.Children.Add(_title);
        info.Children.Add(_sub.At(row: 1));
        info.Children.Add(_prog.At(row: 2).Vc());
        var controls = K.Cols("*", "auto", "*");
        controls.Children.Add(AyaKit.Circle("skip-back", "Anterior", () => Svc.Media.Prev(), 24, Brushes.Transparent, K.Dim, 12).Vc());
        controls.Children.Add(_play.At(col: 1));
        controls.Children.Add(AyaKit.Circle("skip-forward", "Próxima", () => Svc.Media.Next(), 24, Brushes.Transparent, K.Dim, 12).At(col: 2).Vc());
        info.Children.Add(controls.At(row: 3));
        media.Children.Add(info.M(8, 0, 0, 0).At(col: 1));
        // No layout estreito, resguarda a faixa dos três botões sem reduzir os alvos.
        media.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            double size = Math.Clamp(e.NewSize.Width - 84, 74, 82);
            _coverBox.Width = _coverBox.Height = size;
        };
        View = media;
        _t.Tick += (_, _) => Tick();
    }

    protected override void OnStart()
    {
        Settings.Changed += SyncFlow;
        Game.Changed += SyncFlow;
        Svc.Media.Changed += Update;
    }

    protected override void OnStop()
    {
        Settings.Changed -= SyncFlow;
        Game.Changed -= SyncFlow;
        Svc.Media.Changed -= Update;
        _t.Stop();
        _prog.Flowing = false;
        if (_trackReady) TrackTransition.Reset(_cover, _title, _sub);
        _trackReady = false;
        _playing = null;
    }

    void SyncFlow() => _prog.Flowing = PillSlider.MediaMotionEnabled(Active);

    public override void Preview()
    {
        Refresh();
        if (Svc.Media.HasSession) return;
        _title.Text = "Céu de Verão";
        _sub.Text = "Os Navegantes";
        _prog.Value = 0.42;
    }

    void Tick()
    {
        if (!Active) return;
        var (p, d) = Svc.Media.Timeline();
        _prog.Value = d > 0 ? p / d : 0;
        SyncFlow();
    }

    public override void Refresh()
    {
        var m = Svc.Media;
        // O SMTC pode mudar a posição em pausa sem avisar o serviço.
        _t.IsEnabled = Active && m.HasSession;
        TrackTransition.Update(_cover, _title, _sub, ref _trackReady, Active && MotionOn);
        _coverBox.Background = m.Cover == null ? K.CardStrong : Brushes.Transparent;
        string iconId = m.Platform != VideoPlatform.None ? Ico.PlatformIcon(m.Platform) : "music";
        if (iconId != _coverIconId)
        {
            _coverIcon.Child = Ico.Make(iconId, 26, K.Faint, 1.6);
            _coverIconId = iconId;
        }
        bool playing = m.Playing;
        if (_playing != playing)
        {
            bool animate = _playing.HasValue && Active && MotionOn;
            _play.Content = Ico.Make(playing ? "pause" : "play", 12, K.Fg, 1.8);
            _playing = playing;
            if (animate && _play.Content is FrameworkElement playIcon) Motion.IconIn(playIcon);
        }
        var (p, d) = Svc.Media.Timeline();
        _prog.Value = d > 0 ? p / d : 0;
        SyncFlow();
    }
}

/// <summary>Widget de calendário compacto: mês, faixa de dias com hoje destacado e próximo compromisso.</summary>
internal sealed class CalendarTile : HomeTile
{
    readonly TextBlock _month = K.T("", 14, K.Fg, true);
    readonly System.Windows.Controls.Primitives.UniformGrid _week = new()
    {
        Rows = 1, Columns = 5, HorizontalAlignment = HorizontalAlignment.Right
    };
    readonly TextBlock _next = K.T("Sem agenda hoje", 11, K.Dim), _sub = K.T("", 10, K.Faint);
    readonly (TextBlock Weekday, TextBlock Number)[] _days = new (TextBlock, TextBlock)[5];
    DateTime _displayedDate;

    public override string Id => "calendar";

    public CalendarTile()
    {
        CreateDays();
        var g = new Grid { VerticalAlignment = VerticalAlignment.Center };
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var top = K.Cols("auto", "*");
        top.Children.Add(_month.Vc());
        _week.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(_week.At(col: 1));
        g.Children.Add(top);
        g.Children.Add(new Border { Height = 1, Background = K.Stroke, Margin = new Thickness(0, 4, 0, 4) }.At(row: 1));
        var bottom = new StackPanel();
        _next.TextTrimming = TextTrimming.CharacterEllipsis;
        _sub.TextTrimming = TextTrimming.CharacterEllipsis;
        bottom.Children.Add(_next);
        bottom.Children.Add(_sub.M(0, 2, 0, 0));
        var add = K.T("+ Adicionar tarefa", 11, K.Accent, true);
        add.Cursor = Cursors.Hand; add.Margin = new Thickness(0, 8, 0, 0);
        add.MouseLeftButtonUp += (_, _) => HomePage.OpenTasks();
        FK.Focusable(add, "Adicionar tarefa");
        add.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { e.Handled = true; HomePage.OpenTasks(); } };
        bottom.Children.Add(add);
        g.Children.Add(bottom.At(row: 2));
        View = g;
    }

    void CreateDays()
    {
        for (int d = -2; d <= 2; d++)
        {
            // A coluna mais larga define as cinco, inclusive quando o dia atual está em negrito.
            var cell = new StackPanel { MinWidth = 20, Margin = new Thickness(1, 0, 1, 0) };
            var wd = K.T("", 8.5, K.Dim);
            wd.HorizontalAlignment = HorizontalAlignment.Center;
            var num = K.T("", 10.5, d == 0 ? K.Accent : K.Dim, d == 0);
            _days[d + 2] = (wd, num);
            num.HorizontalAlignment = HorizontalAlignment.Center;
            num.TextTrimming = TextTrimming.None;
            cell.Children.Add(wd);
            cell.Children.Add(num.M(0, 1, 0, 0));
            if (d == 0) cell.Children.Add(new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), Background = K.Accent, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) });
            _week.Children.Add(cell);
        }
    }

    protected override void OnStart() => Svc.Calendar.Changed += Update;
    protected override void OnStop() => Svc.Calendar.Changed -= Update;

    public override void Preview()
    {
        Refresh();
        if (Svc.Calendar.Next() != null) return;
        _next.Text = "Reunião de equipe";
        _sub.Text = "hoje · 15:00";
    }

    public override void Refresh()
    {
        var today = DateTime.Today;
        if (_displayedDate != today)
        {
            var month = today.ToString("MMM", AyaKit.Pt).Replace(".", "");
            _month.Text = char.ToUpper(month[0], AyaKit.Pt) + month[1..];
            for (int i = 0; i < _days.Length; i++)
            {
                var day = today.AddDays(i - 2);
                _days[i].Weekday.Text = day.ToString("ddd", AyaKit.Pt)[..1].ToUpper(AyaKit.Pt);
                _days[i].Number.Text = day.Day.ToString("00", CultureInfo.InvariantCulture);
            }
            _displayedDate = today;
        }
        var e = Svc.Calendar.Next();
        if (e == null)
        {
            _next.Text = "Sem agenda hoje";
            _sub.Text = "";
        }
        else
        {
            _next.Text = e.Title;
            _sub.Text = (e.Start.Date == today ? "hoje" : e.Start.ToString("dd/MM", AyaKit.Pt)) + (e.AllDay ? "" : " · " + e.Start.ToString("HH:mm", AyaKit.Pt));
        }
    }
}

internal sealed class WeatherTile : HomeTile
{
    readonly StackPanel _body = new(), _panel = new() { VerticalAlignment = VerticalAlignment.Center };
    bool _shot;

    public override string Id => "weather";

    public WeatherTile()
    {
        var title = K.T("Tempo", 11, K.Dim);
        title.TextAlignment = TextAlignment.Center;
        _panel.Children.Add(title);
        _body.Margin = new Thickness(0, 6, 0, 0);
        _panel.Children.Add(_body);
        View = _panel;
    }

    protected override void OnStart() => Svc.Weather.Changed += Update;
    protected override void OnStop() => Svc.Weather.Changed -= Update;

    public override void Preview()
    {
        if (Svc.Weather.Ok) Refresh();
        else Shot(24, "Parcialmente nublado", "cloud");
    }

    public override void Refresh()
    {
        if (_shot) return;
        _body.Children.Clear();
        var w = Svc.Weather;
        if (w.Ok)
        {
            Show(w.Temp, WeatherService.Label(w.Code), WeatherService.Icon(w.Code));
            return;
        }
        bool off = !Settings.Current.WeatherOn;
        var hint = K.T(off ? "O clima está desligado." : "Sem resposta do clima agora.", 10.5, K.Dim);
        hint.TextAlignment = TextAlignment.Center; hint.TextWrapping = TextWrapping.Wrap; hint.TextTrimming = TextTrimming.None;
        _body.Children.Add(hint);
        var pick = AyaKit.Pill(off ? "Abrir ajustes" : "Conferir cidade", () =>
        {
            SettingsWindow.ShowSingle("integracoes").Activate();
        }, K.Sky, AyaKit.Soft(K.Sky), 28, 11, 12);
        pick.HorizontalAlignment = HorizontalAlignment.Center;
        _body.Children.Add(pick.M(0, 10, 0, 0));
    }

    /// <summary>Harness: fixa o clima da foto.</summary>
    public void Shot(double temp, string label, string icon)
    {
        _shot = true;
        _body.Children.Clear();
        Show(temp, label, icon);
    }

    /// <summary>Monta o clima com elementos novos a cada chamada: um TextBlock não pode ganhar dois pais lógicos
    /// (reaproveitar os mesmos jogava exceção no Shown e abortava a troca de página no meio).</summary>
    void Show(double temp, string label, string icon)
    {
        // O bloco ocupa a coluna inteira: ícone e temperatura grandes, descrição logo abaixo.
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(Ico.Make(icon, 32, K.Fg, 1.6).Vc());
        row.Children.Add(K.Num($"{Math.Round(temp)}°", 36, K.Fg).M(8, 0, 0, 0).Vc());
        _body.Children.Add(row);
        var description = K.T(label, 13, K.Dim);
        description.TextAlignment = TextAlignment.Center;
        description.TextWrapping = TextWrapping.Wrap;
        _body.Children.Add(description.M(0, 2, 0, 0));
    }
}

internal sealed class WaterTile : HomeTile
{
    readonly RingArc _ring = new() { Width = 64, Height = 64, Stroke = K.Sky, Thickness = 5 };
    readonly TextBlock _amount = K.Num("", 12, K.Fg);
    readonly Button _add;
    // Contador animado (0/8 → 1/8): só o número inteiro muda por passo; em repouso o texto é escrito direto.
    readonly Spring _num = new(0);
    readonly MotionLoop _loop;
    int _goal = 8, _shown = -1;

    public override string Id => "water";

    public WaterTile()
    {
        _loop = new MotionLoop(() => _amount.Text = $"{Math.Max(0, (int)Math.Round(_num.Value))}/{_goal}");
        _loop.Add(_num);
        // O serviço registra um copo inteiro por ação, como na página Foco.
        var water = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var gauge = new Grid { Width = 64, Height = 64 };
        gauge.Children.Add(_ring);
        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var caption = K.T("Água", 10, K.Dim);
        caption.TextAlignment = _amount.TextAlignment = TextAlignment.Center;
        label.Children.Add(caption);
        label.Children.Add(_amount);
        gauge.Children.Add(label);
        water.Children.Add(gauge);
        _add = AyaKit.Pill("+ 250 ml", () => Svc.Water.Set(Svc.Water.Glasses + 1), K.Sky, AyaKit.Soft(K.Sky), 26, 11, 12);
        _add.HorizontalAlignment = HorizontalAlignment.Center;
        water.Children.Add(_add.M(0, 4, 0, 0));
        View = water;
    }

    protected override void OnStart() => Svc.Water.Changed += Update;

    protected override void OnStop()
    {
        Svc.Water.Changed -= Update;
        _loop.Stop();
    }

    public override void Refresh()
    {
        int glasses = Svc.Water.Glasses, goal = Svc.Water.Goal;
        _goal = goal;
        _ring.Value = glasses / (double)goal;
        bool animate = Active && MotionOn && Window.GetWindow(View) != null && _shown >= 0 && _shown != glasses;
        if (animate)
        {
            _num.To(glasses, 0, 120, 18);
            _loop.Kick();
        }
        else
        {
            _num.Snap(glasses);
            _amount.Text = $"{glasses}/{goal}";
        }
        _shown = glasses;
        AutomationProperties.SetName(_amount, $"Água, {glasses} de {goal} copos");
        _add.IsEnabled = glasses < goal;
    }
}

internal sealed class PomodoroTile : HomeTile
{
    readonly Button _chipFoco, _chipPausa;
    readonly TextBlock _time = K.Num("25:00", 20, K.Orange);
    readonly Grid _ruler = new();
    readonly List<Border> _ticks = new();
    int _rulerMinutes;
    readonly TimerAction _action = new(Svc.Focus.PomoToggle, Svc.Focus.PomoReset, true);
    readonly Slider _minutes = new() { SmallChange = 1, LargeChange = 5, TickFrequency = 1, IsSnapToTickEnabled = true, Opacity = 0, Cursor = Cursors.Hand };
    bool _syncMinutes;
    FocusPhase? _previewPhase;

    public override string Id => "pomodoro";
    public override bool WideWhenFirst => true;

    public PomodoroTile()
    {
        _chipFoco = Chip("Foco", true);
        _chipPausa = Chip("Pausa", false);
        var chips = new StackPanel { Orientation = Orientation.Horizontal };
        chips.Children.Add(_chipFoco);
        chips.Children.Add(_chipPausa.M(6, 0, 0, 0));
        var head = K.Cols("*", "auto");
        head.Children.Add(chips.Vc());
        var countdown = new StackPanel { Orientation = Orientation.Horizontal };
        countdown.Children.Add(_time.Vc());
        countdown.Children.Add(AyaKit.Circle("hourglass", "Abrir Pomodoro", () => IslandWindow.Instance?.OpenFocus(1), 22, Brushes.Transparent, K.Orange, 15).Vc());
        head.Children.Add(countdown.At(col: 1));
        var ctl = K.Cols("*", "auto", "auto");
        ctl.Children.Add(_action);
        ctl.Children.Add(AyaKit.Circle("clock", "Abrir temporizador", () => IslandWindow.Instance?.OpenFocus(0), 28, K.CardStrong, K.Fg, 15).M(6, 0, 0, 0).At(col: 1));
        ctl.Children.Add(AyaKit.Circle("timer", "Abrir cronômetro", () => IslandWindow.Instance?.OpenFocus(2), 28, K.CardStrong, K.Fg, 15).M(6, 0, 0, 0).At(col: 2));
        var pomo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        pomo.Children.Add(head);
        var track = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand };
        // Fundo do foco: só quem chegou pelo teclado precisa dele; o clique para ajustar não o mostra.
        var cue = new Border
        {
            Background = K.CardStrong, CornerRadius = new CornerRadius(8), Margin = new Thickness(-6, -3, -6, -3),
            IsHitTestVisible = false, Visibility = Visibility.Collapsed
        };
        track.Children.Add(cue);
        track.Children.Add(_ruler);
        track.Children.Add(_minutes);
        FK.Focusable(_minutes, "Duração do Pomodoro em minutos");
        FK.SetOwnsArrows(_minutes, true);
        _minutes.ValueChanged += (_, e) =>
        {
            if (_syncMinutes) return;
            if (_previewPhase.HasValue) PreviewDuration();
            else Svc.Focus.PomoSetMinutes((int)Math.Round(e.NewValue));
        };
        void Pick(MouseEventArgs e)
        {
            if (_ticks.Count < 2) return;
            // Os centros reais já incluem o arredondamento das colunas em cada DPI.
            double Center(Border tick) => tick.TranslatePoint(new Point(tick.ActualWidth / 2, 0), _ruler).X;
            double x = e.GetPosition(_ruler).X;
            double left = Center(_ticks[0]);
            for (int i = 1; i < _ticks.Count; i++)
            {
                double right = Center(_ticks[i]);
                if (x <= right || i == _ticks.Count - 1)
                {
                    double fraction = Math.Clamp((x - left) / Math.Max(1, right - left), 0, 1);
                    _minutes.Value = Math.Round(_minutes.Minimum + (i - 1 + fraction) *
                        (_minutes.Maximum - _minutes.Minimum) / (_ticks.Count - 1));
                    break;
                }
                left = right;
            }
            e.Handled = true;
        }
        track.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _minutes.Focus();
            cue.Visibility = Visibility.Collapsed;
            if (track.CaptureMouse()) _previewPhase = Svc.Focus.Pomo.Phase;
            Pick(e);
        };
        track.PreviewMouseMove += (_, e) => { if (track.IsMouseCaptured) Pick(e); };
        track.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!track.IsMouseCaptured) return;
            Pick(e);
            track.ReleaseMouseCapture();
            e.Handled = true;
        };
        // A soltura normal e a perda de captura passam por uma única confirmação.
        track.LostMouseCapture += (_, _) =>
        {
            if (track.IsMouseCaptured || _previewPhase is not { } phase) return;
            _previewPhase = null;
            if (phase == Svc.Focus.Pomo.Phase)
                Svc.Focus.PomoSetMinutes((int)Math.Round(_minutes.Value));
            Update();
        };
        track.PreviewMouseWheel += (_, e) => { _minutes.Value += Math.Sign(e.Delta); e.Handled = true; };
        void Cue(bool on) => cue.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        track.IsKeyboardFocusWithinChanged += (_, _) =>
            Cue(track.IsKeyboardFocusWithin && InputManager.Current.MostRecentInputDevice is KeyboardDevice);
        track.PreviewKeyDown += (_, _) => Cue(true);
        pomo.Children.Add(track.M(0, 6, 0, 6));
        pomo.Children.Add(ctl);
        pomo.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            FitTime();
            bool compact = e.NewSize.Width < 172;
            ((TextBlock)_chipFoco.Content).Text = compact ? "F" : "Foco";
            ((TextBlock)_chipPausa.Content).Text = compact ? "P" : "Pausa";
            countdown.Children[1].Visibility = e.NewSize.Width < 144 ? Visibility.Collapsed : Visibility.Visible;
            ctl.Children[2].Visibility = e.NewSize.Width < 144 ? Visibility.Collapsed : Visibility.Visible;
            ctl.Children[1].Visibility = e.NewSize.Width < 116 ? Visibility.Collapsed : Visibility.Visible;
        };
        View = pomo;
    }

    /// <summary>Com hora ("1:00:00") o número precisa de mais largura para não encostar em Pausa.</summary>
    void FitTime() => _time.FontSize = View.ActualWidth < (_time.Text.Length > 5 ? 215 : 180) ? 15.2 : 20;

    static Button Chip(string text, bool focus)
    {
        var button = AyaKit.Pill(text, () => Svc.Focus.PomoSelect(focus),
            focus ? K.Orange : K.Dim, h: 22, size: 10.5, padX: 6);
        button.ToolTip = text;
        return button;
    }

    protected override void OnStart() => Svc.Focus.Tick += Update;

    protected override void OnStop()
    {
        Svc.Focus.Tick -= Update;
        _action.Set(Svc.Focus.Pomo.Running, Svc.Focus.Pomo.Touched, false);
    }

    void PreviewDuration()
    {
        _time.Text = K.Fmt(TimeSpan.FromMinutes(_minutes.Value));
        AutomationProperties.SetName(_time, $"Duração selecionada: {_time.Text}");
        UpdateRuler((int)_minutes.Minimum, (int)_minutes.Maximum, _minutes.Value);
    }

    public override void Refresh()
    {
        var pm = Svc.Focus.Pomo;
        if (_previewPhase.HasValue) return;
        _time.Text = K.Fmt(TimeSpan.FromSeconds(Math.Ceiling(Math.Max(0, pm.Remaining.TotalSeconds))));
        if (View.ActualWidth > 0) FitTime();
        AutomationProperties.SetName(_time, $"{pm.PhaseLabel}, {_time.Text} restantes");
        bool focus = pm.Phase == FocusPhase.Focus;
        _chipFoco.Background = focus ? AyaKit.Soft(K.Orange) : K.CardStrong;
        ((TextBlock)_chipFoco.Content).Foreground = focus ? K.Orange : K.Dim;
        _chipPausa.Background = focus ? K.CardStrong : AyaKit.Soft(K.Orange);
        ((TextBlock)_chipPausa.Content).Foreground = focus ? K.Dim : K.Orange;
        _action.SetPhase(focus);
        _action.Set(pm.Running, pm.Touched, Active);
        var (min, max) = FocusService.PomoRange(pm.Phase);
        _syncMinutes = true;
        try
        {
            _minutes.Minimum = min;
            _minutes.Maximum = max;
            _minutes.Value = pm.Total.TotalMinutes;
        }
        finally { _syncMinutes = false; }
        AutomationProperties.SetName(_minutes, $"Duração de {pm.PhaseLabel} em minutos");
        UpdateRuler(min, max, pm.Remaining.TotalSeconds / 60);
    }

    void UpdateRuler(int min, int minutes, double remaining)
    {
        if (_rulerMinutes != minutes)
        {
            _rulerMinutes = minutes;
            _ticks.Clear();
            _ruler.Children.Clear();
            _ruler.ColumnDefinitions.Clear();
            _ruler.RowDefinitions.Clear();
            _ruler.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _ruler.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            int step = min == 1 ? 1 : 5;
            int count = (minutes - min) / step;
            for (int i = 0; i <= count; i++)
            {
                _ruler.ColumnDefinitions.Add(new ColumnDefinition { Width = K.GL("*") });
                int minute = min + i * step;
                bool major = minutes switch
                {
                    90 => minute is 5 or 20 or 40 or 60 or 75 or 90,
                    60 => minute == 5 || minute % 15 == 0,
                    _ => minute == 1 || minute % 5 == 0
                };
                var tick = new Border { Width = 2, Height = major ? 14 : 8, VerticalAlignment = VerticalAlignment.Bottom };
                _ticks.Add(tick);
                _ruler.Children.Add(tick.At(col: i));
                if (!major) continue;
                var label = K.T(minute.ToString(AyaKit.Pt), 9, K.Dim);
                label.HorizontalAlignment = i == 0 ? HorizontalAlignment.Left : i == count ? HorizontalAlignment.Right : HorizontalAlignment.Center;
                int radius = Math.Min(2, Math.Min(i, count - i));
                int span = radius == 0 ? Math.Min(3, count + 1) : 2 * radius + 1;
                _ruler.Children.Add(label.At(row: 1, col: i == count ? count + 1 - span : i - radius, colSpan: span));
            }
        }
        for (int i = 0; i < _ticks.Count; i++)
            _ticks[i].Background = min + i * (minutes - min) / (double)(_ticks.Count - 1) <= remaining ? K.Orange : K.Muted;
    }
}

internal sealed class TasksTile : HomeTile
{
    readonly HomeTaskTick _tick = new();
    readonly TextBlock _text = K.T("Ainda não há tarefas", 11, K.Dim);

    public override string Id => "tasks";

    public TasksTile()
    {
        _text.HorizontalAlignment = HorizontalAlignment.Center; _text.TextAlignment = TextAlignment.Center;
        _text.TextWrapping = TextWrapping.NoWrap; _text.TextTrimming = TextTrimming.CharacterEllipsis;
        var add = AyaKit.Pill("+ Adicionar tarefa", HomePage.OpenTasks, K.Accent, AyaKit.Soft(K.Accent), 28, 11, 12);
        add.HorizontalAlignment = HorizontalAlignment.Center;
        var tasks = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        tasks.Children.Add(Heading("Tarefas"));
        tasks.Children.Add(_tick.M(0, 4, 0, 0));
        tasks.Children.Add(_text.M(0, 6, 0, 0));
        tasks.Children.Add(add.M(0, 6, 0, 0));
        View = tasks;
    }

    protected override void OnStart() => Svc.Tasks.Changed += Update;

    protected override void OnStop()
    {
        Svc.Tasks.Changed -= Update;
        _tick.ShowTask(null, false);
    }

    public override void Refresh()
    {
        var next = Svc.Tasks.Sorted().FirstOrDefault(t => !t.Done);
        _tick.ShowTask(next?.Id, Active);
        _text.Text = next == null ? "Ainda não há tarefas" : next.Text;
    }

    public override void Preview()
    {
        Refresh();
        if (!Svc.Tasks.Sorted().Any(t => !t.Done)) _text.Text = "Enviar o relatório semanal";
    }
}

internal sealed class ShelfTile : HomeTile
{
    readonly TextBlock _text = K.T("Nada copiado ainda", 9.5, K.Dim);

    public override string Id => "shelf";

    public ShelfTile()
    {
        var box = new Border { Width = 44, Height = 44, HorizontalAlignment = HorizontalAlignment.Center, Child = Ico.Make("clipboard", 24, K.Violet, 1.8) };
        var label = Heading("Prateleira");
        _text.HorizontalAlignment = HorizontalAlignment.Center; _text.TextAlignment = TextAlignment.Center;
        _text.TextWrapping = TextWrapping.NoWrap; _text.TextTrimming = TextTrimming.CharacterEllipsis;
        var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(box);
        content.Children.Add(label.M(0, 8, 0, 0));
        content.Children.Add(_text.M(0, 4, 0, 0));
        var shelf = new Button
        {
            Style = K.Ghost, Background = K.CardStrong, Tag = new CornerRadius(K.Radius),
            Cursor = Cursors.Hand, ToolTip = "Abrir Prateleira", Content = content
        };
        FK.Accessible(shelf, "Abrir Prateleira");
        Interaction.Press(shelf, 0.97);
        shelf.Click += (_, _) => HomePage.Open("clipboard");
        View = shelf;
    }

    protected override void OnStart() => Svc.Clipboard.Changed += Update;
    protected override void OnStop() => Svc.Clipboard.Changed -= Update;

    public override void Refresh()
    {
        int n = Svc.Clipboard.Items.Count;
        _text.Text = n == 0 ? "Nada copiado ainda" : n == 1 ? "1 texto na área de transferência" : $"{n} textos na área de transferência";
    }

    public override void Preview()
    {
        Refresh();
        if (Svc.Clipboard.Items.Count == 0) _text.Text = "3 textos na área de transferência";
    }
}

internal sealed class WorldClockTile : HomeTile
{
    readonly (Button Button, TextBlock City, TextBlock Day, TextBlock Time)[] _rows =
        new (Button, TextBlock, TextBlock, TextBlock)[WorldClock.Count];
    readonly DispatcherTimer _t = new();

    public override string Id => "worldclock";

    public WorldClockTile()
    {
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < _rows.Length; i++)
        {
            var city = K.T("", 11, K.Dim);
            var day = K.T("", 9, K.Faint);
            var time = K.Num("", 13, K.Fg);
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            right.Children.Add(day.M(0, 0, K.Gap / 4, 0).Vc());
            right.Children.Add(time.Vc());
            var line = K.Cols("*", "auto");
            line.Children.Add(city.Vc());
            line.Children.Add(right.At(col: 1).M(K.Gap / 4, 0, 0, 0));
            var button = new Button
            {
                Style = K.Ghost, Height = 32, Padding = new Thickness(0), Tag = new CornerRadius(10),
                Content = line, Cursor = Cursors.Hand, ToolTip = "Trocar cidade"
            };
            FK.Accessible(button, "Trocar cidade");
            Interaction.Press(button, 0.97);
            Span(button, line, K.Gap / 2);
            int index = i;
            button.Click += (_, _) => { WorldClock.Next(index); Update(); };
            _rows[i] = (button, city, day, time);
            panel.Children.Add(button);
        }
        View = panel;
        _t.Tick += (_, _) => Update();
    }

    protected override void OnStart() => _t.Start();
    protected override void OnStop() => _t.Stop();

    public override void Refresh()
    {
        _t.Interval = AyaHeader.NextMinuteDelay(DateTime.Now);
        var cities = WorldClock.Get();
        var now = DateTime.UtcNow;
        for (int i = 0; i < _rows.Length && i < cities.Count; i++)
        {
            var (time, offset) = WorldClock.At(cities[i], now);
            var row = _rows[i];
            row.City.Text = cities[i].Name;
            row.Time.Text = time.ToString("HH:mm", CultureInfo.InvariantCulture);
            row.Day.Text = offset > 0 ? "+1" : offset < 0 ? "−1" : "";
            string when = offset > 0 ? ", amanhã" : offset < 0 ? ", ontem" : "";
            AutomationProperties.SetName(row.Button, $"{cities[i].Name}, {row.Time.Text}{when}. Trocar cidade");
        }
    }
}

internal sealed class SystemTile : HomeTile
{
    readonly (TextBlock Value, PillSlider Bar)[] _rows = new (TextBlock, PillSlider)[3];
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromSeconds(2) };
    bool _busy;

    public override string Id => "system";

    public SystemTile()
    {
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        string[] names = { "CPU", "Memória", "Disco" };
        Brush[] inks = { K.Accent, K.Sky, K.Violet };
        for (int i = 0; i < names.Length; i++)
        {
            var head = K.Cols("*", "auto");
            head.Children.Add(K.T(names[i], 11, K.Dim));
            var value = K.Num("—", 11, K.Fg);
            head.Children.Add(value.At(col: 1));
            var bar = new PillSlider { ReadOnly = true, Fill = inks[i], Height = 8, TrackHeight = 3 }.Named("Uso de " + names[i]);
            _rows[i] = (value, bar);
            panel.Children.Add(head.M(0, i == 0 ? 0 : 6, 0, 0));
            panel.Children.Add(bar);
        }
        View = panel;
        _t.Tick += (_, _) => Sample();
    }

    protected override void OnStart()
    {
        _t.Start();
        Sample();
    }

    protected override void OnStop() => _t.Stop();

    async void Sample()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            await Svc.Stats.SampleAsync();
            Update();
        }
        catch (Exception e) { Log.Write(e); }
        finally { _busy = false; }
    }

    public override void Refresh()
    {
        var s = Svc.Stats;
        Set(0, s.Cpu);
        Set(1, s.Ram);
        Set(2, s.Disk);
    }

    public override void Preview()
    {
        Refresh();
        var s = Svc.Stats;
        if (s.Cpu > 0 || s.Ram > 0 || s.Disk > 0) return;     // já houve uma amostra
        Set(0, 18);
        Set(1, 54);
        Set(2, 37);
    }

    void Set(int i, double percent)
    {
        _rows[i].Value.Text = $"{Math.Round(percent):0}%";
        _rows[i].Bar.Value = percent / 100;
    }
}

internal sealed class QuickTimerTile : HomeTile
{
    readonly TextBlock _time = K.Num("00:00", 26, K.Orange);
    readonly Grid _presets = K.Cols("*", "*", "*");
    readonly TimerAction _action = new(Svc.Focus.TimerToggle, Svc.Focus.TimerReset);

    public override string Id => "timer";

    public QuickTimerTile()
    {
        int[] minutes = { 5, 10, 25 };
        for (int i = 0; i < minutes.Length; i++)
        {
            int m = minutes[i];
            var pill = AyaKit.Pill($"{m}m", () => Begin(m), K.Orange, AyaKit.Soft(K.Orange), 30, 11, 0);
            pill.Margin = new Thickness(2, 0, 2, 0);
            pill.ToolTip = $"Iniciar timer de {m} minutos";
            AutomationProperties.SetName(pill, $"Iniciar timer de {m} minutos");
            _presets.Children.Add(pill.At(col: i));
        }
        _action.HorizontalAlignment = HorizontalAlignment.Center;
        _action.Visibility = Visibility.Collapsed;
        _time.HorizontalAlignment = HorizontalAlignment.Center;
        var controls = new Grid { Height = 30 };
        controls.Children.Add(_presets);
        controls.Children.Add(_action);
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(Heading("Timer"));
        panel.Children.Add(_time.M(0, 4, 0, 6));
        panel.Children.Add(controls);
        View = panel;
    }

    void Begin(int minutes)
    {
        bool keys = _presets.IsKeyboardFocusWithin;
        Svc.Focus.TimerSet(minutes);
        Svc.Focus.TimerStart();
        Update();
        // As pílulas saem de cena: o foco do teclado passa para o botão de pausar.
        if (keys && _action.Children.Count > 1) _action.Children[1].Focus();
    }

    protected override void OnStart() => Svc.Focus.Tick += Update;

    protected override void OnStop()
    {
        Svc.Focus.Tick -= Update;
        var timer = Svc.Focus.Timer;
        _action.Set(timer.Running, timer.Touched, false);
    }

    public override void Refresh()
    {
        var timer = Svc.Focus.Timer;
        bool touched = timer.Touched;
        string text = FocusService.FormatRemaining(touched ? timer.Remaining : timer.Total);
        if (_time.Text != text)
        {
            _time.Text = text;
            AutomationProperties.SetName(_time, $"Timer, {text}");
        }
        _presets.Visibility = touched ? Visibility.Collapsed : Visibility.Visible;
        _action.Visibility = touched ? Visibility.Visible : Visibility.Collapsed;
        _action.Set(timer.Running, touched, Active && MotionOn);
    }
}

internal sealed class NotesTile : HomeTile
{
    readonly TextBlock _text = K.T("", 11, K.Dim);

    public override string Id => "notes";

    public NotesTile()
    {
        _text.TextWrapping = TextWrapping.Wrap;
        _text.TextTrimming = TextTrimming.CharacterEllipsis;
        _text.TextAlignment = TextAlignment.Center;
        _text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        _text.LineHeight = 16;
        _text.MaxHeight = 48;
        var add = AyaKit.Pill("+ Nova nota", () => IslandWindow.Instance?.OpenProductivity("notes"), K.Accent, AyaKit.Soft(K.Accent), 28, 11, 12);
        add.HorizontalAlignment = HorizontalAlignment.Center;
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(Heading("Notas"));
        panel.Children.Add(_text.M(0, 6, 0, 0));
        panel.Children.Add(add.M(0, 6, 0, 0));
        View = panel;
    }

    // O NotesStore não avisa mudanças: a nota é relida sempre que o Início volta à tela.
    public override void Refresh()
    {
        var last = Svc.Notes.Items.OrderByDescending(n => n.Updated).FirstOrDefault();
        string text = last?.Text.Replace("\r", "").Trim() ?? "";
        _text.Text = text.Length > 0 ? text : "Nenhuma nota ainda";
    }

    public override void Preview()
    {
        Refresh();
        if (!Svc.Notes.Items.Any(n => n.Text.Trim().Length > 0)) _text.Text = "Ideias para a reunião de sexta";
    }
}

internal sealed class ShortcutsTile : HomeTile
{
    readonly System.Windows.Controls.Primitives.UniformGrid _grid = new() { Columns = 2 };
    readonly StackPanel _empty = new() { Visibility = Visibility.Collapsed };
    string? _signature;

    public override string Id => "shortcuts";

    public ShortcutsTile()
    {
        var add = AyaKit.Pill("Adicionar", () => IslandWindow.Instance?.OpenProductivity("shortcuts"), K.Accent, AyaKit.Soft(K.Accent), 28, 11, 12);
        add.HorizontalAlignment = HorizontalAlignment.Center;
        AutomationProperties.SetName(add, "Adicionar atalho");
        _empty.Children.Add(Heading("Atalhos"));
        _empty.Children.Add(Caption("Nenhum atalho ainda").M(0, 6, 0, 0));
        _empty.Children.Add(add.M(0, 6, 0, 0));
        var panel = new Grid { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(_grid);
        panel.Children.Add(_empty);
        View = panel;
    }

    protected override void OnStart() => Settings.Changed += Update;
    protected override void OnStop() => Settings.Changed -= Update;

    public override void Refresh()
    {
        var items = Settings.Current.Shortcuts.Take(4).ToList();
        string signature = string.Join("\n", items.Select(s => $"{s.Name}\t{s.Command}\t{s.Args}"));
        if (signature == _signature) return;
        _signature = signature;
        _grid.Children.Clear();
        _empty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _grid.Visibility = items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var item in items) _grid.Children.Add(Tile(item));
    }

    public override void Preview()
    {
        Refresh();
        if (Settings.Current.Shortcuts.Count > 0) return;
        _empty.Visibility = Visibility.Collapsed;
        _grid.Visibility = Visibility.Visible;
        _grid.Children.Add(Tile(new ShortcutItem { Name = "Navegador", Command = "https://exemplo" }));
        _grid.Children.Add(Tile(new ShortcutItem { Name = "Ajustes", Command = "ms-settings:" }));
        _grid.Children.Add(Tile(new ShortcutItem { Name = "Editor", Command = "editor" }));
        _grid.Children.Add(Tile(new ShortcutItem { Name = "Jogos", Command = "jogos" }));
    }

    static Button Tile(ShortcutItem item)
    {
        var (icon, ink) = Kind(item.Command);
        var face = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var mark = Ico.Make(icon, 16, ink, 1.8);
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        face.Children.Add(mark);
        if (icon == "zap") MarkFolder(item.Command, face);
        var name = K.T(item.Name, 11, K.Fg);
        name.TextAlignment = TextAlignment.Center;
        face.Children.Add(name.M(0, 4, 0, 0));
        var button = new Button
        {
            Style = K.Ghost, Height = 46, Padding = new Thickness(0), Margin = new Thickness(2), Background = K.CardStrong,
            Tag = new CornerRadius(12), Content = face, Cursor = Cursors.Hand, ToolTip = item.Name
        };
        FK.Accessible(button, "Abrir " + item.Name);
        Interaction.Press(button, 0.97);
        Span(button, face, K.Gap / 4);
        button.Click += (_, _) => Run(item);
        return button;
    }

    static (string Icon, Brush Ink) Kind(string command)
    {
        if (command.StartsWith("ms-settings", StringComparison.OrdinalIgnoreCase)) return ("settings", K.Violet);
        if (command.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || command.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || command.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) return ("cloud", K.Sky);
        return ("zap", K.Accent);
    }

    /// <summary>Troca o raio pela pasta. A consulta ao disco fica fora da interface: um HD em repouso leva segundos.</summary>
    static async void MarkFolder(string command, StackPanel face)
    {
        try
        {
            if (command.Length < 3 || command[1] != ':' || !await Task.Run(() => Directory.Exists(command))) return;
            var mark = Ico.Make("folder", 16, K.Orange, 1.8);
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            face.Children.RemoveAt(0);
            face.Children.Insert(0, mark);
        }
        catch (Exception e) { Log.Write(e); }
    }

    // Mesma abertura da página Produtividade.
    internal static void Run(ShortcutItem s)
    {
        try { Process.Start(new ProcessStartInfo(s.Command, s.Args) { UseShellExecute = true }); }
        catch (Exception e) { Hub.Notify("Atalhos", "Não foi possível executar", s.Name + ": " + e.Message, false); }
    }
}

internal sealed class SoundTile : HomeTile
{
    readonly TextBlock _value = K.Num("0%", 20, K.Fg);
    readonly PillSlider _volume = new PillSlider { Fill = K.AccentGradient, Height = 18 }.Named("Volume do sistema");
    readonly Button _mute;
    bool? _muted;

    public override string Id => "sound";

    public SoundTile()
    {
        _value.HorizontalAlignment = HorizontalAlignment.Center;
        _mute = AyaKit.Circle("volume", "Silenciar", ToggleMute, 28, K.CardStrong, K.Fg, 15);
        _mute.HorizontalAlignment = HorizontalAlignment.Center;
        _volume.Changed += v =>
        {
            Svc.Audio.Volume = (float)v;
            _value.Text = $"{v * 100:0}%";
        };
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(Heading("Som"));
        panel.Children.Add(_value.M(0, 2, 0, 0));
        panel.Children.Add(_volume.M(0, 2, 0, 4));
        panel.Children.Add(_mute);
        View = panel;
    }

    void ToggleMute()
    {
        Svc.Audio.Muted = !Svc.Audio.Muted;
        Update();
    }

    protected override void OnStart() => Svc.Audio.VolumeChanged += Update;
    protected override void OnStop() => Svc.Audio.VolumeChanged -= Update;

    public override void Refresh()
    {
        double v = Svc.Audio.Volume;
        bool muted = Svc.Audio.Muted;
        _volume.Value = v;
        _value.Text = $"{v * 100:0}%";
        if (_muted == muted) return;
        _muted = muted;
        _mute.Content = Ico.Make(muted ? "volume-off" : "volume", 15, muted ? K.Red : K.Fg, 1.8);
        string name = muted ? "Ativar som" : "Silenciar";
        _mute.ToolTip = name;
        AutomationProperties.SetName(_mute, name);
    }
}

internal sealed class AmbienceTile : HomeTile
{
    /// <summary>O que tocava antes do último pausar (vale enquanto o app estiver aberto).</summary>
    static string[] _last = Array.Empty<string>();

    readonly TextBlock _status = Caption("Parado");
    readonly PillSlider _volume = new PillSlider { Fill = K.Sky, Height = 18 }.Named("Volume dos sons");
    readonly Button _play;
    bool? _playing;

    public override string Id => "ambience";

    public AmbienceTile()
    {
        _play = AyaKit.Circle("play", "Tocar sons", Toggle, 28, K.CardStrong, K.Fg, 12);
        _play.HorizontalAlignment = HorizontalAlignment.Center;
        _volume.Changed += v => Svc.Ambience.Volume = v;
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(Heading("Ambientação"));
        panel.Children.Add(_status.M(0, 4, 0, 0));
        panel.Children.Add(_volume.M(0, 4, 0, 4));
        panel.Children.Add(_play);
        View = panel;
    }

    void Toggle()
    {
        var a = Svc.Ambience;
        if (a.Playing.Count > 0)
        {
            _last = a.Playing.ToArray();
            a.StopAll();
            return;
        }
        if (_last.Length > 0)
        {
            foreach (var id in _last) if (!a.IsOn(id)) a.Toggle(id);
            return;
        }
        foreach (var (id, _) in AmbienceMixer.Sounds)
        {
            a.Toggle(id);
            break;
        }
    }

    protected override void OnStart() => Svc.Ambience.Changed += Update;
    protected override void OnStop() => Svc.Ambience.Changed -= Update;

    public override void Refresh()
    {
        var a = Svc.Ambience;
        _volume.Value = a.Volume;
        bool playing = a.Playing.Count > 0;
        string names = string.Join(", ", AmbienceMixer.Sounds.Where(s => a.IsOn(s.Id)).Select(s => s.Name));
        _status.Text = playing ? names : "Parado";
        _status.ToolTip = playing ? names : null;
        if (_playing == playing) return;
        _playing = playing;
        _play.Content = Ico.Make(playing ? "pause" : "play", 12, K.Fg, 1.8);
        string name = playing ? "Pausar sons" : "Tocar sons";
        _play.ToolTip = name;
        AutomationProperties.SetName(_play, name);
    }
}

internal sealed class DevicesTile : HomeTile
{
    /// <summary>Uma varredura Bluetooth por vez, mesmo com o widget nas duas abas.</summary>
    static Task? _scan;
    static long _scanned = -ScanEvery;
    /// <summary>Carga de fone muda devagar, e procurar aparelhos a cada abertura da ilha pesaria na animação.</summary>
    const long ScanEvery = 60_000;

    readonly StackPanel _rows = new();

    public override string Id => "devices";

    public DevicesTile()
    {
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(Heading("Bateria"));
        panel.Children.Add(_rows.M(0, 4, 0, 0));
        View = panel;
    }

    protected override void OnStart()
    {
        Svc.Battery.Changed += Update;
        Scan();
    }

    protected override void OnStop() => Svc.Battery.Changed -= Update;

    async void Scan()
    {
        try
        {
            if (_scan is not { IsCompleted: false })
            {
                if (Environment.TickCount64 - _scanned < ScanEvery) return;
                _scanned = Environment.TickCount64;
                _scan = Svc.Bluetooth.RefreshAsync();
            }
            await _scan;
            Update();
        }
        catch (Exception e) { Log.Write(e); }
    }

    public override void Refresh()
    {
        _rows.Children.Clear();
        var pc = Svc.Battery;
        if (pc.HasBattery) Add("laptop", "Este PC", pc.Percent);
        foreach (var d in Svc.Bluetooth.Devices)
        {
            if (_rows.Children.Count >= 3) break;
            if (d.Battery is int percent) Add(Icon(d.Kind), d.Name, percent);
        }
        if (_rows.Children.Count > 0) return;
        var none = Caption("Nenhum aparelho com bateria conhecida");
        none.TextWrapping = TextWrapping.Wrap;
        _rows.Children.Add(none);
    }

    public override void Preview()
    {
        Refresh();
        if (Svc.Battery.HasBattery || Svc.Bluetooth.Devices.Any(d => d.Battery is int)) return;
        _rows.Children.Clear();
        Add("headphones", "Fone sem fio", 80);
        Add("mouse", "Mouse", 45);
    }

    void Add(string icon, string name, int percent)
    {
        var row = K.Cols("auto", "*", "auto");
        row.Height = 26;
        row.Children.Add(Ico.Make(icon, 14, K.Dim, 1.8).Vc());
        var label = K.T(name, 11, K.Dim);
        label.ToolTip = name;
        row.Children.Add(label.M(K.Gap / 4, 0, K.Gap / 4, 0).At(col: 1));
        row.Children.Add(K.Num($"{percent}%", 11, percent <= 20 ? K.Red : K.Fg).At(col: 2));
        AutomationProperties.SetName(row, $"{name}: bateria {percent}%");
        _rows.Children.Add(row);
    }

    static string Icon(BtKind kind) => kind switch
    {
        BtKind.Headphones => "headphones",
        BtKind.Earbuds => "earbuds",
        BtKind.Speaker => "speaker",
        BtKind.Mouse => "mouse",
        BtKind.Keyboard => "keyboard",
        BtKind.Gamepad => "gamepad",
        BtKind.Phone => "smartphone",
        BtKind.Watch => "watch",
        BtKind.Computer => "laptop",
        BtKind.Pen => "pen-tool",
        _ => "bluetooth"
    };
}

/// <summary>Atalho para o Espelho. A câmera só liga na página dele, nunca aqui.</summary>
internal sealed class MirrorTile : HomeTile
{
    public override string Id => "mirror";

    public MirrorTile()
    {
        var face = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var icon = Ico.Make("camera", 28, K.Violet, 1.6);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        face.Children.Add(icon);
        face.Children.Add(Heading("Espelho").M(0, 6, 0, 0));
        var open = new Button
        {
            Style = K.Ghost, Width = 96, Height = 96, Padding = new Thickness(0), Background = K.CardStrong, Tag = new CornerRadius(48),
            Content = face, Cursor = Cursors.Hand, ToolTip = "Abrir Espelho",
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        FK.Accessible(open, "Abrir Espelho");
        Interaction.Press(open, 0.97);
        open.Click += (_, _) => HomePage.Open("mirror");
        View = open;
    }
}

/// <summary>Último aviso recebido e quantos há guardados.</summary>
internal sealed class InboxTile : HomeTile
{
    readonly TextBlock _source = K.T("", 10.5, K.Sky, true), _count = K.T("", 10.5, K.Faint);
    readonly TextBlock _title = K.T("", 12, K.Fg, true), _text = K.T("", 11, K.Dim);

    public override string Id => "inbox";

    public InboxTile()
    {
        var head = K.Cols("*", "auto");
        head.Children.Add(_source);
        head.Children.Add(_count.At(col: 1));
        _text.TextWrapping = TextWrapping.Wrap;
        _text.TextTrimming = TextTrimming.CharacterEllipsis;
        _text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        _text.LineHeight = 15;
        _text.MaxHeight = 30;
        var open = AyaKit.Pill("Ver avisos", () => HomePage.Open("inbox"), K.Sky, AyaKit.Soft(K.Sky), 26, 11, 12);
        open.HorizontalAlignment = HorizontalAlignment.Left;
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(head);
        panel.Children.Add(_title.M(0, 4, 0, 0));
        panel.Children.Add(_text.M(0, 2, 0, 0));
        panel.Children.Add(open.M(0, 8, 0, 0));
        View = panel;
    }

    protected override void OnStart() => Hub.Inbox.CollectionChanged += Arrived;
    protected override void OnStop() => Hub.Inbox.CollectionChanged -= Arrived;
    void Arrived(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => Update();

    public override void Refresh()
    {
        var last = Hub.Inbox.OrderByDescending(i => i.Time).FirstOrDefault();
        if (last == null) Show("Avisos", "", "Tudo em dia", "Nenhum aviso guardado");
        else Show(last.Source, Hub.Inbox.Count == 1 ? "1 aviso" : $"{Hub.Inbox.Count} avisos", last.Title, last.Text);
    }

    public override void Preview()
    {
        Refresh();
        if (Hub.Inbox.Count == 0) Show("Agenda", "2 avisos", "Reunião em 10 min", "Sala 2, das 15:00 às 16:00.");
    }

    void Show(string source, string count, string title, string text)
    {
        _source.Text = source;
        _count.Text = count;
        _title.Text = title;
        _text.Text = text;
    }
}

/// <summary>
/// Brilho e contraste de cada tela, com um botão por monitor. Começa no secundário: é o que não tem tecla de brilho nem
/// menu ao alcance. A tela de um notebook só tem brilho; o contraste existe nos monitores que respondem a DDC/CI.
/// </summary>
internal sealed class MonitorsTile : HomeTile
{
    readonly PillSlider _light = new PillSlider { Fill = K.Orange, Height = 18 }.Named("Brilho do monitor");
    readonly PillSlider _contrast = new PillSlider { Fill = K.Violet, Height = 18 }.Named("Contraste do monitor");
    readonly TextBlock _lightText = K.Num("", 11, K.Fg), _contrastText = K.Num("", 11, K.Fg);
    readonly TextBlock _name = K.T("", 12, K.Fg, true), _role = K.T("", 11, K.Dim);
    readonly StackPanel _screens = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    readonly Grid _contrastLine;
    DisplayDevice? _screen;
    string? _built;
    bool _own;

    public override string Id => "monitors";

    public MonitorsTile()
    {
        _light.Changed += v => Send(v, _lightText, d => Svc.Brightness.SetBrightness(d, Level(v, d.Min, d.Max)));
        _contrast.Changed += v => Send(v, _contrastText, d => Svc.Brightness.SetContrast(d, Level(v, d.CMin, d.CMax)));
        _name.TextTrimming = _role.TextTrimming = TextTrimming.CharacterEllipsis;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(_name);
        words.Children.Add(_role);
        var head = K.Cols("*", "auto");
        head.Children.Add(words);
        head.Children.Add(_screens.At(col: 1).M(6, 0, 0, 0));
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(head);
        panel.Children.Add(ControlsTile.Line("sun", _light, _lightText).M(0, 10, 0, 0));
        panel.Children.Add(_contrastLine = ControlsTile.Line("contrast", _contrast, _contrastText).M(0, 8, 0, 0));
        View = panel;
    }

    static uint Level(double v, uint min, uint max) => (uint)Math.Round(min + v * (max - min));
    static double Share(uint cur, uint min, uint max) => max > min ? Math.Clamp((cur - (double)min) / (max - min), 0, 1) : 0;

    void Send(double v, TextBlock text, Action<DisplayDevice> set)
    {
        if (_screen is not { } d) return;
        _own = true;                        // o próprio aviso não pode reposicionar a barra embaixo do mouse
        try { set(d); }
        finally { _own = false; }
        text.Text = $"{v * 100:0}%";
    }

    protected override void OnStart()
    {
        Svc.Brightness.Changed += OnScreens;
        _ = Svc.Brightness.EnsureAsync();
    }

    protected override void OnStop() => Svc.Brightness.Changed -= OnScreens;

    void OnScreens() { if (!_own) Update(); }

    public override void Refresh() => Show(Svc.Brightness.Devices.Where(d => d.Max > d.Min).ToList());

    void Show(List<DisplayDevice> screens)
    {
        _screen = DisplayDevice.Pick(screens, Settings.Current.HomeMonitor);
        BuildScreens(screens);
        _name.Text = _screen?.Name ?? "Monitores";
        _name.ToolTip = _screen?.Name;
        _role.Text = _screen == null ? "Nenhuma tela ajustável" : _screen.Primary ? "Principal" : screens.Count > 1 ? "Secundário" : "Monitor";
        Line(_light, _lightText, _screen != null, _screen is { } s ? Share(s.Cur, s.Min, s.Max) : 0);
        _light.ToolTip = _screen != null ? null : "Este monitor não deixa o app mudar o brilho. Confira se o DDC/CI está ligado no menu dele";
        bool contrast = _screen is { HasContrast: true };
        Line(_contrast, _contrastText, contrast, contrast ? Share(_screen!.CCur, _screen.CMin, _screen.CMax) : 0);
        _contrastLine.ToolTip = contrast ? null : _screen is { IsInternal: true } ? "A tela do notebook não tem ajuste de contraste" : "Este monitor não oferece contraste por software";
    }

    static void Line(PillSlider bar, TextBlock text, bool on, double value)
    {
        bar.Value = value;
        bar.IsEnabled = on;
        bar.Opacity = on ? 1 : 0.4;
        text.Text = on ? $"{value * 100:0}%" : "—";
    }

    /// <summary>Um botão por tela (até três; com uma só não há o que escolher).</summary>
    void BuildScreens(List<DisplayDevice> screens)
    {
        string now = string.Join("|", screens.Select(d => d.Key + d.Name)) + ">" + _screen?.Key;
        if (now == _built) return;
        _built = now;
        _screens.Children.Clear();
        if (screens.Count < 2) return;
        foreach (var d in screens.Take(3))
        {
            bool on = ReferenceEquals(d, _screen);
            string key = d.Key;
            var b = AyaKit.Circle(d.IsInternal ? "laptop" : "monitor", "Ajustar " + d.Name, () =>
            {
                Settings.Current.HomeMonitor = key;
                Settings.Save();
                Update();
            }, 26, on ? AyaKit.Soft(K.Violet) : K.CardStrong, on ? K.Violet : K.Dim, 14);
            _screens.Children.Add(b.M(_screens.Children.Count == 0 ? 0 : 6, 0, 0, 0));
        }
    }

    public override void Preview()
    {
        var real = Svc.Brightness.Devices.Where(d => d.Max > d.Min).ToList();
        Show(real.Count > 0 ? real : new()
        {
            new DisplayDevice { Name = "Principal", Key = "p1", IsInternal = true, Primary = true, Max = 100, Cur = 80 },
            new DisplayDevice { Name = "Monitor 2", Key = "p2", Max = 100, Cur = 45, HasContrast = true, CMax = 100, CCur = 60 }
        });
    }
}

/// <summary>Volume, brilho e Não perturbar no mesmo lugar.</summary>
internal sealed class ControlsTile : HomeTile
{
    readonly PillSlider _volume = new PillSlider { Fill = K.AccentGradient, Height = 18 }.Named("Volume do sistema");
    readonly PillSlider _light = new PillSlider { Fill = K.Orange, Height = 18 }.Named("Brilho da tela");
    readonly TextBlock _volumeText = K.Num("", 11, K.Fg), _lightText = K.Num("", 11, K.Fg);
    readonly Button _mute, _dnd;
    DisplayDevice? _screen;
    (bool Muted, bool Quiet)? _shown;
    bool _own;

    public override string Id => "controls";

    public ControlsTile()
    {
        _volume.Changed += v => { Svc.Audio.Volume = (float)v; _volumeText.Text = $"{v * 100:0}%"; };
        _light.Changed += v =>
        {
            if (_screen is not { } d) return;
            _own = true;                    // o próprio aviso não pode reposicionar a barra embaixo do mouse
            try { Svc.Brightness.SetBrightness(d, (uint)Math.Round(d.Min + v * (d.Max - d.Min))); }
            finally { _own = false; }
            _lightText.Text = $"{v * 100:0}%";
        };
        _mute = AyaKit.Circle("volume", "Silenciar", () => { Svc.Audio.Muted = !Svc.Audio.Muted; Update(); }, 30, K.CardStrong, K.Fg, 15);
        _dnd = AyaKit.Circle("bell", "Ativar Não perturbar", () =>
        {
            Settings.Current.ManualDnd = !Settings.Current.ManualDnd;
            Settings.Save();
            Hub.EvaluateDnd();
            Update();
        }, 30, K.CardStrong, K.Fg, 15);
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(Line("volume", _volume, _volumeText));
        panel.Children.Add(Line("sun", _light, _lightText).M(0, 6, 0, 0));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        buttons.Children.Add(_mute);
        buttons.Children.Add(_dnd.M(10, 0, 0, 0));
        panel.Children.Add(buttons.M(0, 10, 0, 0));
        View = panel;
    }

    internal static Grid Line(string icon, PillSlider bar, TextBlock value)
    {
        var line = K.Cols("auto", "*", "34");
        line.Children.Add(Ico.Make(icon, 14, K.Dim, 1.8).Vc());
        line.Children.Add(bar.M(8, 0, 4, 0).Vc().At(col: 1));
        value.HorizontalAlignment = HorizontalAlignment.Right;
        line.Children.Add(value.Vc().At(col: 2));
        return line;
    }

    protected override void OnStart()
    {
        Svc.Audio.VolumeChanged += Update;
        Settings.Changed += Update;
        Svc.Brightness.Changed += OnScreens;
        _ = Svc.Brightness.EnsureAsync();
    }

    protected override void OnStop()
    {
        Svc.Audio.VolumeChanged -= Update;
        Settings.Changed -= Update;
        Svc.Brightness.Changed -= OnScreens;
    }

    void OnScreens() { if (!_own) Update(); }

    public override void Refresh()
    {
        double v = Svc.Audio.Volume;
        _volume.Value = v;
        _volumeText.Text = $"{v * 100:0}%";
        _screen = Svc.Brightness.Devices.FirstOrDefault(d => d.Max > d.Min);
        double light = _screen is { } s ? (s.Cur - (double)s.Min) / (s.Max - s.Min) : 0;
        _light.Value = light;
        _light.IsEnabled = _screen != null;
        _light.Opacity = _screen != null ? 1 : 0.4;
        _light.ToolTip = _screen != null ? null : "Esta tela não deixa o app mudar o brilho";
        _lightText.Text = _screen != null ? $"{light * 100:0}%" : "—";
        var state = (Svc.Audio.Muted, Settings.Current.ManualDnd);
        if (_shown == state) return;
        _shown = state;
        Paint(_mute, state.Muted ? "volume-off" : "volume", state.Muted, K.Red, state.Muted ? "Ativar som" : "Silenciar");
        Paint(_dnd, "bell", state.ManualDnd, K.Violet, state.ManualDnd ? "Desativar Não perturbar" : "Ativar Não perturbar");
    }

    public override void Preview()
    {
        Refresh();
        if (_screen != null) return;
        _light.Value = 0.7;
        _light.Opacity = 1;
        _lightText.Text = "70%";
    }

    static void Paint(Button button, string icon, bool on, Brush ink, string name)
    {
        button.Content = Ico.Make(icon, 15, on ? ink : K.Fg, 1.8);
        button.Background = on ? AyaKit.Soft(ink) : K.CardStrong;
        button.ToolTip = name;
        AutomationProperties.SetName(button, name);
    }
}
