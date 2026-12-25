namespace TzOrbity;

/// <summary>Central de avisos: um cartão por origem, com os importantes no topo.</summary>
public sealed class InboxPage : PageBase
{
    static readonly Brush ImportantStroke = AyaKit.Soft(K.Orange, 0x59);

    readonly AyaHeader _header;
    readonly Button _clear;
    readonly StackPanel _list = new();
    readonly StackPanel _empty;
    readonly TextBlock _emptyStatus = K.T("", 11.5, K.Dim);
    readonly Dictionary<string, Row> _rows = new();
    readonly List<FrameworkElement> _cards = new();
    readonly List<(TextBlock Text, DateTime Time)> _groupTimes = new();
    readonly DispatcherTimer _minute = new();
    bool _bulk;

    sealed record Row(InboxItem Item, Grid View, TextBlock When, Border Dot, Button Star);

    public InboxPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        _clear = AyaKit.Pill("Limpar", Hub.ClearInbox, K.Fg, K.CardStrong, 26, 12, 11);
        _clear.ToolTip = "Limpar tudo";
        _clear.Margin = new Thickness(K.Gap / 2, 0, 0, 0);
        _header = AyaKit.Header("bell", "Notificações", _clear);
        Root.Children.Add(_header.M(4, 0, 4, K.Gap / 2));

        _empty = AyaKit.EmptyState(Ico.Make("check-circle", 30, K.Dim, 1.4), "Tudo em dia", _emptyStatus);
        var host = new Grid();
        host.Children.Add(K.Scroll(_list));
        host.Children.Add(_empty);
        Root.Children.Add(host.At(row: 1));

        Root.SizeChanged += (_, e) => _header.ShowDate(e.NewSize.Width >= 500);
        // Só os textos de hora relativa: nada é reconstruído nem reanimado.
        _minute.Tick += (_, _) => { _minute.Interval = AyaHeader.NextMinuteDelay(DateTime.Now); RefreshTimes(); };
    }

    public override IEnumerable<FrameworkElement> RevealTargets =>
        new FrameworkElement[] { _header }.Concat(_cards.Count == 0 ? new FrameworkElement[] { _empty } : _cards.Take(4));

    public override void Shown()
    {
        _header.Start();
        Hub.Inbox.CollectionChanged -= OnChange;
        Hub.Inbox.CollectionChanged += OnChange;
        Svc.WinNotifs.StatusChanged -= UpdateStatus;
        Svc.WinNotifs.StatusChanged += UpdateStatus;
        Rebuild(false);
        _minute.Interval = AyaHeader.NextMinuteDelay(DateTime.Now);
        _minute.Start();
    }

    public override void Hidden()
    {
        _header.Stop();
        _minute.Stop();
        Hub.Inbox.CollectionChanged -= OnChange;
        Svc.WinNotifs.StatusChanged -= UpdateStatus;
    }

    void UpdateStatus() => _emptyStatus.Text = "Notificações do Windows: " + Svc.WinNotifs.Status;

    void OnChange(object? s, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (!_bulk) Rebuild(true);
    }

    static string Ago(DateTime time)
    {
        var now = DateTime.Now;
        var age = now - time;
        if (age.TotalMinutes < 1) return "agora";
        if (age.TotalMinutes < 60) return $"{(int)age.TotalMinutes} min";
        if (time.Date == now.Date) return $"{(int)age.TotalHours} h";
        if (time.Date == now.Date.AddDays(-1)) return "ontem";
        return time.ToString("dd/MM", AyaKit.Pt);
    }

    void RefreshTimes()
    {
        foreach (var row in _rows.Values) row.When.Text = Ago(row.Item.Time);
        foreach (var (text, time) in _groupTimes) text.Text = Ago(time);
    }

    void Rebuild(bool animateNew)
    {
        var focused = _list.IsKeyboardFocusWithin ? Keyboard.FocusedElement as UIElement : null;
        foreach (var row in _rows.Values) (row.View.Parent as Panel)?.Children.Remove(row.View);
        _list.Children.Clear();
        _cards.Clear();
        _groupTimes.Clear();

        int count = Hub.Inbox.Count;
        _clear.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ((TextBlock)_clear.Content).Text = $"Limpar · {count}";
        System.Windows.Automation.AutomationProperties.SetName(_clear, count == 1 ? "Limpar tudo, 1 notificação" : $"Limpar tudo, {count} notificações");
        UpdateStatus();
        _empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var alive = new HashSet<string>(Hub.Inbox.Select(x => x.Id));
        foreach (var id in _rows.Keys.Where(k => !alive.Contains(k)).ToList()) _rows.Remove(id);

        foreach (var grp in Hub.Inbox.GroupBy(x => x.Source).OrderByDescending(g => g.Any(x => x.Important)).ThenByDescending(g => g.Max(x => x.Time)))
        {
            var items = grp.OrderByDescending(x => x.Important).ThenByDescending(x => x.Time).ToList();
            var card = Group(grp.Key, items, animateNew);
            _cards.Add(card);
            _list.Children.Add(card);
        }
        focused?.Focus();
    }

    Border Group(string source, List<InboxItem> items, bool animateNew)
    {
        bool important = items.Any(x => x.Important);
        string name = source.Length > 0 ? source : "Aviso";
        var stack = new StackPanel();
        var card = AyaKit.Card(stack, 0, 20);
        card.Padding = new Thickness(12, 8, 8, 3);
        card.Margin = new Thickness(0, 0, 0, K.Gap / 2);
        if (important) card.BorderBrush = ImportantStroke;

        var head = K.Cols("auto", "*", "auto");
        head.Background = Brushes.Transparent;
        head.Margin = new Thickness(0, 0, 0, 4);
        head.Children.Add(AppBadge(source, items));

        var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 8, 0) };
        title.Children.Add(K.T(name, 13, K.Fg, true).Vc());
        if (items.Count > 1) title.Children.Add(AyaKit.Tag(items.Count.ToString(CultureInfo.InvariantCulture), K.Dim).M(7, 0, 0, 0));
        head.Children.Add(title.At(col: 1));

        var newest = items.Max(x => x.Time);
        TextBlock? hour = null;
        // Com um aviso só, a hora já aparece na própria linha.
        if (items.Count > 1)
        {
            var when = K.T(Ago(newest), 11, K.Faint);
            _groupTimes.Add((when, newest));
            when.HorizontalAlignment = HorizontalAlignment.Right;
            head.Children.Add(when.At(col: 2).M(0, 0, 6, 0));
            hour = when;
        }

        var drop = K.IconBtn("\uE8BB", "Dispensar tudo de " + name, () => Dismiss(card, () => RemoveGroup(items)), 9, 26, 24, K.Dim);
        drop.Opacity = 0;
        RevealOnHover(head, drop, hour);
        head.Children.Add(drop.At(col: 2));
        stack.Children.Add(head);

        foreach (var item in items)
        {
            stack.Children.Add(new Border { Height = 1, Background = K.Stroke, IsHitTestVisible = false });
            bool fresh = !_rows.TryGetValue(item.Id, out var row);
            if (fresh) _rows[item.Id] = row = BuildRow(item);
            Sync(row!);
            stack.Children.Add(row!.View);
            if (fresh && animateNew && MotionOn) K.FadeIn(row.View);
        }
        return card;
    }

    void RemoveGroup(IReadOnlyList<InboxItem> items)
    {
        _bulk = true;
        try
        {
            foreach (var item in items) Hub.Inbox.Remove(item);      // só os que estavam à vista: um aviso novo fica
        }
        finally { _bulk = false; }
        Rebuild(false);
    }

    /// <summary>O ícone do aplicativo que avisou; o de uma marca conhecida continua o da ilha.</summary>
    static Border AppBadge(string source, List<InboxItem> items)
    {
        var badge = SourceBadge(source);
        if (Brand.Match(source) != null) return badge;
        void Put(ImageSource image) { badge.Background = null; badge.Child = AppLogo.Picture(image, 26); }
        var icons = items.Select(i => i.Icon).OfType<Task<ImageSource?>>().ToList();
        // O primeiro que já deu certo; senão, espera o mais novo.
        if (AppLogo.Show(badge, icons.FirstOrDefault(i => i is { IsCompletedSuccessfully: true, Result: not null }) ?? icons.FirstOrDefault(), Put) is { } ready) Put(ready);
        return badge;
    }

    static Border SourceBadge(string source)
    {
        var brand = Brand.Match(source);
        if (brand != null) return Brand.Badge(brand, 28);
        var (icon, ink) = source switch
        {
            "Bateria" => ("battery", K.Orange),
            "Agenda" => ("calendar", K.Sky),
            "Downloads" or "Atualização" => ("download", K.Green),
            "Capturas" => ("image", K.Violet),
            "Timer" => ("timer", K.Orange),
            "Foco" => ("hourglass", K.Orange),
            "Água" => ("drop", K.Sky),
            "Mensagem" => ("mail", K.Sky),
            "Não perturbar" => ("bell", K.Violet),
            "Área de transferência" => (Ico.Notification(source), K.Violet),
            "Tarefas" or "Atalhos" or "Captura rápida" or "TzOrbity" => (Ico.Notification(source), (Brush)K.Accent),
            _ => (Ico.Notification(source), K.Dim)
        };
        return AyaKit.Badge(icon, ink, 28, 14);
    }

    Row BuildRow(InboxItem it)
    {
        var view = K.Cols("*", "auto");
        view.Background = Brushes.Transparent;

        var text = new StackPanel { Margin = new Thickness(0, 6, 8, 6), VerticalAlignment = VerticalAlignment.Center };
        var line = K.Cols("auto", "*");
        var dot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Background = K.Orange, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        line.Children.Add(dot);
        var title = K.T(it.Title, 13, K.Fg, true);
        title.ToolTip = it.Title;
        line.Children.Add(title.At(col: 1));
        text.Children.Add(line);
        if (it.Text.Length > 0)
        {
            var body = K.T(it.Text, 12, K.Dim);
            body.TextWrapping = TextWrapping.Wrap;
            body.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            body.LineHeight = 16;
            body.MaxHeight = 32;
            body.ToolTip = it.Text;
            text.Children.Add(body);
        }
        if (it.Reply.Length > 0)
        {
            var reply = AyaKit.Pill("Responder", () => IslandWindow.Instance?.Answer(it), K.Fg, K.CardStrong, 26, 12, 11);
            reply.HorizontalAlignment = HorizontalAlignment.Left;
            reply.Margin = new Thickness(0, 6, 0, 2);
            System.Windows.Automation.AutomationProperties.SetName(reply, "Responder a " + it.Reply);
            text.Children.Add(reply);
        }
        view.Children.Add(text);

        var when = K.T(Ago(it.Time), 11, K.Faint);
        when.VerticalAlignment = VerticalAlignment.Top;
        when.HorizontalAlignment = HorizontalAlignment.Right;
        when.Margin = new Thickness(0, 7, 6, 0);
        view.Children.Add(when.At(col: 1));

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 0, 0), Opacity = 0 };
        var star = K.IconBtn("\uE734", "Marcar como importante", () => { it.Important = !it.Important; Rebuild(false); }, 12, 26, 24, K.Dim);
        actions.Children.Add(star);
        actions.Children.Add(K.IconBtn("\uE711", "Dispensar", () => Dismiss(view, () => Hub.Inbox.Remove(it)), 10, 26, 24, K.Dim));
        view.Children.Add(actions.At(col: 1));
        RevealOnHover(view, actions, when);

        return new Row(it, view, when, dot, star);
    }

    static void Sync(Row row)
    {
        bool on = row.Item.Important;
        row.Dot.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        var glyph = (TextBlock)row.Star.Content;
        glyph.Text = on ? "\uE735" : "\uE734";
        glyph.Foreground = on ? K.Orange : K.Dim;
        string tip = on ? "Desmarcar importante" : "Marcar como importante";
        row.Star.ToolTip = tip;
        System.Windows.Automation.AutomationProperties.SetName(row.Star, tip);
        row.When.Text = Ago(row.Item.Time);
    }

    /// <summary>
    /// Os botões tomam o lugar da hora. Só a opacidade muda: o layout fica igual e o Tab continua chegando neles.
    /// </summary>
    static void RevealOnHover(FrameworkElement area, UIElement buttons, UIElement? hour)
    {
        void Apply()
        {
            bool on = area.IsMouseOver || area.IsKeyboardFocusWithin;
            buttons.Opacity = on ? 1 : 0;
            if (hour != null) hour.Opacity = on ? 0 : 1;
        }
        area.MouseEnter += (_, _) => Apply();
        area.MouseLeave += (_, _) => Apply();
        area.IsKeyboardFocusWithinChanged += (_, _) => Apply();
    }

    static void Dismiss(UIElement el, Action remove)
    {
        if (!MotionOn) { remove(); return; }
        el.IsHitTestVisible = false;
        MotionEngine.To(el, UIElement.OpacityProperty, 0, Tz.Springs.Fade, 0, remove);
    }
}
