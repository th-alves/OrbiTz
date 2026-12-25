using System.Windows.Automation;
using Shapes = System.Windows.Shapes;

namespace TzOrbity;

/// <summary>
/// A primeira abertura, no lugar dos widgets do Início: como a ilha abre, quais seções ficam, como falar com o Orb e, por
/// fim, a pergunta sobre a internet (<see cref="OnlineAsk"/>), que é a única resposta obrigatória. Dá para rever em
/// Configurações, Geral; nesse caso a pergunta não volta.
/// </summary>
public sealed class Welcome : Grid
{
    /// <summary>A pessoa pediu para rever, mesmo já tendo respondido.</summary>
    internal static bool Replay { get; private set; }
    internal static bool Pending => Settings.OnlinePending || Replay;
    /// <summary>Passo em que começa; as ferramentas fotografam cada um (--welcome N).</summary>
    internal static int First;

    internal static void Again() { Replay = true; First = 0; }

    readonly Grid _stage = new();
    readonly Action _done;
    readonly List<string> _steps = new();
    int _at = -1;
    OrbSphere? _orb;

    internal string Step => _steps[_at];

    /// <param name="done">Rever acabou (na primeira vez, quem encerra é a resposta sobre a internet).</param>
    public Welcome(Action done)
    {
        _done = done;
        Margin = new Thickness(8, 2, 8, 2);
        Children.Add(_stage);
        Plan();
        IsVisibleChanged += (_, _) => { if (IsVisible) _orb?.Greet(); else _orb?.Rest(); };
        Go(Math.Clamp(First, 0, _steps.Count - 1));
    }

    // O passo do Orb some se a pessoa desligou a seção dele no passo anterior.
    void Plan()
    {
        _steps.Clear();
        _steps.Add("abrir");
        _steps.Add("secoes");
        if (Settings.Current.IsOn("orb")) _steps.Add("orb");
        if (Settings.OnlinePending) _steps.Add("internet");
    }

    internal void Next()
    {
        Plan();
        if (_at + 1 < _steps.Count) { Go(_at + 1); return; }
        Replay = false;
        _done();
    }

    internal void Back() { if (_at > 0) Go(_at - 1); }

    /// <summary>Pular leva direto à pergunta, que precisa de resposta; ao rever, encerra.</summary>
    internal void Skip()
    {
        Plan();
        if (Settings.OnlinePending) { Go(_steps.Count - 1); return; }
        Replay = false;
        _done();
    }

    void Go(int step)
    {
        _at = step;
        _orb?.Rest();
        _orb = null;
        _stage.Children.Clear();
        if (Step == "internet")
        {
            var ask = new OnlineAsk { Margin = new Thickness(0, 2, 0, 2) };
            _stage.Children.Add(ask);
            Enter(ask.Children.OfType<FrameworkElement>());
            return;
        }
        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var body = Step switch { "abrir" => Opening(), "secoes" => Sections(), _ => Orb() };
        page.Children.Add(body);
        page.Children.Add(Foot().At(row: 1));
        _stage.Children.Add(page);
        Enter(body is Grid { ColumnDefinitions.Count: > 0 } columns ? columns.Children.OfType<FrameworkElement>() : new[] { body });
        if (IsVisible) _orb?.Greet();
    }

    static bool Moves => Settings.Current.Animate && !SystemMotion.Snap && IslandWindow.Instance?.RenderOnly != true;

    static void Enter(IEnumerable<FrameworkElement> parts)
    {
        if (Moves) Motion.RevealAll(parts, 0, Tz.Delays.Stagger, 10, 0.985);
    }

    static TextBlock Wrap(string text, double size, Brush ink)
    {
        var t = K.T(text, size, ink);
        t.TextWrapping = TextWrapping.Wrap;
        t.TextTrimming = TextTrimming.None;
        t.LineHeight = Math.Ceiling(size * 1.45);
        return t;
    }

    static TextBlock Head(string text)
    {
        var t = K.T(text, 16, K.Fg, true);
        AutomationProperties.SetLiveSetting(t, AutomationLiveSetting.Polite);
        return t;
    }

    // ---------------- Os passos ----------------

    static FrameworkElement Opening()
    {
        var g = K.Cols("auto", "*");
        g.Children.Add(new IslandDemo { VerticalAlignment = VerticalAlignment.Center });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 0, 0) };
        words.Children.Add(Head("Esta é a sua ilha"));
        words.Children.Add(Wrap(Settings.Current.ExpandOnHover
            ? "Passe o mouse no topo da tela para abrir. Tire o mouse e ela se recolhe."
            : "Clique nela, no topo da tela, para abrir. Tire o mouse e ela se recolhe.", 12.5, K.Dim).M(0, 4, 0, 0));
        if (Settings.Current.CollapsedGestures)
            words.Children.Add(Wrap("Com ela fechada, a roda do mouse muda o volume.", 12.5, K.Dim).M(0, 3, 0, 0));
        g.Children.Add(words.At(col: 1));
        return g;
    }

    FrameworkElement Sections()
    {
        var all = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var top = K.Cols("auto", "*");
        top.Children.Add(Head("O que você quer na ilha?"));
        top.Children.Add(K.T("Tire da barra ao lado o que não for usar. Dá para mudar depois.", 12, K.Dim).M(12, 1, 0, 0).At(col: 1));
        all.Children.Add(top);
        var chips = new WrapPanel { Margin = new Thickness(-3, 6, -3, 0) };
        foreach (string id in Modules.Order().Where(id => id != "home")) chips.Children.Add(Chip(id));
        all.Children.Add(chips);
        // Numa ilha menor os chips passariam para uma terceira linha: encolhem juntos até caber.
        var room = new Grid();
        room.Children.Add(all);
        room.SizeChanged += (_, e) =>
        {
            double scale = 1;
            for (; scale > .7; scale -= .04)
            {
                all.LayoutTransform = scale < 1 ? new ScaleTransform(scale, scale) : Transform.Identity;
                all.Measure(new Size(e.NewSize.Width, double.PositiveInfinity));
                if (all.DesiredSize.Height <= e.NewSize.Height + .5) break;
            }
        };
        return room;
    }

    static System.Windows.Controls.Primitives.ToggleButton Chip(string id)
    {
        string title = Modules.Title(id);
        var face = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var skin = new Border { Height = 28, CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 0, 12, 0), BorderThickness = new Thickness(1), Child = face };
        var chip = new System.Windows.Controls.Primitives.ToggleButton
        {
            IsChecked = Settings.Current.IsOn(id), Margin = new Thickness(3), Cursor = Cursors.Hand, Content = skin, Tag = id,
            Template = Bare, FocusVisualStyle = K.Ring
        };
        AutomationProperties.SetName(chip, title);
        void Paint()
        {
            bool on = chip.IsChecked == true;
            var ink = on ? K.Fg : K.Faint;
            face.Children.Clear();
            face.Children.Add((id == "ai" ? Ico.Make("sparkle", 13, on ? K.Accent : ink, 1.8) : Ico.Module(id, 13, on ? K.Accent : ink, 1.8)).Vc());
            face.Children.Add(K.Lbl(title, 11.5, ink).M(7, 0, 0, 0.8));
            skin.Background = on ? K.CardStrong : Brushes.Transparent;
            skin.BorderBrush = on ? K.CardStrokeHi : K.Stroke;
        }
        Paint();
        chip.Click += (_, _) =>
        {
            Settings.Current.Modules[id] = chip.IsChecked == true;
            Paint();
            Settings.Apply(SettingsChange.Modules);
        };
        Interaction.Press(chip, 0.96);
        return chip;
    }

    // Só o desenho do chip: o botão do Windows traria a borda e o fundo dele.
    static readonly ControlTemplate Bare = MakeBare();
    static ControlTemplate MakeBare()
    {
        var template = new ControlTemplate(typeof(System.Windows.Controls.Primitives.ToggleButton)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
        template.Seal();
        return template;
    }

    FrameworkElement Orb()
    {
        var g = K.Cols("auto", "*");
        _orb = new OrbSphere { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(OrbSphere.Spill + 14, 0, OrbSphere.Spill + 14, 0) };
        _orb.Set(OrbMood.None, true);
        g.Children.Add(_orb);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Head("Peça em voz alta"));
        var how = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
        string hotkey = Settings.Current.OrbHotkey;
        if (hotkey.Length > 0)
        {
            how.Children.Add(K.T("Aperte", 12.5, K.Dim).M(0, 0, 6, 0));
            foreach (string key in hotkey.Split('+')) how.Children.Add(Key(key));
            how.Children.Add(K.T("e diga o que quer ao Orb.", 12.5, K.Dim).M(3, 0, 0, 0));
        }
        else how.Children.Add(K.T("Toque no Orb, na seção dele, e diga o que quer.", 12.5, K.Dim));
        words.Children.Add(how);
        words.Children.Add(Wrap("“Timer de dez minutos”, “diminuir o brilho”, “próxima música”. Se preferir, escreva.", 12.5, K.Dim).M(0, 6, 0, 0));
        g.Children.Add(words.At(col: 1));
        return g;
    }

    static Border Key(string name) => new()
    {
        Height = 22, MinWidth = 24, CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 0, 7, 0), Margin = new Thickness(0, 0, 4, 0),
        Background = K.CardStrong, BorderBrush = K.CardStrokeHi, BorderThickness = new Thickness(1, 1, 1, 2), Child = K.Lbl(name, 11, K.Fg)
    };

    // ---------------- Rodapé ----------------

    FrameworkElement Foot()
    {
        var foot = K.Cols("*", "auto", "auto", "auto");
        var marks = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < _steps.Count; i++)
        {
            bool here = i == _at;
            var mark = new Border { Width = here ? 18 : 6, Height = 6, CornerRadius = new CornerRadius(3), Background = here ? K.Accent : K.CardStrokeHi, Margin = new Thickness(0, 0, 5, 0) };
            if (here && Moves) { MotionEngine.Jump(mark, WidthProperty, 6); MotionEngine.To(mark, WidthProperty, 18, Tz.Springs.Lens); }
            marks.Children.Add(mark);
        }
        AutomationProperties.SetName(marks, $"Passo {_at + 1} de {_steps.Count}");
        foot.Children.Add(marks);
        if (_at > 0) foot.Children.Add(AyaKit.Circle("chevron-left", "Voltar", Back, 30, Brushes.Transparent, K.Dim).At(col: 1));
        bool last = _at == _steps.Count - 1;
        if (!last) foot.Children.Add(AyaKit.Pill("Pular", Skip, K.Dim, Brushes.Transparent, 30, 12, 14).M(4, 0, 0, 0).At(col: 2));
        foot.Children.Add(AyaKit.Pill(last ? "Concluir" : "Continuar", Next, K.Accent, null, 30, 12, 18).M(4, 0, 0, 0).At(col: 3));
        return foot;
    }
}

/// <summary>Uma tela em miniatura em que o cursor abre e larga a ilha. Só anda à vista; sem animações, fica aberta.</summary>
sealed class IslandDemo : Grid
{
    const double W = 214, H = 104, PillW = 56, PillH = 13, OpenW = 142, OpenH = 48;
    readonly Border _island;
    readonly StackPanel _inside;
    readonly TranslateTransform _hand = new(150, 74);
    readonly ScaleTransform _press = new(1, 1);
    readonly DispatcherTimer _t = new();
    int _beat;

    public IslandDemo()
    {
        (Width, Height) = (W, H);
        IsHitTestVisible = false;
        AutomationProperties.SetName(this, "");
        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(12), BorderBrush = K.CardStrokeHi, BorderThickness = new Thickness(1),
            Background = new LinearGradientBrush(Color.FromRgb(0x2B, 0x25, 0x52), Color.FromRgb(0x1B, 0x3A, 0x4A), 35)
        });
        _inside = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _inside.Children.Add(new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(6), Background = AyaKit.Soft(K.Violet, 0x90) });
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) };
        lines.Children.Add(new Border { Width = 38, Height = 5, CornerRadius = new CornerRadius(2.5), Background = K.Fg, HorizontalAlignment = HorizontalAlignment.Left });
        lines.Children.Add(new Border { Width = 26, Height = 4, CornerRadius = new CornerRadius(2), Background = K.Faint, Margin = new Thickness(0, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Left });
        _inside.Children.Add(lines);
        _inside.Children.Add(new Shapes.Ellipse { Width = 24, Height = 24, Stroke = K.Accent, StrokeThickness = 3 });
        _island = new Border { Background = Brushes.Black, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 7, 0, 0), ClipToBounds = true, Child = _inside };
        Children.Add(_island);
        var hand = new Shapes.Path
        {
            Data = Geometry.Parse("M0,0 L0,14 L3.6,10.8 L6,16 L8.6,14.8 L6.2,9.8 L10.8,9.6 Z"), Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 1,
            StrokeLineJoin = PenLineJoin.Round, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = new TransformGroup { Children = { _press, _hand } }
        };
        Children.Add(hand);
        Still(true);
        _t.Tick += (_, _) => Beat();
        IsVisibleChanged += (_, _) => Sync();
        Loaded += (_, _) => Sync();
        Unloaded += (_, _) => _t.Stop();
    }

    void Sync()
    {
        _t.Stop();
        if (!IsVisible) return;
        bool moves = Settings.Current.Animate && !SystemMotion.Snap && IslandWindow.Instance?.RenderOnly != true;
        Still(!moves);
        if (!moves) return;
        _beat = 0;
        _t.Interval = TimeSpan.FromMilliseconds(700);
        _t.Start();
    }

    void Still(bool open)
    {
        MotionEngine.Jump(_island, WidthProperty, open ? OpenW : PillW);
        MotionEngine.Jump(_island, HeightProperty, open ? OpenH : PillH);
        _island.CornerRadius = new CornerRadius(open ? 15 : PillH / 2);
        MotionEngine.Jump(_inside, OpacityProperty, open ? 1 : 0);
        MotionEngine.Jump(_hand, TranslateTransform.XProperty, open ? 112 : 150);
        MotionEngine.Jump(_hand, TranslateTransform.YProperty, open ? 38 : 74);
    }

    // Vai até a ilha, clica (ela abre), espera, sai (ela fecha), descansa.
    void Beat()
    {
        int beat = _beat++ % 5;
        if (beat == 0) Move(110, 12);
        else if (beat == 1) Press(.8);
        else if (beat == 2) { Press(1); Shape(true); }
        else if (beat == 3) Move(166, 76);
        else Shape(false);
        _t.Interval = TimeSpan.FromMilliseconds(beat switch { 0 => 650, 1 => 110, 2 => 1900, 3 => 380, _ => 1300 });
    }

    void Move(double x, double y)
    {
        MotionEngine.To(_hand, TranslateTransform.XProperty, x, Tz.Springs.Settle);
        MotionEngine.To(_hand, TranslateTransform.YProperty, y, Tz.Springs.Settle);
    }

    void Press(double scale)
    {
        MotionEngine.To(_press, ScaleTransform.ScaleXProperty, scale, Tz.Springs.Lift);
        MotionEngine.To(_press, ScaleTransform.ScaleYProperty, scale, Tz.Springs.Lift);
    }

    void Shape(bool open)
    {
        _island.CornerRadius = new CornerRadius(open ? 15 : PillH / 2);
        MotionEngine.To(_island, WidthProperty, open ? OpenW : PillW, Tz.Springs.Form);
        MotionEngine.To(_island, HeightProperty, open ? OpenH : PillH, Tz.Springs.Form);
        MotionEngine.To(_inside, OpacityProperty, open ? 1 : 0, open ? Tz.Springs.Fade : Tz.Springs.Exit, open ? .1 : 0);
    }
}
