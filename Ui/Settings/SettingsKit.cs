using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;

namespace TzOrbity;

/// <summary>Medidas, estilos e peças pequenas da janela de Ajustes.</summary>
static class SettingsUi
{
    public const double CardRadius = 18, RowPadX = 18, RowPadY = 8, ControlGap = 16, MinTextWidth = 220;
    /// <summary>Com um jogo em tela cheia o relógio das animações para: nada pode ficar esperando a mola para aparecer.</summary>
    public static bool Animate => Settings.Current.Animate && !MotionHost.Paused;
    public static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    const string Ns = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";

    // Próprio dos Ajustes: o desligado troca a cor do rótulo (em código) em vez de apagar o texto por opacidade.
    public static readonly Style ButtonStyle = (Style)XamlReader.Parse($$"""
<Style {{Ns}} TargetType="Button">
  <Setter Property="Cursor" Value="Hand"/>
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="Button">
        <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="{TemplateBinding Tag}">
          <Grid>
            <Border x:Name="feedback" IsHitTestVisible="False" CornerRadius="{TemplateBinding Tag}" Background="#1AFFFFFF" Opacity="0"/>
            <ContentPresenter Margin="{TemplateBinding Padding}" HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center"/>
          </Grid>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="feedback" Property="Opacity" Value="0.6"/></Trigger>
          <Trigger Property="IsPressed" Value="True"><Setter TargetName="feedback" Property="Opacity" Value="1"/></Trigger>
          <Trigger Property="IsEnabled" Value="False"><Setter TargetName="feedback" Property="Opacity" Value="0"/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
""");

    public static readonly ControlTemplate RadioTemplate = (ControlTemplate)XamlReader.Parse(
        $"<ControlTemplate {Ns} TargetType=\"RadioButton\"><ContentPresenter/></ControlTemplate>");

    public static readonly ControlTemplate ToggleTemplate = (ControlTemplate)XamlReader.Parse(
        $"<ControlTemplate {Ns} TargetType=\"ToggleButton\"><ContentPresenter/></ControlTemplate>");

    static readonly Style ValueStyle = (Style)XamlReader.Parse($$"""
<Style {{Ns}} TargetType="TextBox">
  <Setter Property="Background" Value="Transparent"/>
  <Setter Property="CaretBrush" Value="White"/>
  <Setter Property="SelectionBrush" Value="#55FFFFFF"/>
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="TextBox">
        <ScrollViewer x:Name="PART_ContentHost" VerticalAlignment="Center" Focusable="False" VerticalScrollBarVisibility="Hidden" HorizontalScrollBarVisibility="Hidden"/>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
""");

    public static Button MakeButton(string text, Action click, bool danger = false)
    {
        var fg = danger ? K.Red : K.Fg;
        var label = K.Lbl(text, 13.6, fg, true);
        // A tinta da Inter cai 2 px acima do centro da caixa de 32; a margem a devolve ao meio.
        label.Margin = new Thickness(0, 3.2, 0, 0);
        var b = new Button
        {
            Style = ButtonStyle, Height = 32, Padding = new Thickness(14, 0, 14, 0), Tag = new CornerRadius(16),
            Background = K.Raised, BorderBrush = K.StrokeHi, BorderThickness = new Thickness(1), Content = label,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        FK.Accessible(b, text);
        Interaction.Press(b);
        b.IsEnabledChanged += (_, _) => label.Foreground = b.IsEnabled ? fg : K.Muted;
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Troca o texto de um botão de <see cref="MakeButton"/>, também para o leitor de tela.</summary>
    public static void SetLabel(Button button, string text)
    {
        if (button.Content is TextBlock label) label.Text = text;
        AutomationProperties.SetName(button, text);
    }

    public static TextBox ValueBox(string name)
    {
        var t = new TextBox
        {
            Style = ValueStyle, FontFamily = K.FontSemi, FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = K.Fg,
            TextAlignment = TextAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 10
        };
        AutomationProperties.SetName(t, name);
        t.IsEnabledChanged += (_, _) => t.Foreground = t.IsEnabled ? K.Fg : K.Muted;
        return t;
    }

    public static Border Pill(UIElement child, double width) => new()
    {
        Width = width, Height = 28, CornerRadius = new CornerRadius(14), Background = K.Raised,
        BorderBrush = K.StrokeHi, BorderThickness = new Thickness(1), Child = child
    };

    public static TextBlock Wrapped(string text, double size, Brush fg, bool bold = false)
    {
        var t = K.T(text, size, fg, bold);
        t.TextWrapping = TextWrapping.Wrap;
        t.TextTrimming = TextTrimming.None;
        return t;
    }

    public static Border IconBadge(string icon)
    {
        var ico = Ico.Make(icon, 16, K.Fg, 1.8);
        ico.HorizontalAlignment = HorizontalAlignment.Center;
        ico.VerticalAlignment = VerticalAlignment.Center;
        return new Border
        {
            Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = K.Raised,
            Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Child = ico
        };
    }

    public static StackPanel KeyCaps(string combo)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var part in combo.Split('+', StringSplitOptions.RemoveEmptyEntries))
            row.Children.Add(new Border
            {
                Height = 24, MinWidth = 26, CornerRadius = new CornerRadius(6), Background = K.Raised,
                BorderBrush = K.StrokeHi, BorderThickness = new Thickness(1), Padding = new Thickness(7, 0, 7, 0),
                Margin = new Thickness(row.Children.Count == 0 ? 0 : 4, 0, 0, 0), Child = K.Lbl(part.Trim(), 12, K.Fg, true)
            });
        return row;
    }
}

/// <summary>Texto à esquerda, controle na coluna da direita; se não couber, o controle desce (sem cortar).</summary>
sealed class RowPanel : Panel
{
    bool _stacked;

    protected override Size MeasureOverride(Size c)
    {
        double w = double.IsInfinity(c.Width) ? 600 : c.Width, inf = double.PositiveInfinity;
        if (InternalChildren.Count == 0) return new Size(w, 0);
        var text = InternalChildren[0];
        if (InternalChildren.Count == 1) { text.Measure(new Size(w, inf)); return new Size(w, text.DesiredSize.Height); }
        var control = InternalChildren[1];
        control.Measure(new Size(inf, inf));
        double cw = control.DesiredSize.Width;
        _stacked = w - cw - SettingsUi.ControlGap < SettingsUi.MinTextWidth;
        if (_stacked)
        {
            text.Measure(new Size(w, inf));
            control.Measure(new Size(w, inf));
            return new Size(w, text.DesiredSize.Height + 8 + control.DesiredSize.Height);
        }
        text.Measure(new Size(Math.Max(0, w - cw - SettingsUi.ControlGap), inf));
        return new Size(w, Math.Max(text.DesiredSize.Height, control.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size s)
    {
        if (InternalChildren.Count == 0) return s;
        var text = InternalChildren[0];
        if (InternalChildren.Count == 1) { text.Arrange(new Rect(s)); return s; }
        var control = InternalChildren[1];
        double cw = Math.Min(control.DesiredSize.Width, s.Width), ch = control.DesiredSize.Height, th = text.DesiredSize.Height;
        if (_stacked)
        {
            text.Arrange(new Rect(0, 0, s.Width, th));
            control.Arrange(new Rect(s.Width - cw, th + 8, cw, ch));
        }
        else
        {
            text.Arrange(new Rect(0, Math.Max(0, (s.Height - th) / 2), Math.Max(0, s.Width - cw - SettingsUi.ControlGap), th));
            control.Arrange(new Rect(s.Width - cw, Math.Max(0, (s.Height - ch) / 2), cw, ch));
        }
        return s;
    }
}

/// <summary>A linha única dos Ajustes.</summary>
sealed class SettingsRow : Grid
{
    public SettingEntry Entry { get; }
    public readonly Border Divider = new()
    {
        Height = 1, Background = K.Stroke, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
        Margin = new Thickness(SettingsUi.RowPadX, 0, SettingsUi.RowPadX, 0)
    };
    readonly Border _hover = new() { CornerRadius = new CornerRadius(12), Margin = new Thickness(4, 3, 4, 3), IsHitTestVisible = false };
    readonly Border _flash = new()
    {
        CornerRadius = new CornerRadius(12), Margin = new Thickness(4, 3, 4, 3), Background = K.AccentTint(0x33),
        IsHitTestVisible = false, Visibility = Visibility.Collapsed
    };
    readonly StackPanel _stack = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock? _title, _help;
    readonly FrameworkElement? _control;
    Brush _helpTone = K.Label;
    bool _active = true, _armed;

    /// <summary>Clicar no texto aciona (linhas de interruptor).</summary>
    public Action? Activate;
    /// <summary>Aparência de desligado do controle que não muda sozinho.</summary>
    public Action<bool>? Dim;

    public SettingsRow(SettingEntry entry, string title, string help, FrameworkElement? control, FrameworkElement? icon)
    {
        Entry = entry;
        _control = control;
        Background = K.Clear;
        Children.Add(_hover);
        Children.Add(_flash);
        Children.Add(Divider);
        Children.Add(_stack);

        if (title.Length == 0) return;
        MinHeight = help.Length > 0 ? 52 : 46;
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _title = SettingsUi.Wrapped(title, K.LabelSize, K.Fg);
        _help = SettingsUi.Wrapped(help, 12, K.Label);
        _help.Margin = new Thickness(0, 2, 0, 0);
        _help.Visibility = help.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        texts.Children.Add(_title);
        texts.Children.Add(_help);
        FrameworkElement left = texts;
        if (icon != null)
        {
            var g = K.Cols("auto", "*");
            g.Children.Add(icon);
            g.Children.Add(texts.At(col: 1));
            left = g;
        }
        var panel = new RowPanel { Margin = new Thickness(SettingsUi.RowPadX, SettingsUi.RowPadY, SettingsUi.RowPadX, SettingsUi.RowPadY) };
        panel.Children.Add(left);
        if (control != null) panel.Children.Add(control);
        _stack.Children.Add(panel);

        MouseEnter += (_, _) => _hover.Background = Activate != null && _active ? K.Stroke : null;
        MouseLeave += (_, _) => { _hover.Background = null; _armed = false; };
        // O interruptor marca o "apertou" como tratado: o clique nele não chega aqui e não alterna duas vezes.
        MouseLeftButtonDown += (_, _) => _armed = Activate != null;
        MouseLeftButtonUp += (_, e) =>
        {
            if (!_armed || !_active) return;
            _armed = false;
            e.Handled = true;
            Activate?.Invoke();
        };
    }

    /// <summary>Conteúdo de largura inteira abaixo do cabeçalho (ou a linha toda, quando não há título).</summary>
    public void Below(FrameworkElement el)
    {
        var m = el.Margin;
        el.Margin = new Thickness(SettingsUi.RowPadX, m.Top + (_stack.Children.Count == 0 ? 10 : 0), SettingsUi.RowPadX, m.Bottom + 10);
        _stack.Children.Add(el);
    }

    public void SetHelp(string text, Brush? tone = null)
    {
        if (_help == null) return;
        _helpTone = tone ?? K.Label;
        _help.Text = text;
        _help.Foreground = _active ? _helpTone : K.Muted;
        _help.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public void SetActive(bool on)
    {
        if (on == _active) return;
        _active = on;
        if (_title != null) _title.Foreground = on ? K.Fg : K.Muted;
        if (_help != null) _help.Foreground = on ? _helpTone : K.Muted;
        if (_control != null) _control.IsEnabled = on;
        Dim?.Invoke(on);
        if (!on) _hover.Background = null;
    }

    /// <summary>Pisca o fundo (linha achada pela busca). Sem animação, o realce fica até o mouse passar.</summary>
    public void Flash(bool animate)
    {
        // O Jump encerra a piscada anterior, que esconde o fundo: a visibilidade vem depois.
        MotionEngine.Jump(_flash, OpacityProperty, 1);
        _flash.Visibility = Visibility.Visible;
        if (animate)
        {
            MotionEngine.To(_flash, OpacityProperty, 0, Tz.Springs.Settle, 0.7, () => _flash.Visibility = Visibility.Collapsed);
            return;
        }
        void Clear(object sender, MouseEventArgs e) { _flash.Visibility = Visibility.Collapsed; MouseMove -= Clear; }
        MouseMove += Clear;
    }

    public void FocusControl()
    {
        if (_control == null) return;
        if (_control.Focusable && _control.IsEnabled) _control.Focus();
        else _control.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }
}

/// <summary>Título pequeno fora do cartão e o cartão com as linhas.</summary>
sealed class SettingsSection
{
    public string Title { get; }
    public StackPanel View { get; } = new() { Margin = new Thickness(0, 0, 0, 20) };
    readonly StackPanel _body = new();

    public SettingsSection(string title)
    {
        Title = title;
        var head = K.T(title, K.TitleSize, K.Fg, true);
        head.Margin = new Thickness(4, 0, 0, 8);
        AutomationProperties.SetHeadingLevel(head, AutomationHeadingLevel.Level2);
        View.Children.Add(head);
        View.Children.Add(new Border
        {
            Background = K.Card, BorderBrush = K.CardStroke, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(SettingsUi.CardRadius), Child = _body, SnapsToDevicePixels = true
        });
    }

    public void Add(SettingsRow row) => _body.Children.Add(row);

    /// <summary>Aviso de resultado da própria seção; some quando vazio.</summary>
    public Action<string> Status()
    {
        var t = SettingsUi.Wrapped("", 12, K.Label);
        t.Margin = new Thickness(SettingsUi.RowPadX, 0, SettingsUi.RowPadX, 12);
        t.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(t, AutomationLiveSetting.Polite);
        _body.Children.Add(t);
        return text =>
        {
            t.Text = text;
            t.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        };
    }

    /// <summary>A primeira linha visível não leva separador.</summary>
    public void Dividers()
    {
        bool first = true;
        foreach (UIElement child in _body.Children)
        {
            if (child is not SettingsRow row || row.Visibility != Visibility.Visible) continue;
            row.Divider.Visibility = first ? Visibility.Collapsed : Visibility.Visible;
            first = false;
        }
    }
}

/// <summary>Grupo de opções (RadioButton): teclado, leitor de tela e estado escolhido vêm de graça.</summary>
sealed class ChoiceGroup<T> where T : notnull
{
    readonly List<(RadioButton Button, T Value, Action<bool, bool, bool> Paint)> _options = new();
    bool _syncing;
    public Panel Panel { get; }
    public event Action<T>? Picked;
    /// <summary>Disparado quando a opção marcada muda (o destaque deslizante acompanha).</summary>
    public event Action? Moved;

    public ChoiceGroup(Panel panel) => Panel = panel;

    /// <param name="paint">(escolhida, mouse em cima, habilitada)</param>
    public void Add(T value, string name, FrameworkElement content, Action<bool, bool, bool> paint)
    {
        var b = new RadioButton
        {
            Template = SettingsUi.RadioTemplate, Content = content, FocusVisualStyle = K.Ring,
            Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(b, name);
        void Paint() => paint(b.IsChecked == true, b.IsMouseOver, b.IsEnabled);
        b.Checked += (_, _) =>
        {
            Paint();
            SyncTabStops();
            Moved?.Invoke();
            if (!_syncing) Picked?.Invoke(value);
        };
        b.Unchecked += (_, _) => Paint();
        b.MouseEnter += (_, _) => Paint();
        b.MouseLeave += (_, _) => Paint();
        b.IsEnabledChanged += (_, _) => Paint();
        b.PreviewKeyDown += OnKey;
        Interaction.Press(b, 0.96);
        _options.Add((b, value, paint));
        Panel.Children.Add(b);
        Paint();
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        int i = _options.FindIndex(o => ReferenceEquals(o.Button, sender));
        int to = e.Key switch
        {
            Key.Left or Key.Up => i - 1,
            Key.Right or Key.Down => i + 1,
            Key.Home => 0,
            Key.End => _options.Count - 1,
            Key.Enter => i,
            _ => int.MinValue
        };
        if (to == int.MinValue) return;
        e.Handled = true;
        var target = _options[Math.Clamp(to, 0, _options.Count - 1)].Button;
        target.IsChecked = true;
        target.Focus();
    }

    // Tab entra no grupo pela opção escolhida; as setas andam dentro dele.
    void SyncTabStops()
    {
        bool any = _options.Any(o => o.Button.IsChecked == true);
        for (int i = 0; i < _options.Count; i++)
            KeyboardNavigation.SetIsTabStop(_options[i].Button, any ? _options[i].Button.IsChecked == true : i == 0);
    }

    public void Set(T value)
    {
        _syncing = true;
        foreach (var o in _options)
            if (EqualityComparer<T>.Default.Equals(o.Value, value)) o.Button.IsChecked = true;
        _syncing = false;
        SyncTabStops();
    }

    public FrameworkElement? Checked
    {
        get
        {
            foreach (var o in _options)
                if (o.Button.IsChecked == true) return o.Button;
            return null;
        }
    }

    /// <summary>--hover no harness: realça a primeira opção não escolhida.</summary>
    public void HoverForShot()
    {
        foreach (var o in _options)
            if (o.Button.IsChecked != true) { o.Paint(false, true, true); return; }
    }
}

/// <summary>Destaque do segmentado: desenhado, para deslizar e esticar sem passo de layout.</summary>
sealed class SlidingPill : FrameworkElement
{
    public static readonly DependencyProperty PillXProperty = DependencyProperty.Register("PillX", typeof(double), typeof(SlidingPill),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty PillWProperty = DependencyProperty.Register("PillW", typeof(double), typeof(SlidingPill),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    static readonly Pen OnPen = new(K.AccentTint(0x8C), 1);

    public SlidingPill()
    {
        IsHitTestVisible = false;
        IsEnabledChanged += (_, _) => InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double x = (double)GetValue(PillXProperty), w = (double)GetValue(PillWProperty), h = ActualHeight;
        if (w <= 1 || h <= 1) return;
        double r = (h - 1) / 2;
        dc.DrawRoundedRectangle(IsEnabled ? K.AccentTint(0x1F) : K.Stroke, IsEnabled ? OnPen : null,
            new Rect(x + .5, .5, w - 1, h - 1), r, r);
    }
}

/// <summary>Trilho único com as opções e o destaque que desliza por mola até a escolhida.</summary>
sealed class SegmentedControl<T> : Border where T : notnull
{
    readonly SlidingPill _pill = new();
    readonly StackPanel _row = new() { Orientation = Orientation.Horizontal };
    public ChoiceGroup<T> Group { get; }
    bool _placed;

    public SegmentedControl(IEnumerable<(string, T)> items, string name)
    {
        Background = K.Bg; BorderBrush = K.Stroke; BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(17); Padding = new Thickness(2); Height = 34;
        VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(this, name);
        Group = new ChoiceGroup<T>(_row);
        foreach (var (text, value) in items)
        {
            var label = K.Lbl(text, 12, K.Dim, true);
            var item = new Border { Height = 28, Padding = new Thickness(13, 0, 13, 0), Background = K.Clear, Child = label };
            Group.Add(value, name + ": " + text, item,
                (on, hover, enabled) => label.Foreground = !enabled ? K.Muted : on ? K.Accent : hover ? K.Fg : K.Dim);
        }
        var grid = new Grid();
        grid.Children.Add(_pill);
        grid.Children.Add(_row);
        Child = grid;
        Group.Moved += () => Place(_placed && IsLoaded && SettingsUi.Animate);
        _row.SizeChanged += (_, _) => Place(false);
    }

    void Place(bool animate)
    {
        if (Group.Checked is not { } item || item.ActualWidth <= 0) return;
        // Posição de layout: a escala do "pressionar" não entra na conta.
        double x = VisualTreeHelper.GetOffset(item).X, w = item.ActualWidth;
        if (animate)
        {
            MotionEngine.To(_pill, SlidingPill.PillXProperty, x, Tz.Springs.Lens);
            MotionEngine.To(_pill, SlidingPill.PillWProperty, w, Tz.Springs.Lens);
        }
        else
        {
            MotionEngine.Jump(_pill, SlidingPill.PillXProperty, x);
            MotionEngine.Jump(_pill, SlidingPill.PillWProperty, w);
        }
        _placed = true;
    }
}

/// <summary>Campo de atalho: clicar (ou Enter) e apertar a combinação. Backspace/Delete limpa, Esc cancela.</summary>
sealed class HotkeyButton : Button
{
    readonly string _name;
    string _value = "";
    public bool Capturing { get; private set; }
    /// <summary>Texto novo: quem assina grava e aplica na hora, antes de o registro global voltar.</summary>
    public event Action<string>? Captured;
    /// <summary>Fim da gravação (ou limpeza), já com os atalhos registrados de novo.</summary>
    public event Action? Ended;

    public HotkeyButton(string name)
    {
        _name = name;
        Style = SettingsUi.ButtonStyle; Height = 34; Width = 200; Padding = new Thickness(10, 0, 10, 0);
        Tag = new CornerRadius(10); Background = K.Bg; BorderBrush = K.StrokeHi; BorderThickness = new Thickness(1);
        HorizontalContentAlignment = HorizontalAlignment.Center;
        ToolTip = "Clique e aperte a combinação. Backspace limpa, Esc cancela.";
        FK.Accessible(this, name);
        Click += (_, _) => Begin();
        LostKeyboardFocus += (_, _) => Cancel();
        Unloaded += (_, _) => Cancel();
        PreviewKeyDown += OnCaptureKey;
    }

    public void SetValue(string value)
    {
        _value = value ?? "";
        if (!Capturing) Paint();
    }

    void Paint()
    {
        BorderBrush = K.StrokeHi;
        if (_value.Length == 0) Content = K.Lbl("Nenhum", 12, K.Label, true);
        else Content = SettingsUi.KeyCaps(_value);
        System.Windows.Automation.AutomationProperties.SetName(this, _name + ": " + (_value.Length == 0 ? "nenhum" : _value));
    }

    void Show(string text, Brush tone)
    {
        BorderBrush = K.Accent;
        Content = K.Lbl(text, 12, tone, true);
        System.Windows.Automation.AutomationProperties.SetName(this, _name + ": " + text);
    }

    void Begin()
    {
        if (Capturing) return;
        Focus();
        Capturing = true;
        // Sem isto o Windows entrega a combinação atual à ilha em vez de entregar ao campo.
        Hotkeys.Record(true);
        Show("Aperte as teclas…", K.Accent);
    }

    public void Cancel()
    {
        if (!Capturing) return;
        Capturing = false;
        Hotkeys.Record(false);
        Paint();
        Ended?.Invoke();
    }

    void Finish(string value)
    {
        bool recording = Capturing;
        Capturing = false;
        _value = value;
        Captured?.Invoke(value);
        if (recording) Hotkeys.Record(false);
        Paint();
        Ended?.Invoke();
    }

    void OnCaptureKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
        var mods = Keyboard.Modifiers;
        // O WPF não conta a tecla Windows como modificador.
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) mods |= ModifierKeys.Windows;
        if (!Capturing)
        {
            if (mods == ModifierKeys.None && key is Key.Back or Key.Delete) { e.Handled = true; Finish(""); }
            return;
        }
        // Tab sem modificador sai do campo: o teclado não fica preso aqui.
        if (key == Key.Tab && mods is ModifierKeys.None or ModifierKeys.Shift) { Cancel(); return; }
        if (key == Key.F4 && mods == ModifierKeys.Alt) { Cancel(); return; }   // fecha a janela, como sempre
        e.Handled = true;
        if (e.IsRepeat) return;
        if (mods == ModifierKeys.None)
        {
            if (key == Key.Escape) { Cancel(); return; }
            if (key is Key.Back or Key.Delete) { Finish(""); return; }
        }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        string combo = Hotkeys.Format(mods, key);
        if (combo.Length > 0) Finish(combo);
        else Show(Hotkeys.IsReserved(mods, key) ? "Reservada, tente outra" : "Use Ctrl, Alt ou Win", K.Orange);
    }
}
