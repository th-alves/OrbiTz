namespace OrbiTz;

/// <summary>
/// Foco no layout do app de referência: abas Timer / Pomodoro / Cronômetro / Água, blocos de 5 em 5 minutos
/// (5 a 60), tempo grande no acento laranja e ajustes no pé. Água usa o anel e os segmentos no azul.
/// Os três relógios continuam independentes e seguem rodando com a ilha recolhida (FocusService).
/// </summary>
public sealed class FocusPage : PollingPage
{
    static FocusService F => Svc.Focus;
    static WaterTracker W => Svc.Water;
    static readonly CultureInfo Pt = new("pt-BR");
    const int Blocks = 12;                 // 12 × 5 min = 60 min
    const int Cell = 5;
    static readonly Brush Orange = K.Orange, Blue = K.Sky;
    // Água: o preenchimento sobe de baixo para cima (origem no pé da célula).
    internal static readonly Point FillOrigin = new(.5, 1);
    readonly AyaHeader _header = new("Foco", AyaKit.TitleLeft("timer", "Foco"));
    readonly AyaTabs _tabs = new(new[] { "Timer", "Pomodoro", "Cronômetro", "Água" }, Orange);
    readonly TimerAction _timerAction;
    readonly Grid _picker = new() { Visibility = Visibility.Collapsed };
    Button? _trigger;
    public bool IsPickerOpen => _trigger != null;
    readonly Grid _host = new();
    readonly Grid _pPomo = new(), _pTimer = new(), _pWatch = new(), _pWater = new();
    readonly Grid[] _panels;
    int _tab;

    // Pomodoro
    TimerWater _pTank = null!;
    readonly TextBlock _pTime = K.Num("25:00", 54, Orange), _pPhase = K.T("Foco", 10.5, K.Dim);
    readonly TextBlock _pShortV = K.T("", 13, Orange, true), _pLongV = K.T("", 13, Orange, true),
                      _pCyclesV = K.T("", 13, Orange, true), _pDoneV = K.T("", 13, Orange, true);
    // Timer
    TimerWater _tTank = null!;
    readonly TextBlock _tTime = K.Num("10:00", 54, Orange);
    // Cronômetro
    readonly TextBlock _wTime = K.Num("0:00.00", 60, K.Fg);
    readonly StackPanel _wLaps = new();
    // Água
    readonly WaterWeek _week = new() { Margin = new Thickness(0, K.Gap, 0, 0) };
    readonly RingArc _wRing = new() { Width = 112, Height = 112, Stroke = Blue, Thickness = 8 };
    readonly TextBlock _wLiters = K.Num("0 L", 20, K.Fg), _wGoal = K.T("de 2 L", 10, K.Dim);
    readonly TextBlock _wGoalLabel = K.Lbl("Meta 2 L", 10.5, K.Dim, true);
    readonly TextBlock _wPct = K.Num("0%", 24, Blue), _wLeft = K.T("", 10.5, K.Dim);
    readonly WaterSurface _surface = new();
    double _wRingTarget = double.NaN;
    Button _wBell = null!, _wGoalMinus = null!, _wGoalPlus = null!;
    bool _watchTouched;
    int _lastLapCount = -1;

    public FocusPage()
    {
        _panels = new[] { _pTimer, _pPomo, _pWatch, _pWater };
        foreach (var panel in _panels) panel.RenderTransform = new TranslateTransform();
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.Children.Add(_header.M(4, 2, 4, 0));

        _tabs.Picked += i => SelectTab(i);
        _tabs.Select(1);
        _timerAction = new TimerAction(OnStart, OnReset);
        var tabsRow = K.Cols("*", "auto");
        tabsRow.Margin = new Thickness(0, 2, 4, 8);
        tabsRow.Children.Add(_tabs);
        tabsRow.Children.Add(_timerAction.At(col: 1));
        Root.Children.Add(tabsRow.At(row: 1));

        _host.Margin = new Thickness(4, 0, 4, 2);
        _host.Children.Add(_pPomo); _host.Children.Add(_pTimer); _host.Children.Add(_pWatch); _host.Children.Add(_pWater);
        Root.Children.Add(_host.At(row: 2));

        BuildPomo();
        BuildTimer();
        BuildWatch();
        BuildWater();
        SelectTab(1);
    }

    /// <summary>
    /// Quantas barras guardam água e até onde. Parado, as barras mostram a duração escolhida, cheias; iniciado, o
    /// tanque tem o tamanho da duração (ao menos uma barra) e sobe com o tempo decorrido.
    /// </summary>
    internal static (int Windows, double Level) Fill(bool started, double totalMinutes, double progress) =>
        (Math.Clamp((int)(totalMinutes / Cell), started ? 1 : 0, Blocks), started ? progress : 1);

    internal static Grid BuildBlocks(out TimerWater water, Action<int> pick)
    {
        var g = K.Rows("18", "*", "18");
        g.UseLayoutRounding = true;
        for (int i = 0; i < Blocks; i++)
        {
            if (i > 0) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
        }
        foreach (int at in new[] { 2, 5, 8, 11 })
        {
            var lbl = K.T($"{Cell * (at + 1)}", 10, K.Dim, true);
            lbl.HorizontalAlignment = HorizontalAlignment.Center;
            g.Children.Add(lbl.At(col: 2 * at));
        }
        var track = AyaKit.Soft(Orange, 0x33);
        var cells = new FrameworkElement[Blocks];
        for (int i = 0; i < Blocks; i++)
        {
            int minutes = Cell * (i + 1);
            var b = new Button
            {
                Style = K.Ghost, Tag = new CornerRadius(8), Background = track, Cursor = Cursors.Hand,
                Padding = new Thickness(0)
            };
            // A célula é a janela da água: o template Ghost centraliza o conteúdo do botão, e a célula
            // inteira acompanha a largura da ilha.
            var cell = new Grid { ClipToBounds = true };
            cell.Children.Add(b);
            cells[i] = cell;
            Interaction.Press(b, 0.96);
            b.Click += (_, _) => pick(minutes);
            FK.Accessible(b, $"Definir {minutes} minutos");
            g.Children.Add(cell.At(row: 1, col: 2 * i));
        }
        // Um elemento só por cima de todas: a onda atravessa de uma barra para a outra.
        water = new TimerWater(cells);
        Grid.SetColumnSpan(water, g.ColumnDefinitions.Count);
        g.Children.Add(water.At(row: 1));
        return g;
    }

    static Grid Clock(TextBlock value, string icon, double maxSize)
    {
        var row = K.Cols("auto", "auto");
        row.HorizontalAlignment = HorizontalAlignment.Center;
        row.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(value);
        row.Children.Add(Ico.Make(icon, 21, value.Foreground, 1.8).At(col: 1).M(6).Vc());
        var slot = new Grid();
        slot.Children.Add(row);
        // Ajuste por espaço disponível e quantidade de dígitos, sem escalar a tinta.
        int lastLength = value.Text.Length;
        void Fit()
        {
            if (slot.ActualWidth <= 0 || slot.ActualHeight <= 0) return;
            double em = value.Text.Sum(c => c is ':' or '.' ? .32 : .68);
            double size = Math.Min(maxSize, Math.Min((slot.ActualWidth - 28) / em, slot.ActualHeight / 1.25));
            value.FontSize = K.Snap(Math.Max(12, Math.Floor(size)));
        }
        slot.SizeChanged += (_, _) => Fit();
        value.SizeChanged += (_, _) =>
        {
            if (lastLength == value.Text.Length) return;
            lastLength = value.Text.Length;
            Fit();
        };
        return slot;
    }

    static Grid Countdown(Grid blocks, TextBlock value, TextBlock caption, string icon)
    {
        var body = K.Cols("3*", "2*");
        body.MaxHeight = 112;
        body.Children.Add(blocks);
        var clock = K.Rows("18", "*", "18");
        clock.Margin = new Thickness(K.Gap, 0, 0, 0);
        clock.Children.Add(Clock(value, icon, 54).At(row: 1));
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        clock.Children.Add(caption.At(row: 2));
        body.Children.Add(clock.At(col: 1));
        return body;
    }

    readonly List<Button> _triggers = new();
    readonly List<Button> _choices = new();
    int _choice;

    FrameworkElement Setting(string label, TextBlock value, int column, double opticalX)
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var title = K.T(label, 9.5, K.Dim);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(title);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(opticalX, 3, -opticalX, 0) };
        row.Children.Add(value);
        if (column < 3)
        {
            row.Children.Add(Ico.Make("chevron-down", 9, Orange, 1.8).M(4, 0, 0, 0).Vc());
            sp.Children.Add(row);
            var host = new Button { Style = K.Ghost, Tag = new CornerRadius(6), Padding = new Thickness(0, 1, 0, 1), Content = sp, HorizontalAlignment = HorizontalAlignment.Center };
            FK.Accessible(host, label);
            Interaction.Press(host, 0.96);
            FK.SetOwnsArrows(host, true);
            _triggers.Add(host);
            host.Click += (_, _) => OpenPicker(column);
            host.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Up or Key.Down)) return;
                e.Handled = true;
                OpenPicker(column);
            };
            return host;
        }
        sp.Children.Add(row);
        return sp;
    }

    void BuildPomo()
    {
        var blocks = BuildBlocks(out _pTank, m =>
        {
            // Numa pausa já iniciada as barras mostram a pausa: mudar o foco ali não teria efeito visível.
            if (F.Pomo.Running || (F.Pomo.Touched && F.Pomo.Phase != FocusPhase.Focus)) return;
            Settings.Current.FocusMinutes = m;
            Settings.Apply(SettingsChange.Behavior);
            RefreshPomo();
        });
        var main = Countdown(blocks, _pTime, _pPhase, "hourglass");
        _pPomo.Children.Add(main);

        var opts = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        for (int i = 0; i < 4; i++) opts.ColumnDefinitions.Add(new ColumnDefinition());
        var cols = new (string, TextBlock)[]
        {
            ("Pausa curta", _pShortV), ("Pausa longa", _pLongV),
            ("Por pausa longa", _pCyclesV), ("Concluídas hoje", _pDoneV)
        };
        for (int i = 0; i < cols.Length; i++)
        {
            _picker.ColumnDefinitions.Add(new ColumnDefinition());
            // A seta nas duas colunas centrais deixa a tinta 1 px à esquerda a 125%.
            opts.Children.Add(Setting(cols[i].Item1, cols[i].Item2, i, i is 1 or 2 ? .8 : 0).At(col: i));
        }
        _pPomo.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        _pPomo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(main, 0);
        _pPomo.Children.Add(opts.At(row: 1));
        _pPomo.Children.Add(_picker);
        Root.PreviewMouseDown += (_, _) =>
        {
            if (_trigger != null && !_picker.IsMouseOver && !_trigger.IsMouseOver) ClosePicker();
        };
        Root.PreviewKeyDown += PickerKeys;
    }

    // A lista cabe dentro da ilha, acima do campo. Nenhuma janela extra recebe foco.
    internal void OpenPicker(int column)
    {
        if (_tab != 1 || column < 0 || column >= _triggers.Count) return;
        var button = _triggers[column];
        bool closing = _trigger == button;
        ClosePicker();
        if (closing) return;
        _trigger = button;
        var cfg = Settings.Current;
        int[] options = column switch { 0 => [5, 10, 15], 1 => [15, 20, 30], _ => [2, 3, 4, 5, 6] };
        int current = column switch { 0 => cfg.ShortBreakMinutes, 1 => cfg.LongBreakMinutes, _ => cfg.SessionsBeforeLongBreak };
        _choice = Math.Max(0, Array.IndexOf(options, current));
        var rows = new StackPanel();
        foreach (int option in options)
        {
            bool selected = option == current;
            string text = column == 2 ? option.ToString(Pt) : $"{option} min";
            var row = AyaKit.Pill(text, () =>
            {
                ClosePicker(true);
                if (column == 0) cfg.ShortBreakMinutes = option;
                else if (column == 1) cfg.LongBreakMinutes = option;
                else cfg.SessionsBeforeLongBreak = option;
                Settings.Apply(SettingsChange.Behavior);
                RefreshPomo();
            }, selected ? Orange : K.Fg, Brushes.Transparent, 24, 11.5);
            // A tinta de “10 min” fica 1 px à direita do centro a 125%.
            if (option == 10 && row.Content is TextBlock textLabel)
                textLabel.Margin = new Thickness(-.8, 0, .8, 0);
            System.Windows.Automation.AutomationProperties.SetItemStatus(row, selected ? "Selecionado" : "");
            FK.SetOwnsArrows(row, true);
            _choices.Add(row);
            rows.Children.Add(row);
        }
        var list = K.Scroll(rows, edgeFade: false);     // com cinco opções rola na altura padrão; a escolhida já abre à vista
        list.Focusable = false;
        list.Loaded += (_, _) => { if (_trigger == button) _choices[_choice].BringIntoView(); };
        var panel = new Border
        {
            Background = K.CardStrong, BorderBrush = K.StrokeHi, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(4), Child = list,
            VerticalAlignment = VerticalAlignment.Bottom
        };
        _picker.Children.Add(panel.At(col: column));
        _picker.Visibility = Visibility.Visible;
        if (button.IsKeyboardFocusWithin) _choices[_choice].Focus();
    }

    void PickerKeys(object sender, KeyEventArgs e)
    {
        if (_trigger == null) return;
        if (e.Key is Key.Escape or Key.Tab)
        {
            ClosePicker(true);
            e.Handled = true;
        }
        else if (e.Key is Key.Down or Key.Up)
        {
            _choice = (_choice + (e.Key == Key.Down ? 1 : -1) + _choices.Count) % _choices.Count;
            _choices[_choice].Focus();
            _choices[_choice].BringIntoView();
            e.Handled = true;
        }
    }

    void ClosePicker(bool restore = false)
    {
        if (_trigger == null) return;
        if (restore && _picker.IsKeyboardFocusWithin) _trigger.Focus();
        _trigger = null;
        _picker.Visibility = Visibility.Collapsed;
        _picker.Children.Clear();
        _choices.Clear();
    }

    void BuildTimer()
    {
        var blocks = BuildBlocks(out _tTank, m =>
        {
            if (F.Timer.Running) return;
            F.TimerSet(m);
            RefreshTimer();
        });
        _tTime.Cursor = Cursors.SizeNS;
        _tTime.ToolTip = "Role o mouse ou use ↑↓ (Shift = de 5 em 5)";
        FK.Focusable(_tTime, "Timer: minutos");
        FK.SetOwnsArrows(_tTime, true);
        _tTime.PreviewMouseWheel += (_, e) => { if (Adjust(true, e.Delta > 0 ? 1 : -1)) e.Handled = true; };
        _tTime.KeyDown += (_, e) =>
        {
            int dir = e.Key switch { Key.Up or Key.Right => 1, Key.Down or Key.Left => -1, _ => 0 };
            if (dir == 0) return;
            e.Handled = true;
            Adjust(true, dir);
        };
        var main = Countdown(blocks, _tTime, K.T("Timer", 10.5, K.Dim), "timer");
        _pTimer.Children.Add(main);
        var hint = K.T("Role o mouse ou use ↑↓ para ajustar", 10, K.Dim);
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        _pTimer.Children.Add(hint.At(row: 1));
        _pTimer.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        _pTimer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
    }

    void BuildWatch()
    {
        var layout = K.Cols("3*", "2*");
        var watch = K.Rows("*", "auto", "*");
        var time = Clock(_wTime, "timer", 60);
        time.Height = 80;
        watch.Children.Add(time.At(row: 1));
        var lap = AyaKit.Pill("Registrar volta", () => F.WatchLap(), K.Fg, K.CardStrong, 28, 11, 12);
        lap.HorizontalAlignment = HorizontalAlignment.Center;
        lap.VerticalAlignment = VerticalAlignment.Top;
        watch.Children.Add(lap.At(row: 2));
        layout.Children.Add(watch);
        var scroll = K.Scroll(_wLaps);
        scroll.Margin = new Thickness(K.Gap, 0, 0, 0);
        layout.Children.Add(scroll.At(col: 1));
        _pWatch.Children.Add(layout);
    }

    void BuildWater()
    {
        var ringGrid = new Grid { Width = 112, Height = 112, VerticalAlignment = VerticalAlignment.Center };
        ringGrid.Children.Add(_surface);
        ringGrid.Children.Add(_wRing);
        // Compensação de 2 px a 125% para a linha de base da Inter no contador.
        var center = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, -1.6, 0, 1.6) };
        _wLiters.HorizontalAlignment = HorizontalAlignment.Center;
        _wGoal.HorizontalAlignment = HorizontalAlignment.Center;
        center.Children.Add(_wLiters);
        center.Children.Add(_wGoal.M(0, 1, 0, 0));
        ringGrid.Children.Add(center);

        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 0, 0) };
        var pctRow = new StackPanel { Orientation = Orientation.Horizontal };
        pctRow.Children.Add(_wPct.Vc());
        pctRow.Children.Add(K.T("da meta de hoje", 10.5, K.Dim).M(8, 0, 0, 0).Vc());
        right.Children.Add(pctRow);
        right.Children.Add(_wLeft.M(0, 6, 0, 0));

        right.Children.Add(_week);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
        btns.Children.Add(AyaKit.Pill("+ 250 ml", () =>
        {
            int g = W.Glasses, goal = W.Goal;
            if (g >= goal) return;
            W.Set(g + 1);
            RefreshWater();
        }, Blue, AyaKit.Soft(Blue), 30, 12, 14));
        // Meta editável no próprio bloco da água: − / + num copo (250 ml), de 1 a 12 copos.
        _wGoalMinus = AyaKit.Circle("minus", "Diminuir meta de água", () => StepGoal(-1), 30, K.CardStrong, K.Dim, 14);
        _wGoalLabel.VerticalAlignment = VerticalAlignment.Center;
        _wGoalLabel.Margin = new Thickness(7, 0, 7, 0);
        _wGoalPlus = AyaKit.Circle("plus", "Aumentar meta de água", () => StepGoal(1), 30, K.CardStrong, K.Dim, 14);
        var goalBox = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        goalBox.Children.Add(_wGoalMinus);
        goalBox.Children.Add(_wGoalLabel);
        goalBox.Children.Add(_wGoalPlus);
        btns.Children.Add(goalBox);
        _wBell = AyaKit.Circle("bell", "Lembretes de água", () => W.SetReminders(!W.Reminders), 30, K.CardStrong, K.Dim, 14);
        _wBell.Margin = new Thickness(8, 0, 0, 0);
        btns.Children.Add(_wBell);
        right.Children.Add(btns);

        var main = K.Cols("auto", "*");
        main.Children.Add(ringGrid);
        main.Children.Add(right.At(col: 1));
        _pWater.Children.Add(main);
    }

    bool Adjust(bool minutes, int dir)
    {
        if (F.Timer.Running || dir == 0) return false;
        int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 5 : 1;
        F.TimerAdjust(dir * step, 0);
        RefreshTimer();
        return true;
    }

    void OnStart()
    {
        switch (_tab)
        {
            case 0: F.TimerToggle(); break;
            case 1: F.PomoToggle(); break;
            case 2: F.WatchToggle(); break;
        }
        Refresh();
    }

    void OnReset()
    {
        switch (_tab)
        {
            case 0: F.TimerReset(); break;
            case 1: F.PomoReset(); break;
            case 2: _watchTouched = false; F.WatchReset(); break;
        }
        Refresh();
    }

    void StepGoal(int delta)
    {
        int goal = Math.Clamp(W.Goal, 1, 12);
        if (goal + delta is < 1 or > 12) return;
        W.SetGoal(goal + delta);
    }

    internal void SelectTab(int i)
    {
        if (i < 0 || i >= _panels.Length) return;
        int prev = _tab;
        bool changed = i != prev;
        ClosePicker();
        _tab = i;
        _tabs.Select(i);
        bool animate = changed && Polling && Settings.Current.Animations && !SystemMotion.Reduced;
        double dir = i > prev ? 1 : -1;
        for (int k = 0; k < _panels.Length; k++)
        {
            var panel = _panels[k];
            var shift = (TranslateTransform)panel.RenderTransform;
            if (k == i)
            {
                Panel.SetZIndex(panel, 1);
                panel.Visibility = Visibility.Visible;
                if (animate)
                {
                    // A aba nova entra deslizando no sentido do índice e assentando com a mola.
                    MotionEngine.Jump(panel, UIElement.OpacityProperty, 0);
                    MotionEngine.Jump(shift, TranslateTransform.XProperty, dir * 14);
                    MotionEngine.To(panel, UIElement.OpacityProperty, 1, Tz.Springs.Fade);
                    MotionEngine.To(shift, TranslateTransform.XProperty, 0, Tz.Springs.Content);
                }
                else
                {
                    MotionEngine.Jump(panel, UIElement.OpacityProperty, 1);
                    MotionEngine.Jump(shift, TranslateTransform.XProperty, 0);
                }
            }
            else if (panel.Visibility == Visibility.Visible)
            {
                Panel.SetZIndex(panel, 0);
                if (animate)
                {
                    int leaving = k;
                    MotionEngine.To(panel, UIElement.OpacityProperty, 0, Tz.Springs.Exit, 0, () =>
                    {
                        if (_tab == leaving) return;      // voltou para ela durante a saída: não recolher
                        panel.Visibility = Visibility.Collapsed;
                        MotionEngine.Jump(panel, UIElement.OpacityProperty, 1);
                        MotionEngine.Jump(shift, TranslateTransform.XProperty, 0);
                    });
                    MotionEngine.To(shift, TranslateTransform.XProperty, -dir * 10, Tz.Springs.Exit);
                }
                else
                {
                    panel.Visibility = Visibility.Collapsed;
                    MotionEngine.Jump(panel, UIElement.OpacityProperty, 1);
                    MotionEngine.Jump(shift, TranslateTransform.XProperty, 0);
                }
            }
        }
        _timerAction.Visibility = i == 3 ? Visibility.Collapsed : Visibility.Visible;
        if (i != 3)
            _timerAction.SetResetLabel(i switch
            {
                1 => "Reiniciar Pomodoro",
                2 => "Zerar cronômetro e limpar voltas",
                _ => "Reiniciar timer"
            });
        SyncAction(false);
        Refresh();
    }

    protected override void StartPolling()
    {
        _header.Start();
        F.Tick += OnTick; W.Changed += OnWater;
        Refresh();
    }

    protected override void StopPolling()
    {
        _surface.Set(_wRingTarget, false);
        _week.Set(W.DrinkingDaysMask, false);
        if (double.IsFinite(_wRingTarget))
            MotionEngine.Jump(_wRing, RingArc.ValueProperty, _wRingTarget);
        ClosePicker();
        SyncAction(false);
        // Polling já é false: os dois tanques assentam e soltam o mar.
        SyncPomoWater();
        SyncTimerWater();
        _header.Stop();
        F.Tick -= OnTick; W.Changed -= OnWater;
    }

    void OnTick()
    {
        if (!Polling) return;
        switch (_tab)
        {
            case 0: RefreshTimer(); break;
            case 1: RefreshPomo(); break;
            case 2: RefreshWatch(); break;
            default: return;
        }
        SyncAction(true);
    }

    void OnWater() => Root.Dispatcher.InvokeAsync(() =>
    {
        if (Polling && _tab == 3) RefreshWater();
    });

    void Refresh()
    {
        RefreshPomo();
        RefreshTimer();
        RefreshWatch();
        RefreshWater();
        SyncAction(Polling);
    }

    void SyncAction(bool animate)
    {
        ClockBase? clock = _tab switch { 0 => F.Timer, 1 => F.Pomo, 2 => F.Watch, _ => null };
        _timerAction.Set(clock?.Running == true, clock?.Touched == true, animate && clock != null);
    }

    void RefreshPomo()
    {
        var pm = F.Pomo; var cfg = Settings.Current;
        _pTime.Text = FocusService.FormatRemaining(pm.Remaining);
        _pPhase.Text = pm.PhaseLabel;
        SyncPomoWater();
        _pShortV.Text = $"{cfg.ShortBreakMinutes} min";
        _pLongV.Text = $"{cfg.LongBreakMinutes} min";
        _pCyclesV.Text = $"{cfg.SessionsBeforeLongBreak}";
        int done = F.History.MinutesOn(DateOnly.FromDateTime(DateTime.Today)) / Math.Max(1, cfg.FocusMinutes);
        _pDoneV.Text = $"{done}";
    }

    void RefreshTimer()
    {
        _tTime.Text = FocusService.FormatRemaining(F.Timer.Remaining);
        SyncTimerWater();
    }

    void SyncPomoWater()
    {
        var pm = F.Pomo;
        bool started = pm.Touched;
        var (windows, level) = Fill(started, started ? pm.Total.TotalMinutes : Settings.Current.FocusMinutes, pm.Progress);
        _pTank.Set(windows, level, started, pm.Running, Polling && _tab == 1);
    }

    void SyncTimerWater()
    {
        var timer = F.Timer;
        bool started = timer.Touched;
        var (windows, level) = Fill(started, timer.Total.TotalMinutes, timer.Progress);
        _tTank.Set(windows, level, started, timer.Running, Polling && _tab == 0);
    }

    static string Fmt2(TimeSpan t) => $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds / 10:00}";

    void RefreshWatch()
    {
        var sw = F.Watch;
        if (sw.Running || sw.Touched) _watchTouched = true;
        _wTime.Text = _watchTouched ? Fmt2(sw.Elapsed) : "0:00.00";
        if (_wLaps.Children.Count > 0 && _lastLapCount == sw.Laps.Count) return;
        _lastLapCount = sw.Laps.Count;
        _wLaps.VerticalAlignment = sw.Laps.Count == 0 ? VerticalAlignment.Center : VerticalAlignment.Top;
        _wLaps.Children.Clear();
        if (sw.Laps.Count == 0)
        {
            _wLaps.Children.Add(K.T("As voltas aparecem aqui", 10.5, K.Dim));
            return;
        }
        for (int i = sw.Laps.Count - 1; i >= 0; i--)
        {
            var prev = i > 0 ? sw.Laps[i - 1] : TimeSpan.Zero;
            var row = K.Cols("*", "auto");
            row.Margin = new Thickness(0, 0, 0, 4);
            row.Children.Add(K.T($"Volta {i + 1}", 11, K.Dim));
            row.Children.Add(FK.Mono(Fmt2(sw.Laps[i] - prev), 11, i == sw.Laps.Count - 1 ? K.Fg : K.Dim, false).At(col: 1));
            _wLaps.Children.Add(row);
        }
    }

    static string Liters(double v) => v.ToString("0.##", Pt) + " L";

    void RefreshWater()
    {
        int g = W.Glasses, goal = W.Goal;
        double liters = g * 0.25, goalL = goal * 0.25;
        _wLiters.Text = Liters(liters);
        _wGoal.Text = $"de {Liters(goalL)}";
        bool visible = Polling && _tab == 3;
        bool animate = visible && Settings.Current.Animations && !SystemMotion.Snap;
        double pct = Math.Clamp(g / (double)goal, 0, 1);
        if (double.IsNaN(_wRingTarget) || Math.Abs(pct - _wRingTarget) > 0.0005
            || (!animate && MotionEngine.IsAnimating(_wRing, RingArc.ValueProperty)))
        {
            if (animate && !double.IsNaN(_wRingTarget))
                MotionEngine.To(_wRing, RingArc.ValueProperty, pct, Tz.Springs.Liquid);
            else
                MotionEngine.Jump(_wRing, RingArc.ValueProperty, pct);
            _wRingTarget = pct;
        }
        _wPct.Text = $"{Math.Round(g * 100.0 / goal)}%";
        double left = Math.Max(0, goalL - liters);
        _wLeft.Text = left <= 0.001 ? "meta de hoje concluída" : $"faltam {Liters(left)}";
        _wGoalLabel.Text = $"Meta {Liters(goalL)}";
        _wGoalMinus.IsEnabled = goal > 1;
        _wGoalPlus.IsEnabled = goal < 12;
        _surface.Set(pct, animate);
        _week.Set(W.DrinkingDaysMask, animate);
        _wBell.Content = Ico.Make("bell", 14, W.Reminders ? Blue : K.Dim, 1.8);
        ToolTipService.SetToolTip(_wBell, W.Reminders ? "Lembretes de água ligados" : "Lembretes de água desligados");
    }
}
