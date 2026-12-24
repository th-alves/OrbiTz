using System.Windows.Automation;
using System.Windows.Shapes;

namespace TzOrbity;

/// <summary>
/// Peças do layout de páginas inspirado no app de referência (Aya Notch): barra superior com anel, data, relógio
/// e botão de fixar; cartões escuros; abas com sublinhado; botões em pílula e em círculo. Usa só os tokens K.*
/// (o acento de cada página sai de K.Orange/K.Sky/K.Accent/K.Red) e mantém a barra lateral do TzOrbity.
/// </summary>
public static class AyaKit
{
    public static readonly CultureInfo Pt = new("pt-BR");

    /// <summary>Versão translúcida de um token de cor (fundo suave de pílula/cartão).</summary>
    public static Brush Soft(Brush b, byte alpha = 0x26)
    {
        if (ReferenceEquals(b, K.Accent)) return K.AccentTint(alpha);
        var c = ((SolidColorBrush)b).Color;
        var s = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        s.Freeze();
        return s;
    }

    public static Border Card(UIElement child, double pad = K.Gap, double radius = 20) => new()
    {
        Background = K.Card, BorderBrush = K.CardStroke, BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(radius), Padding = new Thickness(pad), Child = child
    };

    public static StackPanel EmptyState(FrameworkElement icon, string title, string guidance) =>
        EmptyState(icon, title, K.T(guidance, 11.5, K.Dim));

    public static StackPanel EmptyState(FrameworkElement icon, string title, TextBlock guidance)
    {
        var panel = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var label = K.T(title, 14, K.Fg, true);
        label.TextAlignment = TextAlignment.Center;
        label.TextWrapping = TextWrapping.Wrap;
        guidance.TextAlignment = TextAlignment.Center;
        guidance.TextWrapping = TextWrapping.Wrap;
        panel.Children.Add(icon);
        panel.Children.Add(label.M(0, 8, 0, 2));
        panel.Children.Add(guidance);
        return panel;
    }

    /// <summary>Caixa com contorno tracejado (estado vazio da Prateleira). Border não traceja: o traço é um Rectangle.</summary>
    public static Border Dashed(UIElement child, double radius = 18)
    {
        var g = new Grid();
        g.Children.Add(new Rectangle
        {
            Stroke = K.Stroke, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 4 },
            RadiusX = radius, RadiusY = radius, Fill = Brushes.Transparent, IsHitTestVisible = false
        });
        g.Children.Add(child);
        return new Border { Child = g };
    }

    public static Button Pill(string text, Action click, Brush fg, Brush? bg = null, double h = 30, double size = K.ButtonLabelSize, double padX = 14)
    {
        var b = new Button
        {
            Style = K.Ghost, Height = h, Padding = new Thickness(padX, 0, padX, 0), Tag = new CornerRadius(h / 2),
            Background = bg ?? Soft(fg), Content = K.Lbl(text, size, fg, true), Cursor = Cursors.Hand
        };
        FK.Accessible(b, text);
        Interaction.Press(b);
        b.Click += (_, _) => click();
        return b;
    }

    public static Button Circle(string icon, string tip, Action click, double size = 30, Brush? bg = null, Brush? fg = null, double iconSize = 14)
    {
        var b = new Button
        {
            Style = K.Ghost, Width = size, Height = size, Padding = new Thickness(0), Tag = new CornerRadius(size / 2),
            Background = bg ?? K.CardStrong, Content = Ico.Make(icon, iconSize, fg ?? K.Fg, 1.8), ToolTip = tip, Cursor = Cursors.Hand
        };
        FK.Accessible(b, tip);
        Interaction.Press(b);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Barra superior padrão das seções: marca, alfinete e título à esquerda; ações próprias antes da data.</summary>
    public static AyaHeader Header(string icon, string title, params UIElement[] extraRight) =>
        new("", TitleLeft(icon, title), extraRight);

    /// <summary>Ícone num disco com a cor da seção bem suave (estado, tipo de item, origem de um aviso).</summary>
    public static Border Badge(string icon, Brush ink, double size = 34, double iconSize = 16) =>
        Badge(Ico.Make(icon, iconSize, ink, 1.7), ink, size);

    public static Border Badge(FrameworkElement icon, Brush ink, double size = 34)
    {
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = Soft(ink), Child = icon,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    /// <summary>Etiqueta de estado: texto na cor dele sobre a mesma cor, suave.</summary>
    public static Border Tag(string text, Brush ink) => new()
    {
        Background = Soft(ink), CornerRadius = new CornerRadius(10), Height = 20, Padding = new Thickness(9, 0, 9, 0),
        VerticalAlignment = VerticalAlignment.Center, Child = K.Lbl(text, 11, ink, true)
    };

    /// <summary>Fio vertical entre colunas, como no Início.</summary>
    public static Border Divider() => new() { Width = 1, Background = K.Stroke, IsHitTestVisible = false };

    public static FrameworkElement TitleLeft(string icon, string title) =>
        TitleLeft(Ico.Make(icon, 14, K.Fg, 1.8), title);

    public static FrameworkElement TitleLeft(FrameworkElement icon, string title)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(icon.Vc());
        sp.Children.Add(K.T(title, K.CompactTitleSize, K.Fg, true).M(7, 0, 0, 0).Vc());
        return sp;
    }
}

/// <summary>
/// Barra superior das páginas: à esquerda a marca do app, o botão de fixar a ilha, o lápis (só no Início) e o título;
/// à direita as ações da página, a data, o relógio e a cápsula da bateria (só em PC com bateria). O relógio só corre
/// entre Start/Stop (a página chama em Shown/Hidden), então página fechada não acorda a UI.
/// </summary>
public sealed class AyaHeader : Grid
{
    readonly TextBlock _title, _date, _clock;
    readonly BatteryPill _level = new();
    readonly Border _battery;
    readonly Button _pin;
    readonly StackPanel _left = new()
    {
        Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Left
    };
    Button? _edit;
    bool _editing;
    readonly DispatcherTimer _t = new();
    bool _active;
    Action<SettingsChange>? _onSettings;

    public AyaHeader(string title, UIElement? left = null, params UIElement[] extraRight)
    {
        Height = 30;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _title = K.T(title, K.CompactTitleSize, K.Fg, true);
        // Engrenagem, e não a marca do TzOrbity: um logotipo ali não dizia que abre as Configurações. O alvo tem 26 e a margem
        // devolve o desenho ao lugar que ele tinha sozinho.
        var brand = new Button
        {
            Style = K.Ghost, Width = 26, Height = 26, Padding = new Thickness(0), Tag = new CornerRadius(8),
            Margin = new Thickness(-3, 0, -3, 0), Cursor = Cursors.Hand,
            ToolTip = "Abrir configurações"
        };
        brand.Content = NewsDot.On(Ico.Make("gear", 18, K.Fg, 1.7), brand);
        FK.Accessible(brand, "Abrir configurações");
        Interaction.Press(brand);
        brand.Click += (_, _) => IslandWindow.Instance?.OpenSettings(null);
        _left.Children.Add(brand);
        _pin = new Button
        {
            Style = K.Ghost, Width = 26, Height = 26, Padding = new Thickness(0), Tag = new CornerRadius(13),
            Margin = new Thickness(K.Gap / 2, 0, 0, 0), Cursor = Cursors.Hand
        };
        FK.Focusable(_pin, null);
        Interaction.Press(_pin);
        _pin.Click += (_, _) =>
        {
            Settings.Current.PinIsland = !Settings.Current.PinIsland;
            Settings.Apply(SettingsChange.Behavior);
            SyncPin();
        };
        _left.Children.Add(_pin);
        // Sem título (Mídia e Início) a esquerda termina no alfinete.
        var name = left ?? (title.Length > 0 ? _title : null);
        if (name != null)
        {
            if (name is FrameworkElement named) named.Margin = new Thickness(K.Gap / 2, 0, 0, 0);
            _left.Children.Add(name);
        }
        Children.Add(_left);

        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        foreach (var e in extraRight)
        {
            if (e is FrameworkElement fe) fe.VerticalAlignment = VerticalAlignment.Center;
            right.Children.Add(e);
        }
        _date = K.T("", 12, K.Dim).Vc();
        if (extraRight.Length > 0) _date.Margin = new Thickness(K.Gap * 0.75, 0, 0, 0);
        right.Children.Add(_date);
        _clock = K.Num("", 13, K.Fg).M(14, 0, 0, 0).Vc();
        right.Children.Add(_clock);
        _battery = new Border
        {
            Child = _level, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(2), Margin = new Thickness(K.Gap / 2 - 2, 0, 0, 0)
        };
        right.Children.Add(_battery);
        Children.Add(right.At(col: 1));
        SyncPin();
        SyncBattery(false);
    }

    /// <summary>Lápis ao lado do alfinete (só o Início usa).</summary>
    public void AddEdit(Action edit)
    {
        if (_edit != null) return;
        _edit = new Button
        {
            Style = K.Ghost, Width = 26, Height = 26, Padding = new Thickness(0), Tag = new CornerRadius(13),
            Margin = new Thickness(K.Gap / 4, 0, 0, 0), Cursor = Cursors.Hand
        };
        FK.Focusable(_edit, null);
        Interaction.Press(_edit);
        _edit.Click += (_, _) => edit();
        _left.Children.Insert(2, _edit);
        SetEditing(false);
    }

    public void FocusEdit() => _edit?.Focus();

    public void SetEditing(bool on)
    {
        if (_edit == null) return;
        _editing = on;
        var icon = Ico.Make(on ? "check" : "pen", 14, on ? K.Accent : K.Faint, 1.8);
        // Em edição o lápis vira um botão com nome: é a saída, e precisa ser achada sem procurar.
        if (on)
        {
            var face = new StackPanel { Orientation = Orientation.Horizontal };
            face.Children.Add(icon.Vc());
            face.Children.Add(K.Lbl("Concluir", 11.5, K.Accent, true).M(6, 0, 0, 0));
            _edit.Content = face;
        }
        else _edit.Content = icon;
        _edit.Width = on ? double.NaN : 26;
        _edit.Padding = on ? new Thickness(10, 0, 12, 0) : new Thickness(0);
        _edit.Background = on ? K.AccentSoft : Brushes.Transparent;
        string name = on ? "Concluir edição" : "Editar widgets do Início";
        // A dica só ensina o atalho quando ele está valendo (outro programa pode ter ficado com a combinação).
        _edit.ToolTip = Hotkeys.StateOf(Hotkeys.Toggle) == HotkeyState.Active ? $"{name} ({Settings.Current.ToggleHotkey.Replace("Space", "Espaço")})" : name;
        AutomationProperties.SetName(_edit, name);
    }

    public void SetTitle(string t) => _title.Text = t;

    /// <summary>Em larguras estreitas some só a data (o relógio e o restante do cabeçalho ficam).</summary>
    public void ShowDate(bool show) => _date.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

    public void Start()
    {
        if (_active) return;
        _active = true;
        SetEditing(_editing);        // o atalho citado na dica pode ter mudado com a página fechada
        Tick();
        _t.Tick += OnTick; _t.Start();
        _onSettings = _ => { SyncPin(); SyncBattery(false); };
        Settings.ChangedKind += _onSettings;
        Svc.Battery.Changed += OnBattery;
        SyncPin();
        SyncBattery(false);
        if (_battery.IsVisible && Settings.Current.Animate) _level.Fill();
    }

    public void Stop()
    {
        if (!_active) return;
        _active = false;
        _t.Stop(); _t.Tick -= OnTick;
        _level.Settle();
        Svc.Battery.Changed -= OnBattery;
        if (_onSettings != null) { Settings.ChangedKind -= _onSettings; _onSettings = null; }
    }

    internal static TimeSpan NextMinuteDelay(DateTime now) =>
        TimeSpan.FromMinutes(1) - TimeSpan.FromTicks(now.Ticks % TimeSpan.TicksPerMinute) + TimeSpan.FromMilliseconds(20);

    void OnTick(object? s, EventArgs e) => Tick();

    void Tick()
    {
        var now = DateTime.Now;
        _t.Interval = NextMinuteDelay(now);
        _clock.Text = now.ToString("HH:mm", CultureInfo.InvariantCulture);
        var s = now.ToString("ddd dd MMM yyyy", AyaKit.Pt).Replace(".", "");
        _date.Text = s.Length > 0 ? char.ToUpper(s[0], AyaKit.Pt) + s[1..] : s;
    }

    void OnBattery() => SyncBattery(true);
    internal static bool ShowsBattery(bool hasBattery, bool wanted) => hasBattery && wanted;
    // K.Green é apelido do acento: o verde vem do mesmo medidor usado em Dispositivos.
    static readonly Brush Charge = Frozen(BatteryRing.LevelColor(1));
    static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    internal static Brush BatteryInk(int percent, bool charging) => charging ? Charge : percent <= 20 ? K.Red : K.Accent;

    static readonly Brush ChargeTrack = AyaKit.Soft(Charge, 0x33), LowTrack = AyaKit.Soft(K.Red, 0x33);

    /// <summary>Verde carregando, vermelho no fim da carga, o acento no resto. Sem bateria (ou desligado) a cápsula some.</summary>
    void SyncBattery(bool animate)
    {
        var b = Svc.Battery;
        bool show = ShowsBattery(b.HasBattery, Settings.Current.ShowBattery);
        _battery.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;
        var ink = BatteryInk(b.Percent, b.Charging);
        var track = ReferenceEquals(ink, Charge) ? ChargeTrack : ReferenceEquals(ink, K.Red) ? LowTrack : K.AccentTint(0x33);
        _level.Set(b.Percent, b.Charging, ink, track, animate && Settings.Current.Animate);
        string text = $"Bateria: {b.Percent}%" + (b.Charging ? " · carregando" : "");
        _battery.ToolTip = text;
        AutomationProperties.SetName(_battery, text);
    }

    void SyncPin()
    {
        bool on = Settings.Current.PinIsland;
        _pin.Content = Ico.Make("pin", 14, on ? K.Accent : K.Faint, 1.8);
        _pin.ToolTip = on ? "Soltar ilha (voltar a recolher sozinha)" : "Fixar ilha aberta";
        AutomationProperties.SetName(_pin, on ? "Soltar ilha" : "Fixar ilha aberta");
    }
}

/// <summary>Abas com sublinhado (Timer/Pomodoro/Cronômetro, Notas/Tarefas/…): a ativa fica branca com traço colorido.</summary>
public sealed class AyaTabs : StackPanel
{
    readonly List<(Border Host, TextBlock Text, Border Line)> _items = new();
    readonly Brush _accent;
    public event Action<int>? Picked;
    public int Selected { get; private set; } = -1;

    public AyaTabs(IEnumerable<string> labels, Brush? accent = null)
    {
        Orientation = Orientation.Horizontal;
        _accent = accent ?? K.Accent;
        int i = 0;
        foreach (var label in labels)
        {
            var text = K.T(label, 12.5, K.Dim, true);
            var line = new Border { Height = 2, CornerRadius = new CornerRadius(1), Background = Brushes.Transparent, Margin = new Thickness(0, 4, 0, 0) };
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(text);
            sp.Children.Add(line);
            var host = new Border { Padding = new Thickness(10, 2, 10, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = sp };
            int idx = i++;
            host.MouseLeftButtonUp += (_, e) => { e.Handled = true; Pick(idx); };
            host.MouseEnter += (_, _) => { if (idx != Selected) text.Foreground = K.Fg; };
            host.MouseLeave += (_, _) => { if (idx != Selected) text.Foreground = K.Dim; };
            host.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { e.Handled = true; Pick(idx); } };
            FK.Focusable(host, label);
            _items.Add((host, text, line));
            Children.Add(host);
        }
    }

    public void Select(int i, bool notify = false)
    {
        if (i < 0 || i >= _items.Count) return;
        Selected = i;
        for (int k = 0; k < _items.Count; k++)
        {
            bool on = k == i;
            _items[k].Text.Foreground = on ? K.Fg : K.Dim;
            _items[k].Line.Background = on ? _accent : Brushes.Transparent;
        }
        if (notify) Picked?.Invoke(i);
    }

    void Pick(int i) { if (i == Selected) return; Select(i, true); }
}

/// <summary>Anel de progresso sem texto (Água, Tarefas): trilho K.Track e arco no acento da página.</summary>
public sealed class RingArc : FrameworkElement
{
    /// <summary>Valor animável (0..1) para o preenchimento do anel acompanhar a mola em vez de saltar.</summary>
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(RingArc),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, Math.Clamp(value, 0, 1)); }
    public Brush Stroke { get; set; } = K.Accent;
    public double Thickness { get; set; } = 8;

    protected override void OnRender(DrawingContext dc)
    {
        double s = Math.Min(ActualWidth, ActualHeight), r = s / 2 - Thickness / 2;
        if (r <= 0) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(null, new Pen(K.Track, Thickness), c, r, r);
        double v = Math.Clamp(Value, 0, 1);
        if (v <= 0.001) return;
        var pen = new Pen(Stroke, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        double ang = v * 359.9 - 90;
        var start = new Point(c.X, c.Y - r);
        var end = new Point(c.X + r * Math.Cos(ang * Math.PI / 180), c.Y + r * Math.Sin(ang * Math.PI / 180));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(start, false, false);
            ctx.ArcTo(end, new Size(r, r), 0, v > 0.5, SweepDirection.Clockwise, true, false);
        }
        dc.DrawGeometry(null, pen, g);
    }
}
