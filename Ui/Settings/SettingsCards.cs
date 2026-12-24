using System.Windows.Automation;
using System.Windows.Markup;

namespace TzOrbity;

/// <summary>Cartões em colunas iguais, quantas couberem. A última linha se estica: não sobra buraco.</summary>
sealed class TilePanel : Panel
{
    public double MinTile { get; init; } = 200;
    public int MaxColumns { get; init; } = 3;
    const double Gap = 10;
    readonly List<double> _heights = new();

    int Columns(double width) => Math.Max(1, Math.Min(Math.Min(MaxColumns, InternalChildren.Count), (int)((width + Gap) / (MinTile + Gap))));
    double Tile(double width, int row, int columns) { int n = Math.Min(columns, InternalChildren.Count - row * columns); return (width - Gap * (n - 1)) / n; }

    protected override Size MeasureOverride(Size c)
    {
        double w = double.IsInfinity(c.Width) ? 600 : c.Width;
        _heights.Clear();
        if (InternalChildren.Count == 0) return new Size(w, 0);
        int columns = Columns(w);
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            if (i % columns == 0) _heights.Add(0);
            InternalChildren[i].Measure(new Size(Tile(w, i / columns, columns), double.PositiveInfinity));
            _heights[^1] = Math.Max(_heights[^1], InternalChildren[i].DesiredSize.Height);
        }
        return new Size(w, _heights.Sum() + Gap * (_heights.Count - 1));
    }

    protected override Size ArrangeOverride(Size s)
    {
        if (InternalChildren.Count == 0) return s;
        int columns = Columns(s.Width);
        double y = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            int row = i / columns;
            if (i > 0 && i % columns == 0) y += _heights[row - 1] + Gap;
            double w = Tile(s.Width, row, columns);
            InternalChildren[i].Arrange(new Rect(i % columns * (w + Gap), y, w, _heights[row]));
        }
        return s;
    }
}

/// <summary>
/// Os olhos do Orb fora da ilha: abrem quando a página aparece e fazem um gesto quando o mouse passa ou clica. Entre um e
/// outro não pedem quadro nenhum.
/// </summary>
sealed class OrbPortrait : FrameworkElement, IFrameSink
{
    static readonly OrbAct[] Turns = { OrbAct.Wink, OrbAct.Curious, OrbAct.Hop, OrbAct.Proud, OrbAct.Scan, OrbAct.Confused, OrbAct.Stretch };
    const double Scale = 2.3, Opening = .5;
    readonly EyeInk _ink = new(EyeBall.Front);
    OrbAct _act;
    OrbPose _pose;
    double _at, _side = 1, _born = Opening;
    int _next;

    public OrbPortrait()
    {
        Width = 210; Height = 120;
        IsHitTestVisible = false;
        Loaded += (_, _) =>
        {
            if (!SettingsUi.Animate || SystemMotion.Snap) return;
            _born = 0;
            Play(OrbAct.Perk);
        };
        Unloaded += (_, _) => { MotionHost.Detach(this); (_act, _pose, _born) = (OrbAct.None, default, Opening); };
    }

    public double MinInterval => Eco.Active ? 1 / 30d : 1 / 60d;
    internal bool Busy => _act != OrbAct.None || _born < Opening;

    public void Next()
    {
        if (_act != OrbAct.None) return;        // um gesto por vez: passar o mouse de novo não o corta
        Play(Turns[_next++ % Turns.Length]);
    }

    void Play(OrbAct act)
    {
        if (!IsLoaded || !SettingsUi.Animate || SystemMotion.Snap) return;
        (_act, _at, _side) = (act, 0, -_side);
        MotionHost.Attach(this);
    }

    public bool Step(double dt)
    {
        dt = Math.Min(dt, .1);
        _born = Math.Min(Opening, _born + dt);
        _at += dt;
        _pose = _act == OrbAct.None ? default : OrbActs.Pose(_act, _at, _side);
        if (_act != OrbAct.None && _at >= OrbActs.Length(_act)) (_act, _pose) = (OrbAct.None, default);
        InvalidateVisual();
        return Busy;
    }

    protected override void OnRender(DrawingContext dc)
    {
        // Abre passando um pouco do ponto e volta.
        double u = _born / Opening, open = u >= 1 ? 1 : 1 - Math.Exp(-6 * u) * Math.Cos(8 * u);
        dc.PushTransform(new MatrixTransform(OrbGlow.Bend(RenderSize.Width / 2 + _pose.X, RenderSize.Height / 2 + _pose.Y, _pose.Tilt, 1 + _pose.Wide, 1 + _pose.Tall)));
        _ink.Draw(dc, 0, 0, _pose.LookX, _pose.LookY, Math.Clamp(open, 0, 1.4), _pose.Happy, _pose.Squint, Scale, left: 1 + _pose.Left, right: 1 + _pose.Right);
        dc.Pop();
    }
}

/// <summary>As peças das páginas de vitrine (Novidades e "E aí, Orb").</summary>
static class SettingsCards
{
    // O dos Ajustes centra o conteúdo na vertical; num cartão ele começa em cima.
    static readonly Style TileStyle = (Style)XamlReader.Parse("""
<Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
  <Setter Property="Cursor" Value="Hand"/>
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="Button">
        <Grid>
          <ContentPresenter/>
          <Border x:Name="feedback" IsHitTestVisible="False" CornerRadius="18" Background="#0DFFFFFF" BorderBrush="#30FFFFFF" BorderThickness="1" Opacity="0"/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="feedback" Property="Opacity" Value="1"/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
""");

    /// <summary>A abertura da página: a frase grande, os botões e os olhos do Orb.</summary>
    public static FrameworkElement Hero(string kicker, string title, string text, params Button[] buttons)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(K.T(kicker, 12, K.Accent, true));
        var head = SettingsUi.Wrapped(title, 32, K.Fg, true);
        AutomationProperties.SetHeadingLevel(head, AutomationHeadingLevel.Level2);
        words.Children.Add(head.M(0, 6, 0, 0));
        words.Children.Add(SettingsUi.Wrapped(text, 14.4, K.Dim).M(0, 8, 0, 0));
        if (buttons.Length > 0)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
            foreach (var b in buttons) { b.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(b); }
            words.Children.Add(row);
        }
        var eyes = new OrbPortrait { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var inside = K.Cols("*", "auto");
        inside.Children.Add(words);
        inside.Children.Add(eyes.At(col: 1));
        var card = new Border
        {
            CornerRadius = new CornerRadius(24), BorderBrush = AyaKit.Soft(K.Accent, 0x40), BorderThickness = new Thickness(1),
            Background = Aurora(), Padding = new Thickness(24, 22, 14, 22), Child = inside
        };
        card.MouseEnter += (_, _) => eyes.Next();
        card.MouseLeftButtonUp += (_, _) => eyes.Next();
        card.SizeChanged += (_, e) => eyes.Visibility = e.NewSize.Width >= 500 ? Visibility.Visible : Visibility.Collapsed;
        return card;
    }

    /// <summary>A luz atrás dos olhos, nas cores da aura do Orb. Parada: não custa nada depois de desenhada.</summary>
    static Brush Aurora()
    {
        static Brush Glow(Color c, byte alpha, double x, double y, double rx, double ry)
        {
            var b = new RadialGradientBrush { Center = new Point(x, y), GradientOrigin = new Point(x, y), RadiusX = rx, RadiusY = ry };
            b.GradientStops.Add(new GradientStop(c with { A = alpha }, 0));
            b.GradientStops.Add(new GradientStop(c with { A = (byte)(alpha * .35) }, .5));
            b.GradientStops.Add(new GradientStop(c with { A = 0 }, 1));
            return b;
        }
        var all = new Rect(0, 0, 1, 1);
        var group = new DrawingGroup();
        void Fill(Brush b) => group.Children.Add(new GeometryDrawing(b, null, new RectangleGeometry(all)));
        Fill(K.Card);
        Fill(Glow(CometStage.Vivid(K.Accent.Color), 0x50, .84, .5, .42, .9));
        Fill(Glow(((SolidColorBrush)K.Violet).Color, 0x38, 1, 0, .5, 1));
        Fill(Glow(((SolidColorBrush)K.Sky).Color, 0x22, .6, 1.1, .5, .8));
        var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
        brush.Freeze();
        return brush;
    }

    public static Brush Ink(string name) => name switch { "sky" => K.Sky, "violet" => K.Violet, "orange" => K.Orange, "pink" => WidgetInk.Of("media"), "blue" => WidgetInk.Of("plan"), _ => K.Accent };

    /// <summary>Um cartão: ícone, título e uma frase. Com <paramref name="go"/>, o cartão inteiro é um botão e diz aonde leva.</summary>
    public static FrameworkElement Tile(string icon, Brush ink, string title, string text, string act = "", Action? go = null, params string[] said)
    {
        var body = K.Cols("*");
        body.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var top = new StackPanel();
        var drawing = Ico.Make(icon, 19, ink, 1.8);
        drawing.HorizontalAlignment = HorizontalAlignment.Center;
        drawing.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(new Border
        {
            Width = 38, Height = 38, CornerRadius = new CornerRadius(12), Background = AyaKit.Soft(ink, 0x24),
            HorizontalAlignment = HorizontalAlignment.Left, Child = drawing
        });
        top.Children.Add(SettingsUi.Wrapped(title, 14.4, K.Fg, true).M(0, 12, 0, 0));
        if (text.Length > 0) top.Children.Add(SettingsUi.Wrapped(text, 12.8, K.Dim).M(0, 4, 0, 0));
        foreach (string line in said) top.Children.Add(SettingsUi.Wrapped("“" + line + "”", 12.8, K.Dim).M(0, 5, 0, 0));
        body.Children.Add(top);
        if (go != null && act.Length > 0) body.Children.Add(K.T(act + "  ›", 12.8, ink, true).M(0, 12, 0, 0).At(row: 1));
        var card = new Border
        {
            CornerRadius = new CornerRadius(18), Background = K.Card, BorderBrush = K.CardStroke, BorderThickness = new Thickness(1),
            Padding = new Thickness(16), Child = body
        };
        if (go == null) return card;
        var button = new Button { Style = TileStyle, Content = card, FocusVisualStyle = K.Ring };
        FK.Accessible(button, act.Length > 0 ? title + ": " + act : title);
        button.ToolTip = null;
        AutomationProperties.SetHelpText(button, text);
        Interaction.Press(button, .985);
        button.Click += (_, _) => go();
        return button;
    }

    /// <summary>Uma lista curta num cartão: o título e uma frase por linha, com o ícone na frente.</summary>
    public static FrameworkElement Checklist(string title, string icon, Brush ink, IEnumerable<string> items)
    {
        var body = new StackPanel();
        body.Children.Add(K.T(title, 14.4, K.Fg, true).M(0, 0, 0, 4));
        body.Children.Add(Lines(icon, ink, items));
        return new Border
        {
            CornerRadius = new CornerRadius(18), Background = K.Card, BorderBrush = K.CardStroke, BorderThickness = new Thickness(1),
            Padding = new Thickness(18, 16, 18, 18), Child = body
        };
    }

    public static StackPanel Lines(string icon, Brush ink, IEnumerable<string> items)
    {
        var list = new StackPanel();
        foreach (string item in items)
        {
            var line = K.Cols("auto", "*");
            var mark = Ico.Make(icon, 13, ink, 2.2);
            mark.VerticalAlignment = VerticalAlignment.Top;
            line.Children.Add(mark.M(0, 3, 10, 0));
            line.Children.Add(SettingsUi.Wrapped(item, 12.8, K.Dim).At(col: 1));
            list.Children.Add(line.M(0, 8, 0, 0));
        }
        return list;
    }
}
