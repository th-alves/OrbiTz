using System.Windows.Automation;

namespace TzIsland;

/// <summary>
/// Início no layout Nook do app de referência: barra superior (pílula "Início", data, relógio), quatro widgets
/// lado a lado separados por fios e as abas Diariamente / Trabalho no pé. Os dados são os mesmos serviços do app
/// (mídia, agenda, clima, foco, tarefas, área de transferência).
/// </summary>
public sealed class HomePage : PollingPage
{
    /// <summary>Mantido para o teste de medida do relógio (vão tinta hora → data).</summary>
    public const double InkGap = 7.2;

    readonly AyaHeader _header;
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromSeconds(1) };
    internal bool MediaTimerRunning => _t.IsEnabled;
    bool _shotWx;
    bool _trackReady;
    bool? _playing;

    // ---- Diariamente: mídia
    readonly Image _cover = new() { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    readonly Grid _coverHost = new();
    readonly Border _coverIcon = new() { Child = Ico.Make("music", 26, K.Faint, 1.6) };
    string _coverIconId = "music";
    readonly Border _coverBox;
    internal Border AlbumSlot => _coverBox;
    internal bool HasCoverReferences => _cover.Source != null;
    readonly TextBlock _mTitle = K.T("Nada tocando", 13, K.Fg, true), _mSub = K.T("", 10.5, K.Dim);
    readonly PillSlider _prog = new PillSlider { ReadOnly = true, Fill = K.AccentGradient, Height = 10, TrackHeight = 3, Snake = true }.Named("Progresso da música");
    readonly Button _play;
    // ---- Diariamente: clima
    readonly StackPanel _wxBody = new(), _weather = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly RingArc _waterRing = new() { Width = 64, Height = 64, Stroke = K.Sky, Thickness = 5 };
    readonly TextBlock _waterAmount = K.Num("", 12, K.Fg);
    readonly Button _addWater;
    // ---- Trabalho: pomodoro
    readonly Button _chipFoco, _chipPausa;
    readonly TextBlock _pTime = K.Num("25:00", 20, K.Orange);
    readonly Grid _ruler = new();
    readonly List<Border> _ticks = new();
    int _rulerMinutes;
    readonly TimerAction _action = new(Svc.Focus.PomoToggle, Svc.Focus.PomoReset, true);
    readonly HomeTaskTick _taskTick = new();
    readonly Slider _minutes = new() { SmallChange = 1, LargeChange = 5, TickFrequency = 1, IsSnapToTickEnabled = true, Opacity = 0, Cursor = Cursors.Hand };
    bool _syncMinutes;
    FocusPhase? _previewPhase;
    // ---- Trabalho: tarefas e prateleira
    readonly TextBlock _taskText = K.T("Ainda não há tarefas", 11, K.Dim);
    readonly TextBlock _shelfText = K.T("Nada copiado ainda", 9.5, K.Dim);
    // ---- Calendário (um por aba: cada widget tem os próprios textos)
    readonly MiniCal _calDaily = new(), _calWork = new();
    // ---- Abas
    readonly Grid _daily = new(), _work = new();
    readonly TranslateTransform _shiftDaily = new(), _shiftWork = new();
    readonly Border _tabDaily, _tabWork;
    int _tab = -1;
    // Contador da Água animado (0/8 → 1/8): só o número inteiro muda por passo; em repouso o texto é escrito direto.
    readonly Spring _waterNum = new(0);
    readonly MotionLoop _waterLoop;
    int _waterGoal = 8, _waterShown = -1;
    bool DailyActive => Polling && _tab == 0;
    bool WorkActive => Polling && _tab == 1;
    bool CanAnimate => Polling && MotionOn && Window.GetWindow(View) != null;

    public HomePage()
    {
        // Pílula do canto esquerdo: marca + "Início" (como a referência).
        var pill = new Border
        {
            Background = K.CardStrong, CornerRadius = new CornerRadius(15), Padding = new Thickness(8, 4, 14, 4),
            VerticalAlignment = VerticalAlignment.Center
        };
        var pillRow = new StackPanel { Orientation = Orientation.Horizontal };
        pillRow.Children.Add(SettingsWindow.LogoMark(18, 5).Vc());
        pillRow.Children.Add(K.T("Início", 12, K.Fg, true).M(8, 0, 0, 0).Vc());
        pill.Child = pillRow;
        _header = new AyaHeader("Início", pill);

        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.Children.Add(_header.M(4, 2, 4, 0));
        _daily.RenderTransform = _shiftDaily;
        _work.RenderTransform = _shiftWork;
        _waterLoop = new MotionLoop(() => _waterAmount.Text = $"{Math.Max(0, (int)Math.Round(_waterNum.Value))}/{_waterGoal}");
        _waterLoop.Add(_waterNum);

        // ---- Mídia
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
        _coverBox.MouseLeftButtonUp += (_, _) => Open("media");
        _mTitle.TextWrapping = TextWrapping.NoWrap; _mTitle.TextTrimming = TextTrimming.CharacterEllipsis;
        _mSub.TextWrapping = TextWrapping.NoWrap; _mSub.TextTrimming = TextTrimming.CharacterEllipsis;
        _mTitle.Cursor = Cursors.Hand;
        _mTitle.MouseLeftButtonUp += (_, _) => Open("media");
        FK.Focusable(_coverBox, "Abrir Mídia");
        _coverBox.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { e.Handled = true; Open("media"); } };
        var media = K.Cols("auto", "*");
        media.VerticalAlignment = VerticalAlignment.Center;
        media.Children.Add(_coverBox);
        var mInfo = K.Rows("auto", "auto", "*", "auto");
        mInfo.Children.Add(_mTitle);
        mInfo.Children.Add(_mSub.At(row: 1));
        mInfo.Children.Add(_prog.At(row: 2).Vc());
        var mCtl = K.Cols("*", "auto", "*");
        mCtl.Children.Add(AyaKit.Circle("skip-back", "Anterior", () => Svc.Media.Prev(), 24, Brushes.Transparent, K.Dim, 12).Vc());
        mCtl.Children.Add(_play.At(col: 1));
        mCtl.Children.Add(AyaKit.Circle("skip-forward", "Próxima", () => Svc.Media.Next(), 24, Brushes.Transparent, K.Dim, 12).At(col: 2).Vc());
        mInfo.Children.Add(mCtl.At(row: 3));
        media.Children.Add(mInfo.M(8, 0, 0, 0).At(col: 1));
        // No layout estreito, resguarda a faixa dos três botões sem reduzir os alvos.
        media.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            double size = Math.Clamp(e.NewSize.Width - 84, 74, 82);
            _coverBox.Width = _coverBox.Height = size;
        };
        // O serviço registra um copo inteiro por ação, como na página Foco.
        var water = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var gauge = new Grid { Width = 64, Height = 64 };
        gauge.Children.Add(_waterRing);
        var waterLabel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var caption = K.T("Água", 10, K.Dim);
        caption.TextAlignment = _waterAmount.TextAlignment = TextAlignment.Center;
        waterLabel.Children.Add(caption);
        waterLabel.Children.Add(_waterAmount);
        gauge.Children.Add(waterLabel);
        water.Children.Add(gauge);
        _addWater = AyaKit.Pill("+ 250 ml", () => Svc.Water.Set(Svc.Water.Glasses + 1), K.Sky, AyaKit.Soft(K.Sky), 26, 11, 12);
        _addWater.HorizontalAlignment = HorizontalAlignment.Center;
        water.Children.Add(_addWater.M(0, 4, 0, 0));
        // ---- Tempo
        var weatherTitle = K.T("Tempo", 11, K.Dim);
        weatherTitle.TextAlignment = TextAlignment.Center;
        _weather.Children.Add(weatherTitle);
        _wxBody.Margin = new Thickness(0, 6, 0, 0);
        _weather.Children.Add(_wxBody);

        // ---- Pomodoro
        _chipFoco = Chip("Foco", true);
        _chipPausa = Chip("Pausa", false);
        var chips = new StackPanel { Orientation = Orientation.Horizontal };
        chips.Children.Add(_chipFoco);
        chips.Children.Add(_chipPausa.M(6, 0, 0, 0));
        var pHead = K.Cols("*", "auto");
        pHead.Children.Add(chips.Vc());
        var countdown = new StackPanel { Orientation = Orientation.Horizontal };
        countdown.Children.Add(_pTime.Vc());
        countdown.Children.Add(AyaKit.Circle("hourglass", "Abrir Pomodoro", () => IslandWindow.Instance?.OpenFocus(1), 22, Brushes.Transparent, K.Orange, 15).Vc());
        pHead.Children.Add(countdown.At(col: 1));
        var pCtl = K.Cols("*", "auto", "auto");
        pCtl.Children.Add(_action);
        pCtl.Children.Add(AyaKit.Circle("clock", "Abrir temporizador", () => IslandWindow.Instance?.OpenFocus(0), 28, K.CardStrong, K.Fg, 15).M(6, 0, 0, 0).At(col: 1));
        pCtl.Children.Add(AyaKit.Circle("timer", "Abrir cronômetro", () => IslandWindow.Instance?.OpenFocus(2), 28, K.CardStrong, K.Fg, 15).M(6, 0, 0, 0).At(col: 2));
        var pomo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        pomo.Children.Add(pHead);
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
            OnFocus();
        };
        track.PreviewMouseWheel += (_, e) => { _minutes.Value += Math.Sign(e.Delta); e.Handled = true; };
        void Cue(bool on) => cue.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        track.IsKeyboardFocusWithinChanged += (_, _) =>
            Cue(track.IsKeyboardFocusWithin && InputManager.Current.MostRecentInputDevice is KeyboardDevice);
        track.PreviewKeyDown += (_, _) => Cue(true);
        pomo.Children.Add(track.M(0, 6, 0, 6));
        pomo.Children.Add(pCtl);
        pomo.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            _pTime.FontSize = e.NewSize.Width < 180 ? 15.2 : 20;
            bool compact = e.NewSize.Width < 172;
            ((TextBlock)_chipFoco.Content).Text = compact ? "F" : "Foco";
            ((TextBlock)_chipPausa.Content).Text = compact ? "P" : "Pausa";
            countdown.Children[1].Visibility = e.NewSize.Width < 144 ? Visibility.Collapsed : Visibility.Visible;
            pCtl.Children[2].Visibility = e.NewSize.Width < 144 ? Visibility.Collapsed : Visibility.Visible;
            pCtl.Children[1].Visibility = e.NewSize.Width < 116 ? Visibility.Collapsed : Visibility.Visible;
        };
        // ---- Tarefas
        _taskText.HorizontalAlignment = HorizontalAlignment.Center; _taskText.TextAlignment = TextAlignment.Center;
        _taskText.TextWrapping = TextWrapping.NoWrap; _taskText.TextTrimming = TextTrimming.CharacterEllipsis;
        var taskBtn = AyaKit.Pill("+ Adicionar tarefa", OpenTasks, K.Accent, AyaKit.Soft(K.Accent), 28, 11, 12);
        taskBtn.HorizontalAlignment = HorizontalAlignment.Center;
        var tasks = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var taskHeading = K.T("Tarefas", 11.5, K.Fg, true);
        taskHeading.HorizontalAlignment = HorizontalAlignment.Center;
        tasks.Children.Add(taskHeading);
        tasks.Children.Add(_taskTick.M(0, 4, 0, 0));
        tasks.Children.Add(_taskText.M(0, 6, 0, 0));
        tasks.Children.Add(taskBtn.M(0, 6, 0, 0));

        // ---- Prateleira
        var shelfBox = new Border { Width = 44, Height = 44, HorizontalAlignment = HorizontalAlignment.Center, Child = Ico.Make("clipboard", 24, K.Violet, 1.8) };
        var shelfLbl = K.T("Prateleira", 11.5, K.Fg, true); shelfLbl.HorizontalAlignment = HorizontalAlignment.Center;
        _shelfText.HorizontalAlignment = HorizontalAlignment.Center; _shelfText.TextAlignment = TextAlignment.Center;
        _shelfText.TextWrapping = TextWrapping.NoWrap; _shelfText.TextTrimming = TextTrimming.CharacterEllipsis;
        var shelfContent = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        shelfContent.Children.Add(shelfBox);
        shelfContent.Children.Add(shelfLbl.M(0, 8, 0, 0));
        shelfContent.Children.Add(_shelfText.M(0, 4, 0, 0));
        var shelf = new Button
        {
            Style = K.Ghost, Background = K.CardStrong, Tag = new CornerRadius(K.Radius),
            Cursor = Cursors.Hand, ToolTip = "Abrir Prateleira", Content = shelfContent
        };
        FK.Accessible(shelf, "Abrir Prateleira");
        Interaction.Press(shelf, 0.97);
        shelf.Click += (_, _) => Open("clipboard");

        // ---- Montagem das duas abas (4 colunas + 3 fios)
        AddWidgets(_daily, media, _calDaily.View, _weather, water);
        AddWidgets(_work, pomo, tasks, _calWork.View, shelf);

        var host = new Grid();
        host.Children.Add(_daily);
        host.Children.Add(_work);

        _tabDaily = Tab("Diariamente", 0);
        _tabWork = Tab("Trabalho", 1);
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 2, 0, 0) };
        tabs.Children.Add(_tabDaily);
        tabs.Children.Add(_tabWork.M(6, 0, 0, 0));

        var body = new Grid();
        body.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.Children.Add(host);
        body.Children.Add(tabs.At(row: 1));
        var mirror = AyaKit.Circle("camera", "Abrir Espelho", () => Open("mirror"), 24, K.CardStrong, K.Fg, 14);
        mirror.HorizontalAlignment = HorizontalAlignment.Right;
        body.Children.Add(mirror.At(row: 1));
        body.Margin = new Thickness(4, 4, 4, 0);
        Root.Children.Add(body.At(row: 1));

        _t.Tick += (_, _) => Tick();
        Root.IsVisibleChanged += (_, _) => ReleaseHiddenCover();
        SelectTab(0);
    }

    static Button Chip(string text, bool focus)
    {
        var button = AyaKit.Pill(text, () => Svc.Focus.PomoSelect(focus),
            focus ? K.Orange : K.Dim, h: 22, size: 10.5, padX: 6);
        button.ToolTip = text;
        return button;
    }
    Border Tab(string text, int index)
    {
        var tab = new Border
        {
            CornerRadius = new CornerRadius(13), Padding = new Thickness(12, 5, 12, 5),
            Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = K.T(text, 11, K.Dim, true)
        };
        tab.MouseLeftButtonUp += (_, _) => SelectTab(index);
        // Hover na aba inativa: realce discreto; clique encolhe de leve e volta com mola.
        tab.MouseEnter += (_, _) => { if (_tab != index) tab.Background = K.Stroke; };
        tab.MouseLeave += (_, _) => { if (_tab != index) tab.Background = Brushes.Transparent; };
        Interaction.Press(tab, 0.96);
        FK.Focusable(tab, text);
        tab.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { SelectTab(index); e.Handled = true; } };
        return tab;
    }

    static void AddWidgets(Grid host, params UIElement[] widgets)
    {
        for (int i = 0; i < widgets.Length; i++)
        {
            if (i > 0)
            {
                host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
                host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var sep = new Border { Width = 1, Background = K.Stroke, Margin = new Thickness(0, 6, 0, 6), IsHitTestVisible = false };
                host.Children.Add(sep.At(col: i * 2 - 1));
                var w = (FrameworkElement)widgets[i];
                w.Margin = new Thickness(8, 0, 8, 0);
                host.Children.Add(w.At(col: i * 2));
            }
            else
            {
                host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230.0 / 190, GridUnitType.Star) });
                var w = (FrameworkElement)widgets[i];
                w.Margin = new Thickness(2, 0, 6, 0);
                host.Children.Add(w.At(col: 0));
            }
        }
    }

    internal void SelectTab(int i)
    {
        if (_tab == i) return;
        if (Polling) StopTab();
        int prev = _tab;
        _tab = i;
        if (i != 0) _cover.Source = null;
        PaintTab(_tabDaily, i == 0);
        PaintTab(_tabWork, i == 1);
        // Fora do app real (testes, --shot) troca seca: o PNG precisa da geometria final.
        bool animate = CanAnimate;
        double dir = i > prev ? 1 : -1;
        for (int k = 0; k < 2; k++)
        {
            FrameworkElement tab = k == 0 ? _daily : _work;
            TranslateTransform shift = k == 0 ? _shiftDaily : _shiftWork;
            if (k == i)
            {
                Panel.SetZIndex(tab, 1);
                tab.Visibility = Visibility.Visible;
                if (!animate)
                {
                    Place(tab, shift);
                    continue;
                }
                // A aba nova entra deslizando no sentido do índice; os widgets sobem em cascata logo depois.
                MotionEngine.Jump(tab, UIElement.OpacityProperty, 0);
                MotionEngine.Jump(shift, TranslateTransform.XProperty, dir * 14);
                MotionEngine.To(tab, UIElement.OpacityProperty, 1, Tz.Springs.Fade);
                MotionEngine.To(shift, TranslateTransform.XProperty, 0, Tz.Springs.Content);
                RevealWidgets(tab);
            }
            else if (tab.Visibility == Visibility.Visible)
            {
                Panel.SetZIndex(tab, 0);
                if (!animate)
                {
                    tab.Visibility = Visibility.Collapsed;
                    Place(tab, shift);
                    continue;
                }
                int leaving = k;
                MotionEngine.To(tab, UIElement.OpacityProperty, 0, Tz.Springs.Exit, 0, () =>
                {
                    if (_tab == leaving) return;      // voltou para ela durante a saída: não recolher
                    tab.Visibility = Visibility.Collapsed;
                    Place(tab, shift);
                });
                MotionEngine.To(shift, TranslateTransform.XProperty, -dir * 10, Tz.Springs.Exit);
            }
        }
        if (Polling) StartTab();
    }

    static void Place(FrameworkElement tab, TranslateTransform shift)
    {
        MotionEngine.Jump(tab, UIElement.OpacityProperty, 1);
        MotionEngine.Jump(shift, TranslateTransform.XProperty, 0);
    }

    /// <summary>Widgets das colunas pares (os fios ficam nas ímpares) entram com fade e subida curta, em cascata.</summary>
    static void RevealWidgets(FrameworkElement tab)
    {
        if (tab is not Panel panel) return;
        Motion.RevealAll(panel.Children.OfType<FrameworkElement>()
            .Where(child => Grid.GetColumn(child) % 2 == 0 && child.Visibility == Visibility.Visible),
            Tz.Delays.Content, Tz.Delays.Stagger, 8, 0.985);
    }

    static void PaintTab(Border b, bool on)
    {
        b.Background = on ? K.CardStrong : Brushes.Transparent;
        if (b.Child is TextBlock t) t.Foreground = on ? K.Fg : K.Dim;
    }

    static void Open(string page) => IslandWindow.Instance?.OpenPage(page);
    static void OpenTasks() => IslandWindow.Instance?.OpenProductivity("tasks");

    protected override void StartPolling()
    {
        _header.Start();
        Svc.Calendar.Changed += OnCalendar;
        StartTab();
    }

    protected override void StopPolling()
    {
        _header.Stop();
        Svc.Calendar.Changed -= OnCalendar;
        StopTab();
        _waterLoop.Stop();
        ReleaseHiddenCover();
    }

    void ReleaseHiddenCover()
    {
        if (!Polling && !Root.IsVisible) _cover.Source = null;
    }

    void StartTab()
    {
        if (_tab == 0)
        {
            Settings.Changed += SyncFlow;
            Game.Changed += SyncFlow;
            Svc.Water.Changed += OnWater;
            Svc.Media.Changed += OnMedia;
            Svc.Weather.Changed += OnWeather;
        }
        else
        {
            Svc.Focus.Tick += OnFocus;
            Svc.Tasks.Changed += OnTasks;
            Svc.Clipboard.Changed += OnClipboard;
        }
        RefreshTab();
    }

    void StopTab()
    {
        if (_tab == 0)
        {
            Settings.Changed -= SyncFlow;
            Game.Changed -= SyncFlow;
            Svc.Water.Changed -= OnWater;
            Svc.Media.Changed -= OnMedia;
            Svc.Weather.Changed -= OnWeather;
            _t.Stop();
            _prog.Flowing = false;
            if (_trackReady) TrackTransition.Reset(_cover, _mTitle, _mSub);
            _trackReady = false;
            _playing = null;
        }
        else
        {
            Svc.Focus.Tick -= OnFocus;
            Svc.Tasks.Changed -= OnTasks;
            Svc.Clipboard.Changed -= OnClipboard;
            _taskTick.ShowTask(null, false);
            _action.Set(Svc.Focus.Pomo.Running, Svc.Focus.Pomo.Touched, false);
        }
    }

    void SyncFlow() => _prog.Flowing = PillSlider.MediaMotionEnabled(DailyActive);

    void RefreshTab()
    {
        RefreshComponent(nameof(OnCalendar), RefreshCalendar);
        if (_tab == 0)
        {
            OnWater();
            OnMedia();
            OnWeather();
        }
        else
        {
            RefreshComponent(nameof(OnFocus), RefreshFocus);
            RefreshComponent(nameof(OnTasks), RefreshTasks);
            RefreshComponent(nameof(OnClipboard), RefreshClipboard);
        }
    }

    void OnCalendar() { if (Polling) RefreshComponent(nameof(OnCalendar), RefreshCalendar); }
    void OnWater() { if (DailyActive) RefreshComponent(nameof(OnWater), RefreshWater); }
    void OnMedia() { if (DailyActive) RefreshComponent(nameof(OnMedia), RefreshMedia); }
    void OnWeather() { if (DailyActive) RefreshComponent(nameof(OnWeather), RefreshWeather); }
    void OnFocus() { if (WorkActive) RefreshComponent(nameof(OnFocus), RefreshFocus); }
    void OnTasks() { if (WorkActive) RefreshComponent(nameof(OnTasks), RefreshTasks); }
    void OnClipboard() { if (WorkActive) RefreshComponent(nameof(OnClipboard), RefreshClipboard); }

    internal static void RefreshComponent(string component, Action refresh)
    {
        try { refresh(); }
        catch (Exception ex) { Log.Write(new InvalidOperationException($"Início · {component}", ex)); }
    }

    void Tick()
    {
        if (!DailyActive) return;
        var (p, d) = Svc.Media.Timeline();
        _prog.Value = d > 0 ? p / d : 0;
        SyncFlow();
    }

    void RefreshWater()
    {
        int glasses = Svc.Water.Glasses, goal = Svc.Water.Goal;
        _waterGoal = goal;
        _waterRing.Value = glasses / (double)goal;
        bool animate = CanAnimate && _waterShown >= 0 && _waterShown != glasses;
        if (animate)
        {
            _waterNum.To(glasses, 0, 120, 18);
            _waterLoop.Kick();
        }
        else
        {
            _waterNum.Snap(glasses);
            _waterAmount.Text = $"{glasses}/{goal}";
        }
        _waterShown = glasses;
        AutomationProperties.SetName(_waterAmount, $"Água, {glasses} de {goal} copos");
        _addWater.IsEnabled = glasses < goal;
    }

    void RefreshMedia()
    {
        var m = Svc.Media;
        // O SMTC pode mudar a posição em pausa sem avisar o serviço.
        _t.IsEnabled = DailyActive && m.HasSession;
        TrackTransition.Update(_cover, _mTitle, _mSub, ref _trackReady, DailyActive && MotionOn);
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
            bool animate = _playing.HasValue && DailyActive && MotionOn;
            _play.Content = Ico.Make(playing ? "pause" : "play", 12, K.Fg, 1.8);
            _playing = playing;
            if (animate && _play.Content is FrameworkElement playIcon) Motion.IconIn(playIcon);
        }
        var (p, d) = Svc.Media.Timeline();
        _prog.Value = d > 0 ? p / d : 0;
        SyncFlow();
    }

    void PreviewDuration()
    {
        _pTime.Text = K.Fmt(TimeSpan.FromMinutes(_minutes.Value));
        AutomationProperties.SetName(_pTime, $"Duração selecionada: {_pTime.Text}");
        UpdateRuler((int)_minutes.Minimum, (int)_minutes.Maximum, _minutes.Value);
    }

    void RefreshFocus()
    {
        var f = Svc.Focus;
        var pm = f.Pomo;
        if (_previewPhase.HasValue) return;
        _pTime.Text = K.Fmt(TimeSpan.FromSeconds(Math.Ceiling(Math.Max(0, pm.Remaining.TotalSeconds))));
        AutomationProperties.SetName(_pTime, $"{pm.PhaseLabel}, {_pTime.Text} restantes");
        bool focus = pm.Phase == FocusPhase.Focus;
        _chipFoco.Background = focus ? AyaKit.Soft(K.Orange) : K.CardStrong;
        ((TextBlock)_chipFoco.Content).Foreground = focus ? K.Orange : K.Dim;
        _chipPausa.Background = focus ? K.CardStrong : AyaKit.Soft(K.Orange);
        ((TextBlock)_chipPausa.Content).Foreground = focus ? K.Dim : K.Orange;
        _action.SetPhase(focus);
        _action.Set(pm.Running, pm.Touched, WorkActive);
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

    void RefreshTasks()
    {
        var next = Svc.Tasks.Sorted().FirstOrDefault(t => !t.Done);
        _taskTick.ShowTask(next?.Id, WorkActive);
        _taskText.Text = next == null ? "Ainda não há tarefas" : next.Text;
    }

    void RefreshClipboard()
    {
        int n = Svc.Clipboard.Items.Count;
        _shelfText.Text = n == 0 ? "Nada copiado ainda" : n == 1 ? "1 texto na área de transferência" : $"{n} textos na área de transferência";
    }

    void RefreshCalendar()
    {
        (_tab == 0 ? _calDaily : _calWork).Refresh(DateTime.Today);
    }

    void RefreshWeather()
    {
        if (_shotWx) return;
        _wxBody.Children.Clear();
        var w = Svc.Weather;
        if (w.Ok)
        {
            ShowWeather(w.Temp, WeatherService.Label(w.Code), WeatherService.Icon(w.Code));
            return;
        }
        var hint = K.T("O tempo precisa de uma localização.", 10.5, K.Dim);
        hint.TextAlignment = TextAlignment.Center; hint.TextWrapping = TextWrapping.Wrap; hint.TextTrimming = TextTrimming.None;
        _wxBody.Children.Add(hint);
        var pick = AyaKit.Pill("Escolher local", () =>
        {
            SettingsWindow.ShowSingle("integracoes").Activate();
        }, K.Sky, AyaKit.Soft(K.Sky), 28, 11, 12);
        pick.HorizontalAlignment = HorizontalAlignment.Center;
        _wxBody.Children.Add(pick.M(0, 10, 0, 0));
    }

    // ---- Harness (--shot/--fixture): mantém a API usada pelo App e pelos testes
    internal void ShotWork()
    {
        bool refreshOnSwitch = Polling && _tab != 1;
        SelectTab(1);
        if (!refreshOnSwitch) RefreshTab();
    }
    public void ShotMedia() => RefreshComponent(nameof(OnMedia), RefreshMedia);
    public void ShotBrightness() { }
    public void ShotDate(DateTime d) { }   // o cabeçalho usa a data real; o parâmetro fica para a API do harness
    public void ShotWeather(double temp, string label, string icon = "cloud")
    {
        _shotWx = true;
        _wxBody.Children.Clear();
        ShowWeather(temp, label, icon);
    }

    /// <summary>Monta o clima com elementos novos a cada chamada: um TextBlock não pode ganhar dois pais lógicos
    /// (reaproveitar os mesmos jogava exceção no Shown e abortava a troca de página no meio).</summary>
    void ShowWeather(double temp, string label, string icon)
    {
        // O bloco ocupa a coluna inteira: ícone e temperatura grandes, descrição logo abaixo.
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(Ico.Make(icon, 32, K.Fg, 1.6).Vc());
        row.Children.Add(K.Num($"{Math.Round(temp)}°", 36, K.Fg).M(8, 0, 0, 0).Vc());
        _wxBody.Children.Add(row);
        var description = K.T(label, 13, K.Dim);
        description.TextAlignment = TextAlignment.Center;
        description.TextWrapping = TextWrapping.Wrap;
        _wxBody.Children.Add(description.M(0, 2, 0, 0));
    }
    public string ShotClockReport(FrameworkElement root) => "clock: layout Aya";
    public string ShotRowReport(FrameworkElement root, out bool ok)
    {
        Rect Bounds(FrameworkElement element) => element.TransformToAncestor(root)
            .TransformBounds(new Rect(element.RenderSize));
        var cover = Bounds(_coverBox);
        var title = Bounds(_mTitle);
        var play = Bounds(_play);
        var weather = Bounds(_weather);
        var left = Bounds(_daily.Children.OfType<Border>().Single(b => Grid.GetColumn(b) == 3));
        var right = Bounds(_daily.Children.OfType<Border>().Single(b => Grid.GetColumn(b) == 5));
        double top = title.Top - cover.Top, bottom = play.Bottom - cover.Bottom;
        double dx = (weather.Left + weather.Right - left.Right - right.Left) / 2;
        double dy = (weather.Top + weather.Bottom - left.Top - left.Bottom) / 2;
        ok = cover.Height > 0 && play.Height > 0 && weather.Height > 0 && title.Left >= cover.Right
            && Math.Abs(top) <= .5 && Math.Abs(bottom) <= .5 && Math.Abs(dx) <= .5 && Math.Abs(dy) <= .5;
        return $"geometria em DIP: título/capa {top:F2}, botão/capa {bottom:F2}, clima Δx {dx:F2}, Δy {dy:F2}";
    }

    /// <summary>Widget de calendário compacto: mês, faixa de dias com hoje destacado e próximo compromisso.</summary>
    sealed class MiniCal
    {
        readonly TextBlock _month = K.T("", 14, K.Fg, true);
        readonly System.Windows.Controls.Primitives.UniformGrid _week = new()
        {
            Rows = 1, Columns = 5, HorizontalAlignment = HorizontalAlignment.Right
        };
        readonly TextBlock _next = K.T("Sem agenda hoje", 11, K.Dim), _sub = K.T("", 10, K.Muted);

        public MiniCal()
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
            add.MouseLeftButtonUp += (_, _) => OpenTasks();
            FK.Focusable(add, "Adicionar tarefa");
            add.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { e.Handled = true; OpenTasks(); } };
            bottom.Children.Add(add);
            g.Children.Add(bottom.At(row: 2));
            View = g;
        }

        public FrameworkElement View { get; }

        readonly (TextBlock Weekday, TextBlock Number)[] _days = new (TextBlock, TextBlock)[5];
        DateTime _displayedDate;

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

        public void Refresh(DateTime today)
        {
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
}
