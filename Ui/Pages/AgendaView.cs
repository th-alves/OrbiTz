namespace TzOrbity;

/// <summary>
/// Calendário: o mês à esquerda, o dia escolhido à direita. O nome do mês mora na linha das abas, e essa altura
/// vira espaço para os dias: o destaque é sempre um círculo, do tamanho que a linha permitir.
/// </summary>
sealed class AgendaView : PageBase
{
    static readonly CultureInfo PtBr = new("pt-BR");
    static readonly string[] Wd = { "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb", "Dom" };
    static readonly Brush[] EventInk = { K.Sky, K.Violet, K.Orange };
    const double MaxDisc = 36, MinDisc = 19;

    readonly TextBlock _month = K.T("", 13.6, K.Fg, true);
    readonly Button _todayButton, _refresh;

    readonly Canvas _stage = new() { ClipToBounds = false };
    readonly Border _mark = new() { IsHitTestVisible = false };
    readonly TranslateTransform _markAt = new();
    readonly Day[] _days = new Day[42];
    int _weeks = 6;
    double _disc;
    bool _tight;

    readonly TextBlock _number = K.Num("", 34), _weekday = K.T("", 12, K.Fg, true), _distance = K.T("", 11.5, K.Dim);
    readonly StackPanel _events = new();
    readonly StackPanel _free = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _next = K.T("", 11.5, K.Dim);
    readonly TextBox _title = K.SlimBox("Novo evento"), _when = K.SlimBox("Dia todo");
    readonly TextBlock _hint = K.T("Use uma hora como 14:30, ou deixe vazio para o dia todo.", 11, K.Orange);

    DateTime _monthStart = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    DateTime _sel = DateTime.Today;

    /// <summary>Um dia da grade. Os 42 nascem uma vez e só mudam de texto e cor: trocar de dia não recria nada.</summary>
    sealed class Day
    {
        public required Button Button;
        public required TextBlock Number;
        public required StackPanel Dots;
        public DateTime Date;
    }

    /// <summary>Mês, setas e "Hoje", na linha das abas.</summary>
    public FrameworkElement Toolbar { get; }

    public AgendaView()
    {
        _todayButton = AyaKit.Pill("Hoje", () => Go(DateTime.Today), K.Accent, AyaKit.Soft(K.Accent), 28, 12, 11);
        _refresh = AyaKit.Circle("refresh", "Atualizar calendários conectados", () => _ = Svc.Calendar.RefreshIcsAsync(), 28, K.CardStrong, K.Dim, 13);
        _month.TextAlignment = TextAlignment.Center;
        _month.Width = 112;
        var bar = new StackPanel { Orientation = Orientation.Horizontal };
        bar.Children.Add(_refresh.M(0, 0, 6, 0));
        bar.Children.Add(_todayButton.M(0, 0, 6, 0));
        bar.Children.Add(AyaKit.Circle("chevron-left", "Mês anterior", () => ShiftMonth(-1), 28, K.CardStrong, K.Fg, 13));
        _month.Cursor = Cursors.Hand;
        _month.ToolTip = "Voltar para hoje";
        _month.MouseLeftButtonUp += (_, _) => Go(DateTime.Today);
        bar.Children.Add(_month.Vc());
        bar.Children.Add(AyaKit.Circle("chevron-right", "Próximo mês", () => ShiftMonth(1), 28, K.CardStrong, K.Fg, 13));
        Toolbar = bar;

        var root = K.Cols("236", "*");
        root.Margin = new Thickness(4, 2, 4, 2);
        root.SizeChanged += (_, e) => root.ColumnDefinitions[0].Width = new GridLength(e.NewSize.Width < 470 ? 196 : 236);
        root.Children.Add(BuildMonth());
        root.Children.Add(BuildDay().At(col: 1).M(14, 0, 0, 0));
        Root.Children.Add(root);
    }

    // ---------------- mês ----------------

    Grid BuildMonth()
    {
        var head = new Grid();
        for (int c = 0; c < 7; c++)
        {
            head.ColumnDefinitions.Add(new ColumnDefinition());
            var name = K.T(Wd[c], 9, K.Faint, true);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            head.Children.Add(name.At(col: c));
        }

        _mark.RenderTransform = _markAt;
        _stage.Children.Add(_mark);
        for (int i = 0; i < _days.Length; i++)
        {
            var number = K.T("", 12, K.Fg);
            number.HorizontalAlignment = HorizontalAlignment.Center;
            number.VerticalAlignment = VerticalAlignment.Center;
            var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
            var face = new Grid();
            face.Children.Add(number);
            face.Children.Add(dots);
            var button = new Button { Style = K.Ghost, Padding = new Thickness(0), Content = face };
            var day = _days[i] = new Day { Button = button, Number = number, Dots = dots };
            button.Click += (_, _) => Go(day.Date);
            _stage.Children.Add(button);
        }
        _stage.SizeChanged += (_, _) => Arrange();

        var month = new Grid();
        month.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        month.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        month.Children.Add(head.M(0, 0, 0, 3));
        month.Children.Add(_stage.At(row: 1));
        return month;
    }

    /// <summary>O maior círculo que cabe numa casa da grade. Largura e altura saem daqui iguais, sempre. Na ilha mais
    /// baixa ele para em 19 e invade um pouco a folga das vizinhas: menor que isso, o número não cabe nele.</summary>
    internal static double Disc(double width, double height, int weeks) => Math.Floor(Math.Min(width / 7, Math.Clamp(height / weeks, MinDisc, MaxDisc)));

    /// <summary>Sem largura na linha das abas para o "Hoje", clicar no nome do mês faz o mesmo.</summary>
    internal void Fit(double headWidth)
    {
        bool tight = headWidth < 495;
        if (_tight == tight) return;
        _tight = tight;
        SyncToday();
    }

    void SyncToday() => _todayButton.Visibility = _tight || _sel == DateTime.Today ? Visibility.Collapsed : Visibility.Visible;

    void Arrange()
    {
        double w = _stage.ActualWidth, h = _stage.ActualHeight;
        if (w <= 0 || h <= 0) return;
        _disc = Disc(w, h, _weeks);
        for (int i = 0; i < _days.Length; i++)
        {
            var day = _days[i];
            bool used = i < _weeks * 7;
            day.Button.Visibility = used ? Visibility.Visible : Visibility.Collapsed;
            if (!used) continue;
            day.Button.Width = day.Button.Height = _disc;
            day.Button.Tag = new CornerRadius(_disc / 2);
            ((Grid)day.Button.Content).Width = ((Grid)day.Button.Content).Height = _disc;
            day.Number.FontSize = _disc < 20 ? 10 : _disc < 30 ? 12 : 14;
            Settle(day);
            var at = Place(i);
            Canvas.SetLeft(day.Button, at.X);
            Canvas.SetTop(day.Button, at.Y);
        }
        _mark.Width = _mark.Height = _disc;
        _mark.CornerRadius = new CornerRadius(_disc / 2);
        MoveMark(false);
    }

    /// <summary>Sobe o número para os pontos caberem embaixo sem encostar.</summary>
    void Settle(Day day) => day.Number.Margin = new Thickness(0, 0, 0, day.Dots.Children.Count == 0 ? 0 : _disc < 30 ? 4 : 5);

    /// <summary>Canto da casa, no pixel inteiro: o destaque anda por transformação, que o layout não arredonda.</summary>
    Point Place(int index)
    {
        double w = _stage.ActualWidth / 7, h = _stage.ActualHeight / _weeks, dpi = VisualTreeHelper.GetDpi(_stage).DpiScaleX;
        double Snap(double v) => Math.Round(v * dpi) / dpi;
        return new(Snap(index % 7 * w + (w - _disc) / 2), Snap(index / 7 * h + (h - _disc) / 2));
    }

    void MoveMark(bool glide)
    {
        int index = Array.FindIndex(_days, d => d.Date == _sel);
        _mark.Visibility = index >= 0 && index < _weeks * 7 ? Visibility.Visible : Visibility.Collapsed;
        if (_mark.Visibility != Visibility.Visible || _disc <= 0) return;
        _mark.Background = _sel == DateTime.Today ? K.Accent : K.Fg;
        var to = Place(index);
        if (glide && MotionOn)
        {
            MotionEngine.To(_markAt, TranslateTransform.XProperty, to.X, Tz.Springs.Form);
            MotionEngine.To(_markAt, TranslateTransform.YProperty, to.Y, Tz.Springs.Form);
            return;
        }
        MotionEngine.Jump(_markAt, TranslateTransform.XProperty, to.X);
        MotionEngine.Jump(_markAt, TranslateTransform.YProperty, to.Y);
    }

    void ShiftMonth(int delta)
    {
        var month = _monthStart.AddMonths(delta);
        Go(month.AddDays(Math.Min(_sel.Day, DateTime.DaysInMonth(month.Year, month.Month)) - 1));
    }

    /// <summary>Escolhe um dia; um dia do mês vizinho leva a grade para lá.</summary>
    internal void Go(DateTime day)
    {
        bool sameMonth = day.Year == _monthStart.Year && day.Month == _monthStart.Month;
        _sel = day.Date;
        _monthStart = new(day.Year, day.Month, 1);
        _hint.Visibility = Visibility.Collapsed;
        Paint();
        MoveMark(sameMonth);
        if (!sameMonth && MotionOn) Motion.FadeIn(_stage, 0, 6);
    }

    internal static Brush InkOf(CalEvent e) => EventInk[(int)((e.Title.Sum(c => (long)c) + e.Start.Hour) % EventInk.Length)];   // long: título enorme estourava o int

    void RefreshMonth(DateTime today)
    {
        _month.Text = PtBr.TextInfo.ToTitleCase(_monthStart.ToString("MMMM", PtBr)) + (_monthStart.Year == today.Year ? "" : " " + _monthStart.Year);
        SyncToday();
        _refresh.Visibility = Settings.Current.IcsUrls.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        int offset = ((int)_monthStart.DayOfWeek + 6) % 7;   // segunda = 0
        int weeks = (offset + DateTime.DaysInMonth(_monthStart.Year, _monthStart.Month) + 6) / 7;
        var first = _monthStart.AddDays(-offset);
        var marks = new Dictionary<DateTime, List<Brush>>();
        foreach (var e in Svc.Calendar.Between(first, first.AddDays(42)))
            for (var day = e.Start.Date < first ? first : e.Start.Date; day < e.End && day < first.AddDays(42); day = day.AddDays(1))
            {
                if (!marks.TryGetValue(day, out var inks)) marks[day] = inks = new();
                if (inks.Count < 3) inks.Add(InkOf(e));
            }
        for (int i = 0; i < _days.Length; i++)
        {
            var day = _days[i];
            var date = day.Date = first.AddDays(i);
            bool isToday = date == today, isSel = date == _sel;
            day.Number.Text = date.Day.ToString(CultureInfo.InvariantCulture);
            day.Number.FontWeight = isSel || isToday ? FontWeights.SemiBold : FontWeights.Medium;
            day.Number.Foreground = isSel ? K.Ink : isToday ? K.Accent : date.Month != _monthStart.Month ? K.Muted
                : date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? K.Dim : K.Fg;
            day.Dots.Children.Clear();
            marks.TryGetValue(date, out var busy);
            foreach (var ink in busy ?? new())
                day.Dots.Children.Add(new Border { Width = 3, Height = 3, CornerRadius = new CornerRadius(1.5), Background = isSel ? K.Ink : ink, Margin = new Thickness(0.75, 0, 0.75, 2) });
            Settle(day);
            FK.Accessible(day.Button, date.ToString("d 'de' MMMM", PtBr) + (isToday ? ", hoje" : "") + (busy != null ? ", com eventos" : "") + (isSel ? ", selecionado" : ""));
        }
        if (weeks == _weeks) return;
        _weeks = weeks;
        Arrange();
    }

    // ---------------- dia ----------------

    Border BuildDay()
    {
        var date = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        date.Children.Add(_number.M(0, -4, 0, 0));
        date.Children.Add(_weekday);
        date.Children.Add(_distance.M(0, 1, 0, 0));

        _free.Children.Add(K.T("Dia livre", 14.4, K.Fg, true));
        _next.TextWrapping = TextWrapping.Wrap;
        _free.Children.Add(_next.M(0, 3, 0, 0));
        var agenda = new Grid();
        agenda.Children.Add(K.Scroll(_events));
        agenda.Children.Add(_free);

        TasksView.MaskWhen(_when);
        _when.Padding = new Thickness(30, 0, 8, 0);
        _when.ToolTip = "Hora do evento. Vazio vale para o dia todo.";
        System.Windows.Automation.AutomationProperties.SetName(_when, "Hora do evento, vazio para o dia todo");
        var clock = Ico.Make("clock", 13, K.Dim, 1.8);
        clock.HorizontalAlignment = HorizontalAlignment.Left;
        clock.IsHitTestVisible = false;
        var form = K.Cols("*", "98", "auto");
        form.Children.Add(_title);
        form.Children.Add(_when.At(col: 1).M(6, 0, 0, 0));
        form.Children.Add(clock.Vc().At(col: 1).M(17, 0, 0, 0));
        form.Children.Add(AyaKit.Circle("plus", "Adicionar evento", Add, 30, AyaKit.Soft(K.Accent, 0x40), K.Accent, 14).At(col: 2).M(6, 0, 0, 0));
        _hint.Visibility = Visibility.Collapsed;
        foreach (var box in new[] { _title, _when })
        {
            box.TextChanged += (_, _) => _hint.Visibility = Visibility.Collapsed;
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Add(); e.Handled = true; } };
        }

        var inside = K.Cols("auto", "*");
        inside.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        inside.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        inside.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        date.Width = 90;
        inside.Children.Add(date.M(4, 0, 0, 0));
        inside.Children.Add(agenda.At(col: 1));
        inside.Children.Add(Wide(_hint, 1).M(4, 4, 0, 0));
        inside.Children.Add(Wide(form, 2).M(0, 8, 0, 0));
        var card = AyaKit.Card(inside, 10, 20);
        card.SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < 270, tall = e.NewSize.Height > 190;
            date.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
            form.ColumnDefinitions[1].Width = new GridLength(narrow ? 90 : 98);
            _title.Tag = narrow ? "Evento" : "Novo evento";
            date.VerticalAlignment = _free.VerticalAlignment = tall ? VerticalAlignment.Top : VerticalAlignment.Center;
            date.Margin = new Thickness(4, tall ? 6 : 0, 0, 0);
            _free.Margin = new Thickness(0, tall ? 6 : 0, 0, 0);
            _distance.Visibility = e.NewSize.Height < 128 ? Visibility.Collapsed : Visibility.Visible;
        };
        return card;
    }

    static FrameworkElement Wide(FrameworkElement el, int row)
    {
        Grid.SetRow(el, row);
        Grid.SetColumnSpan(el, 2);
        return el;
    }

    /// <summary>Quanto falta para o dia, como se diz: hoje, amanhã, em 5 dias.</summary>
    internal static string Distance(DateTime day, DateTime today) => (day.Date - today.Date).Days switch
    {
        0 => "Hoje", 1 => "Amanhã", -1 => "Ontem", > 0 and var n => $"Em {n} dias", var n => $"Há {-n} dias"
    };

    void RefreshDay(DateTime today)
    {
        _number.Text = _sel.Day.ToString(CultureInfo.InvariantCulture);
        _number.Foreground = _sel == today ? K.Accent : K.Fg;
        _weekday.Text = PtBr.TextInfo.ToTitleCase(PtBr.DateTimeFormat.GetDayName(_sel.DayOfWeek).Split('-')[0]);
        _distance.Text = Distance(_sel, today);

        var events = Svc.Calendar.Between(_sel, _sel.AddDays(1));
        _events.Children.Clear();
        foreach (var e in events) _events.Children.Add(Row(e));
        _free.Visibility = events.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (events.Count > 0) return;
        var from = _sel.AddDays(1) > DateTime.Now ? _sel.AddDays(1) : DateTime.Now;
        _next.Text = Svc.Calendar.Between(from, from.AddDays(60)).FirstOrDefault(e => e.Start >= from) is { } next
            ? $"Depois: {next.Title}, {next.Start.ToString(next.AllDay ? "d 'de' MMM" : "d 'de' MMM 'às' HH:mm", PtBr).Replace(".", "")}"
            : "Escreva abaixo para marcar algo.";
    }

    Border Row(CalEvent e)
    {
        var ink = InkOf(e);
        var g = K.Cols("auto", "*", "auto", "auto");
        g.Children.Add(K.T(e.AllDay ? "Dia todo" : e.Start.ToString("HH:mm", PtBr), 12, ink, true).Vc().M(12, 0, 0, 0));
        var title = K.T(e.Title, 12.8, K.Fg, true);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        g.Children.Add(title.Vc().At(col: 1).M(10, 0, 6, 0));
        string side = e.Location.Length > 0 ? e.Location : e.AllDay || e.End.Date != e.Start.Date ? "" : "até " + e.End.ToString("HH:mm", PtBr);
        var place = K.T(side, 11.5, K.Dim);
        place.MaxWidth = 110;
        place.TextTrimming = TextTrimming.CharacterEllipsis;
        g.Children.Add(place.Vc().At(col: 2).M(0, 0, 10, 0));
        if (Svc.Calendar.IsLocal(e)) g.Children.Add(K.IconBtn("\uE711", "Remover " + e.Title, () => Svc.Calendar.RemoveLocal(e), 9, 22, 22, K.Dim).Vc().At(col: 3).M(-4, 0, 5, 0));
        return new Border
        {
            Height = 30, CornerRadius = new CornerRadius(10), Background = AyaKit.Soft(ink, 0x1F), Child = g, Margin = new Thickness(0, 0, 0, 5),
            Opacity = e.End < DateTime.Now ? 0.55 : 1, ToolTip = e.Title + (e.Location.Length > 0 ? "\n" + e.Location : "")
        };
    }

    // ---------------- criar ----------------

    public override bool KeepOpen => _title.IsKeyboardFocusWithin || _when.IsKeyboardFocusWithin;
    public override void Shown() { Svc.Calendar.Changed += Refresh; Settings.Changed += Refresh; Refresh(); }
    public override void Hidden() { Svc.Calendar.Changed -= Refresh; Settings.Changed -= Refresh; }

    /// <summary>Leva o cursor ao campo de evento novo.</summary>
    internal void StartEvent()
    {
        IslandWindow.Instance?.EnableKeyboard();
        _title.Dispatcher.BeginInvoke(() => _title.Focus(), DispatcherPriority.Input);
    }

    internal static bool TryEventTime(DateTime selected, string text, out DateTime start)
    {
        start = default;
        if (!TasksView.TryParseWhen(text.Trim(), out var time)) return false;
        start = selected.Date.Add(time.TimeOfDay);
        return start <= DateTime.MaxValue.AddHours(-1);
    }

    /// <summary>O evento que os campos descrevem: sem hora, o dia inteiro; hora que não existe, nada.</summary>
    internal static CalEvent? Compose(DateTime day, string title, string when)
    {
        if (string.IsNullOrWhiteSpace(when)) return new() { Title = title.Trim(), Start = day.Date, End = day.Date.AddDays(1), AllDay = true };
        return TryEventTime(day, when, out var start) ? new() { Title = title.Trim(), Start = start, End = start.AddHours(1) } : null;
    }

    void Add()
    {
        if (string.IsNullOrWhiteSpace(_title.Text)) { StartEvent(); return; }
        if (Compose(_sel, _title.Text, _when.Text) is not { } e)
        {
            _hint.Visibility = Visibility.Visible;
            _when.Focus();
            _when.SelectAll();
            return;
        }
        _title.Text = _when.Text = "";
        Svc.Calendar.AddLocal(e);
        Refresh();
    }

    void Refresh()
    {
        Paint();
        MoveMark(false);
    }

    void Paint()
    {
        var today = DateTime.Today;
        RefreshMonth(today);
        RefreshDay(today);
    }
}
