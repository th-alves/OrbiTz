using System.Windows.Automation;
using System.Windows.Automation.Peers;

namespace TzOrbity;

/// <summary>
/// Balão de notificação: ícone na cor de quem avisou, origem, título e texto. A entrada segue <see cref="BannerIntro"/>
/// e, depois dela, a luz do contorno encolhe até o ícone no tempo que falta para o balão sair. O desenho mora em duas
/// camadas da ilha: <see cref="Back"/> atrás do conteúdo e <see cref="Front"/> por cima da borda. Parado, não pede quadros.
/// </summary>
internal sealed class BannerCard : Grid, IFrameSink
{
    public const double High = 84, Highest = 214;
    const double Side = 18, BadgeSize = 46, BadgeRadius = 15, ChipSize = 28;

    readonly TextBlock _source = K.T("", 11, K.Dim, true), _title = K.T("", 14.4, K.Fg, true), _text = K.T("", 12, K.Dim);
    readonly TextBlock _action = K.T("Instalar", 12, K.Ink, true);
    readonly Border _badge = new() { Width = BadgeSize, Height = BadgeSize, CornerRadius = new CornerRadius(BadgeRadius), BorderThickness = new Thickness(1) };
    readonly Border _chip = new() { Height = ChipSize, CornerRadius = new CornerRadius(ChipSize / 2), VerticalAlignment = VerticalAlignment.Center };
    readonly IconHost _arrow = Ico.Make("chevron-right", 14, K.Dim, 2);
    readonly ScaleTransform _pop = new(1, 1);
    readonly RotateTransform _swing = new();
    readonly TranslateTransform[] _shift = { new(), new(), new(), new() };
    readonly ScaleTransform _fit = new(1, 1);      // na saída o balão encolhe com a forma, em vez de ser cortado por ela
    readonly FrameworkElement[] _lines;
    readonly TransformGroup _badgeMove;
    readonly Timekeeper _keeper;

    BannerInk _ink = BannerInk.For(((SolidColorBrush)K.Accent).Color);
    double _time = BannerIntro.Total, _left = 1, _opacity = -1;

    // ---------------- Mensagem que dá para responder ----------------
    /// <summary>O cartão da conversa; toma o lugar do resto num aviso com <see cref="InboxItem.Reply"/>.</summary>
    public ChatCard Chat { get; } = new() { Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Top };
    readonly StackPanel _said = new() { Margin = new Thickness(14, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
    /// <summary>A altura mudou com o balão aberto.</summary>
    public event Action? Resized;
    bool Replies => Chat.Visibility == Visibility.Visible;
    double Length => Replies ? BannerIntro.Impact + ChatCard.EnterTime : BannerIntro.Total;

    void Talk(bool on)
    {
        Chat.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on) Chat.Halt();
        _badge.Visibility = _said.Visibility = _chip.Visibility = on || _facing ? Visibility.Collapsed : Visibility.Visible;
    }

    void FitChat()
    {
        if (!Replies) return;
        Height = Tall = Chat.Wanted;
        Repaint();
        Resized?.Invoke();
    }

    /// <summary>A conversa andou: troca a mensagem sem mexer no que está sendo escrito.</summary>
    public void Say(InboxItem it)
    {
        Chat.Say(it);
        AutomationProperties.SetName(this, string.Join(". ", new[] { it.Source, it.Title, it.Text }.Where(s => s.Length > 0)));
        if (Width > 0) Chat.Measure(new Size(Width, double.PositiveInfinity));
        FitChat();
    }
    bool _moving, _quiet;

    /// <summary>Altura deste aviso: a de sempre, ou mais quando o Orb responde com um texto longo.</summary>
    public double Tall { get; private set; } = High;
    readonly TextBlock _ruler = K.T("", 12);

    /// <summary>Onda, clarão, gota e faíscas: atrás do conteúdo.</summary>
    public FrameworkElement Back { get; }
    /// <summary>Luz do contorno e reflexo: por cima do conteúdo.</summary>
    public FrameworkElement Front { get; }
    public EdgePath Path { get; } = new();

    public BannerCard()
    {
        Height = High;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = K.GL("*") });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _badge.Margin = new Thickness(Side, 0, 0, 0);
        _badge.VerticalAlignment = VerticalAlignment.Center;
        _badge.RenderTransformOrigin = new Point(.5, .5);
        _badgeMove = new TransformGroup { Children = { _pop, _swing } };
        Children.Add(_badge);

        var words = _said;
        _title.Margin = new Thickness(0, 1, 0, 1);
        words.Children.Add(_source); words.Children.Add(_title); words.Children.Add(_text);
        Children.Add(words.At(col: 1));

        _chip.Margin = new Thickness(0, 0, Side, 0);
        Children.Add(_chip.At(col: 2));
        SetColumnSpan(Chat, 3);
        Children.Add(Chat);
        Chat.Resized += FitChat;
        _lines = new FrameworkElement[] { _source, _title, _text, _chip };

        Back = new Layer(DrawBack);
        Front = new Layer(DrawFront);
        RenderTransformOrigin = Back.RenderTransformOrigin = new Point(.5, 0);
        _keeper = new Timekeeper(this);
        Fade(0);
    }

    /// <summary>Camada só de desenho: não recebe mouse nem ocupa espaço no layout.</summary>
    sealed class Layer : FrameworkElement
    {
        readonly Action<DrawingContext> _draw;
        public Layer(Action<DrawingContext> draw) { _draw = draw; IsHitTestVisible = false; }
        protected override void OnRender(DrawingContext dc) => _draw(dc);
    }

    // ---------------- Conteúdo ----------------

    /// <summary>Cor de quem avisou. O que é urgente e não tem cor própria sai em laranja; marca escura ou cinza usa o acento.</summary>
    internal static Color Tone(string source, bool important)
    {
        static Color Of(Brush b) => ((SolidColorBrush)b).Color;
        if (Brand.Match(source) is { } brand)
        {
            var c = Of(Brand.Colors(brand).bg);
            int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
            return max > 90 && max - min > 40 ? c : Of(K.Accent);
        }
        return source switch
        {
            "Bateria" => Of(important ? K.Red : K.Orange),
            "Água" => Of(K.Sky),
            "Agenda" or "Tarefas" => Of(K.Violet),
            "Foco" or "Timer" => Of(K.Orange),
            "Orb" => Of(K.Accent),
            _ => Of(important ? K.Orange : K.Accent)
        };
    }

    // ---------------- O Orb ouvindo ----------------

    /// <summary>Os olhos do Orb (<see cref="OrbGlow.Face"/>).</summary>
    public FrameworkElement? Face
    {
        set
        {
            _face.Children.Insert(0, value!);
            _face.Visibility = Visibility.Collapsed;
            _title2.HorizontalAlignment = _hint.HorizontalAlignment = HorizontalAlignment.Center;
            _title2.TextAlignment = _hint.TextAlignment = TextAlignment.Center;
            _hint.Margin = new Thickness(0, 2, 0, 0);
            _hint.TextWrapping = TextWrapping.Wrap;
            _words.Children.Add(_title2); _words.Children.Add(_hint);
            _words.RenderTransform = _rise;
            _face.Children.Add(_words);
            SetColumnSpan(_face, 3);
            Children.Add(_face);
        }
    }
    readonly Grid _face = new();
    const double WordsAt = 115, WordsSide = 26;
    readonly StackPanel _words = new() { Margin = new Thickness(WordsSide, WordsAt, WordsSide, 0), VerticalAlignment = VerticalAlignment.Top };
    readonly TranslateTransform _rise = new();

    /// <summary>Quanto a legenda já apareceu (0 a 1): na chegada do Orb ela vem depois dos olhos.</summary>
    public void Words(double shown)
    {
        if (_words.Opacity == shown) return;
        _words.Opacity = shown;
        _rise.Y = 9 * (1 - shown) * (1 - shown);
    }
    readonly TextBlock _title2 = K.T("", 14, K.Fg, true), _hint = K.T("", 12, K.Dim);
    bool _facing;

    /// <summary>Troca o conteúdo pelos olhos: sem ícone, sem seta e sem contagem no contorno.</summary>
    public void Listen()
    {
        Talk(false);        // a conversa que estava aberta apareceria atrás dos olhos
        Swap(true);
    }
    /// <summary>Mostrando os olhos.</summary>
    public bool Facing => _facing;

    /// <summary>
    /// O que o Orb está fazendo ou respondeu, embaixo dos olhos. O balão cresce com o texto. Devolve true quando é outro
    /// assunto, e não só o número de uma contagem que andou.
    /// </summary>
    public bool Caption(string title, string text)
    {
        static string Still(string s) => string.Concat(s.Where(c => !char.IsDigit(c)));
        bool other = Still(_title2.Text) != Still(title) || _hint.Text != text;
        _title2.Text = title; _hint.Text = text;
        _title2.TextTrimming = _hint.TextTrimming = TextTrimming.CharacterEllipsis;
        _hint.TextAlignment = text.Contains('\n') ? TextAlignment.Left : TextAlignment.Center;      // uma lista se lê pela esquerda
        _hint.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _words.Margin = new Thickness(WordsSide, text.Length > 0 ? WordsAt : WordsAt + 9, WordsSide, 0);
        double extra = text.Length > 0 && Width > 0 ? Lines(text, Math.Max(80, Width - 2 * WordsSide)) - Lines("A", 400) : 0;
        Tall = Math.Clamp(Math.Ceiling(OrbGlow.FaceHigh + extra), OrbGlow.FaceHigh, Highest + OrbGlow.FaceHigh - 126);
        Height = Tall;
        AutomationProperties.SetName(this, text.Length > 0 ? $"Orb. {title}. {text}" : "Orb. " + title);
        return other;
    }

    void Swap(bool facing)
    {
        if (_facing == facing) return;
        _facing = facing;
        _face.Visibility = facing ? Visibility.Visible : Visibility.Collapsed;
        foreach (UIElement child in Children)
            if (child != _face && child != Chat) child.Visibility = facing ? Visibility.Collapsed : Visibility.Visible;
        Repaint();
    }

    public void Fill(InboxItem it)
    {
        Swap(false);
        Talk(it.Reply.Length > 0);
        var brand = Brand.Match(it.Source);
        void Put(ImageSource image) { _badge.Background = K.CardStrong; _badge.Child = AppLogo.Picture(image, 32); }
        var icon = AppLogo.Show(_badge, brand == null ? it.Icon : null, Put);
        _ink = BannerInk.For(Replies ? ChatCard.Green : AppLogo.Tone(icon) ?? Tone(it.Source, it.Important));
        _source.Text = it.Source;
        _source.Foreground = _ink.Label;
        _title.Text = it.Title;
        _text.Text = it.Text;
        // Só a resposta do Orb quebra linha: ela é o que o usuário pediu para ler.
        _text.TextWrapping = it.Action == "orb" ? TextWrapping.Wrap : TextWrapping.NoWrap;
        Height = Tall = it.Action == "orb" && Width > 0 ? Fit(it.Text) : High;
        _source.Visibility = it.Source.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _text.Visibility = it.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (icon != null) Put(icon);
        else if (brand != null)
        {
            var (bg, fg) = Brand.Colors(brand);
            _badge.Background = bg;
            _badge.Child = Brand.Logo(brand, 25, fg);
        }
        else
        {
            _badge.Background = _ink.Badge;
            _badge.Child = Ico.Make(Ico.Notification(it.Source), 23, K.Ink, 2);
        }
        _badge.BorderBrush = K.CardStrokeHi;
        bool news = it.Action == "news", update = news || it.Action.StartsWith("update", StringComparison.Ordinal);
        _action.Text = news ? "Conferir novidades" : "Instalar";
        _chip.Width = update ? double.NaN : ChipSize;
        _chip.Padding = update ? new Thickness(13, 0, 13, 0) : default;
        _chip.Background = update ? K.Accent : K.CardStroke;
        _chip.Child = null;
        if (update) { _action.VerticalAlignment = VerticalAlignment.Center; _chip.Child = _action; }
        else { _arrow.HorizontalAlignment = HorizontalAlignment.Center; _arrow.VerticalAlignment = VerticalAlignment.Center; _chip.Child = _arrow; }
        AutomationProperties.SetName(this, string.Join(". ", new[] { it.Source, it.Title, it.Text }.Where(s => s.Length > 0)));
        if (Replies)
        {
            Chat.Box.Text = "";
            Chat.Show(ReplyStage.Ask, "", false);
            Say(it);
        }
        Repaint();
    }

    /// <summary>Altura deste texto, quebrado nesta largura.</summary>
    double Lines(string what, double room)
    {
        _ruler.Text = what;
        _ruler.TextWrapping = TextWrapping.Wrap;
        _ruler.Measure(new Size(room, double.PositiveInfinity));
        return _ruler.DesiredSize.Height;
    }

    double Fit(string text)
    {
        double extra = Lines(text, Math.Max(80, Width - 2 * Side - BadgeSize - 28 - ChipSize)) - Lines("A", 400);
        return Math.Clamp(Math.Ceiling(High + extra), High, Highest);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>Um só item para o leitor de tela: origem, título e texto juntos.</summary>
    sealed class Peer : FrameworkElementAutomationPeer
    {
        public Peer(BannerCard owner) : base(owner) { }
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override string GetClassNameCore() => nameof(BannerCard);
        // Um aviso é um item só; com a resposta aberta, os botões e o campo também precisam ser alcançados.
        protected override List<AutomationPeer>? GetChildrenCore() => ((BannerCard)Owner).Replies ? base.GetChildrenCore() : null;
    }

    // ---------------- Tempo ----------------

    public bool Moving => _moving;
    public bool Held => _keeper.Held;

    /// <summary>Começa a entrada. Com o balão já aberto não há voo: o ícone novo já nasce na batida.</summary>
    public void Play(bool fromPill)
    {
        _quiet = Settings.Current.MotionIntensity == MotionIntensity.Discreet;
        _left = 1;
        _moving = true;
        _badge.RenderTransform = _badgeMove;
        for (int i = 0; i < _lines.Length; i++) _lines[i].RenderTransform = _shift[i];
        Seek(fromPill ? 0 : BannerIntro.Impact);
        MotionHost.Attach(this);
    }

    /// <summary>Vai para o instante <paramref name="t"/> da entrada (também usado pela folha de quadros).</summary>
    internal void Seek(double t)
    {
        _time = Math.Clamp(t, 0, Length);
        if (Replies) Chat.Enter(_quiet && _time > BannerIntro.Impact ? ChatCard.EnterTime : _time - BannerIntro.Impact);
        t = Math.Min(_time, BannerIntro.Total);
        double pop = BannerIntro.Pop(t);
        _pop.ScaleX = _pop.ScaleY = Math.Max(0, pop);
        _swing.Angle = _quiet ? 0 : BannerIntro.Swing(_time);
        for (int i = 0; i < _lines.Length; i++)
        {
            var (opacity, away) = BannerIntro.Line(_time, i);
            _lines[i].Opacity = opacity;
            _shift[i].X = -Tz.Banner.TextShift * away;
        }
        Repaint();
    }

    public bool Step(double dt)
    {
        if (!_moving) return false;
        Seek(_time + dt);
        if (_time < Length) return true;
        Rest();
        return false;
    }

    /// <summary>Estado final na hora. Texto parado fica sem transformação nem opacidade, para sair nítido.</summary>
    public void Settle()
    {
        MotionHost.Detach(this);
        Rest();
    }

    void Rest()
    {
        _moving = false;
        Seek(Length);
        _badge.RenderTransform = Transform.Identity;
        foreach (var line in _lines) line.RenderTransform = Transform.Identity;
    }

    /// <summary>Solta o relógio e volta ao começo da contagem.</summary>
    public void Stop()
    {
        _keeper.Stop();
        Settle();
        _left = 1;
    }

    /// <summary>A luz do contorno fecha dos dois lados até o meio do balão em <paramref name="seconds"/>. Durante a entrada ela primeiro fecha a volta.</summary>
    public void Countdown(double seconds)
    {
        double wait = _moving ? Math.Clamp(BannerIntro.Impact + Tz.Banner.EdgeTime - _time, 0, seconds / 2) : 0;
        _keeper.Run(seconds - wait, wait);
    }
    /// <summary>Fração do tempo que resta na luz do contorno.</summary>
    internal double Left => _left;
    /// <summary>Um passo da contagem (testes): o relógio de verdade é o <see cref="MotionHost"/>.</summary>
    internal bool Tick(double dt) => _keeper.Step(dt);
    /// <summary>Mouse em cima: a luz enche de novo e espera.</summary>
    public void Hold() => _keeper.Hold();

    sealed class Timekeeper : IFrameSink
    {
        readonly BannerCard _card;
        double _seconds = 1, _wait;
        public bool Held { get; private set; }
        public double MinInterval => Tz.Banner.Pace;

        public Timekeeper(BannerCard card) { _card = card; }

        public void Run(double seconds, double wait) { Held = false; _seconds = Math.Max(.1, seconds); _wait = wait; MotionHost.Attach(this); }
        public void Hold() { if (Held) return; Held = true; MotionHost.Attach(this); }
        public void Stop() { Held = false; MotionHost.Detach(this); }

        public bool Step(double dt)
        {
            if (!Held && _wait > 0)
            {
                _wait -= dt;
                if (_wait > 0) return true;
                dt = -_wait; _wait = 0;
            }
            double to = Math.Clamp(_card._left + (Held ? dt / Tz.Banner.Refill : -dt / _seconds), 0, 1);
            if (to != _card._left) { _card._left = to; _card.Front.InvalidateVisual(); }
            return Held ? to < 1 : to > 0;
        }
    }

    /// <summary>Tempo restante (0 a 1) na folha de quadros.</summary>
    internal void ShotLeft(double left) { _keeper.Stop(); _left = left; Repaint(); }

    /// <summary>Opacidade do balão neste quadro. Na saída ele encolhe com a largura da ilha (<paramref name="fit"/>, 0 a 1).</summary>
    public void Fade(double opacity, bool leaving = false, double fit = 1)
    {
        opacity = Math.Clamp(opacity, 0, 1);
        if (leaving && opacity is > 0 and < 1)
        {
            if (_moving) { _moving = false; MotionHost.Detach(this); }
            _fit.ScaleX = _fit.ScaleY = Math.Clamp(fit, .05, 1);
            RenderTransform = Back.RenderTransform = _fit;
        }
        else if (!leaving && ReferenceEquals(RenderTransform, _fit)) RenderTransform = Back.RenderTransform = Transform.Identity;
        if (opacity == _opacity) return;
        _opacity = opacity;
        // Na saída o conteúdo apaga antes da forma: o relógio da pílula volta no mesmo lugar.
        Opacity = Back.Opacity = Front.Opacity = leaving ? opacity * opacity * opacity : opacity;
        Visibility = Back.Visibility = Front.Visibility = opacity > 0 ? Visibility.Visible : Visibility.Hidden;
        if (opacity <= 0) Stop();
        else Repaint();
    }

    // ---------------- Desenho ----------------

    public void Body(double x, double w, double h, double radius) { if (Path.Body(x, w, h, radius, radius)) Reshape(); }

    public void Notch(double w, double h, double ear, double bottom, double x, double shoulder, bool closed)
    {
        if (Path.Notch(w, h, ear, bottom, x, shoulder, closed)) Reshape();
    }

    void Reshape() { _trackOld = true; if (_opacity > 0) Repaint(); }
    bool _trackOld = true;      // o trilho só é refeito quando a silhueta muda

    void Repaint() { Back.InvalidateVisual(); Front.InvalidateVisual(); }

    double Middle => Back.ActualWidth / 2;
    /// <summary>Centro do ícone nas coordenadas das camadas (o balão é centrado nelas).</summary>
    Point Target => Replies ? new(Middle - Width / 2 + Chat.Portrait.X, Chat.Portrait.Y) : new(Middle - Width / 2 + Side + BadgeSize / 2, Tall / 2);

    readonly StreamGeometry _track = new(), _lit = new();

    void DrawBack(DrawingContext dc)
    {
        if (_opacity <= 0 || !(Width > 0) || _facing) return;
        var at = Target;
        double lit = Math.Clamp(BannerIntro.Pop(_time), 0, 1), flash = BannerIntro.Flash(_time);
        // Banho de cor que sai do ícone: fica no repouso, bem baixo, e estoura na batida.
        // A conversa é calma: a cor fica nos balões, e só a chegada tem luz.
        if (!Replies) Glow(dc, _ink.Wash, at, Width * .62, Tall * 1.25, lit);
        if (!Replies) Glow(dc, _ink.Halo, at, BadgeSize * 1.5, BadgeSize * 1.5, lit);
        if (!_moving) return;
        Glow(dc, _ink.Burst, at, 60 + 150 * (1 - flash), 60 + 60 * (1 - flash), flash);
        Wave(dc, at, 0, 1);
        if (!_quiet) Wave(dc, at, Tz.Banner.RingGap, .55);
        Droplet(dc, at);
        if (!_quiet) Sparks(dc, at);
    }

    static void Glow(DrawingContext dc, Brush brush, Point at, double rx, double ry, double light)
    {
        if (light <= .004) return;
        dc.PushOpacity(Math.Min(1, light));
        dc.DrawEllipse(brush, null, at, rx, ry);
        dc.Pop();
    }

    void Wave(DrawingContext dc, Point at, double gap, double strength)
    {
        var (reach, light) = BannerIntro.Ring(_time, gap);
        if (light <= 0) return;
        double r = BadgeSize * .4 + Width * reach;
        Glow(dc, _ink.Ring, at, r, r, light * strength);
    }

    void Droplet(DrawingContext dc, Point at)
    {
        // Da cauda para a cabeça; depois da batida a cauda ainda escorre para dentro do ícone.
        var from = new Point(Middle, Settings.Current.CollapsedHeight / 2);
        double floor = Tall - 14;
        for (int k = Tz.Banner.Tail - 1; k >= 0; k--)
        {
            double newer = BannerIntro.Travel(_time - Tz.Banner.TailSpan * k / Tz.Banner.Tail),
                older = BannerIntro.Travel(_time - Tz.Banner.TailSpan * (k + 1) / Tz.Banner.Tail);
            if (newer <= older) continue;
            dc.DrawLine(_ink.Tail[k], BannerIntro.Drop(older, from, at, floor), BannerIntro.Drop(newer, from, at, floor));
        }
        double size = BannerIntro.DropSize(_time);
        if (size <= 0) return;
        var head = BannerIntro.Drop(BannerIntro.Travel(_time), from, at, floor);
        dc.DrawEllipse(_ink.Burst, null, head, 34 * size, 34 * size);
        dc.DrawEllipse(K.White, null, head, 4.6 * size, 4.6 * size);
    }

    void Sparks(DrawingContext dc, Point at)
    {
        for (int i = 0; i < Tz.Banner.Sparks; i++)
        {
            var (now, light) = BannerIntro.Spark(i, Tz.Banner.Sparks, _time);
            if (light <= 0) continue;
            var (before, was) = BannerIntro.Spark(i, Tz.Banner.Sparks, _time - .028);
            int level = Math.Clamp((int)(light * _ink.Spark.Length), 0, _ink.Spark.Length - 1);
            dc.DrawLine(_ink.Spark[level], at + (was > 0 ? before : default), at + now);
        }
    }

    /// <summary>
    /// Trecho aceso do contorno e a fração dele. Na entrada nasce embaixo do ícone e cresce para os dois lados; na contagem
    /// as pontas andam juntas e se encontram no meio do pé do balão. Com a volta fechada os dois desenhos são o mesmo.
    /// </summary>
    internal (double From, double To, double Part) Light()
    {
        double len = Path.Length, grown = BannerIntro.Edge(_time), f = grown * _left;
        double anchor = Path.Nearest(new Point(grown < 1 ? Target.X : Middle, Tall));
        return Path.Closed ? (anchor - len / 2 * f, anchor + len / 2 * f, f) : (anchor * (1 - f), anchor + (len - anchor) * f, f);
    }

    void DrawFront(DrawingContext dc)
    {
        double len = Path.Length;
        if (_opacity <= 0 || len <= 0 || _facing || Replies) return;
        var (from, to, f) = Light();
        if (f > .002)
        {
            // As pontas se encontram e a luz apaga ali, em vez de sumir num quadro só.
            dc.PushOpacity(Math.Clamp(_left / Tz.Banner.Meet, 0, 1));
            if (_trackOld) { _trackOld = false; using var line = _track.Open(); Path.Trace(line, 0, len); }
            dc.DrawGeometry(null, _ink.Track, _track);
            using (var ctx = _lit.Open()) Path.Trace(ctx, from, to);
            foreach (var pen in _ink.Edge) dc.DrawGeometry(null, pen, _lit);
            // Pontas acesas: some quando elas se encontram ou chegam ao fim do contorno.
            double tip = Math.Clamp((1 - f) * 14, 0, 1);
            if (tip > 0)
            {
                dc.PushOpacity(tip);
                Tip(dc, Path.At(from)); Tip(dc, Path.At(to));
                dc.Pop();
            }
            dc.Pop();
        }
        if (_moving && !_quiet && Tall == High && BannerIntro.Gleam(_time) is > 0 and var g)
        {
            double wide = 120, x = Middle - Width / 2 - wide + (Width + 2 * wide) * g;
            dc.PushOpacity(Math.Sin(Math.PI * g));
            _gleamAt.X = x;
            dc.PushTransform(_gleamAt);
            dc.DrawGeometry(BannerInk.Gleam, null, BannerInk.GleamShape);
            dc.Pop(); dc.Pop();
        }
    }

    readonly TranslateTransform _gleamAt = new();

    void Tip(DrawingContext dc, Point at)
    {
        dc.DrawEllipse(_ink.Burst, null, at, 20, 20);
        dc.DrawEllipse(K.White, null, at, 2, 2);
    }
}

/// <summary>Pincéis e canetas de uma cor de aviso, prontos e congelados: por quadro nada é criado.</summary>
internal sealed class BannerInk
{
    static readonly Dictionary<Color, BannerInk> Cache = new();

    public static BannerInk For(Color tone)
    {
        if (Cache.TryGetValue(tone, out var ink)) return ink;
        if (Cache.Count > 24) Cache.Clear();
        return Cache[tone] = new BannerInk(tone);
    }

    static readonly Color White = ((SolidColorBrush)K.White).Color;

    public Brush Badge { get; }
    public Brush Label { get; }
    public Brush Wash { get; }
    public Brush Halo { get; }
    public Brush Burst { get; }
    public Brush Ring { get; }
    public Pen Track { get; }
    public Pen[] Edge { get; }
    public Pen[] Tail { get; }
    public Pen[] Spark { get; }

    public static readonly Brush Gleam = Fixed(new LinearGradientBrush(new GradientStopCollection
        { Stop(White, 0, 0), Stop(White, .16, .5), Stop(White, 0, 1) }, 0));
    public static readonly Geometry GleamShape = Fixed(Geometry.Parse(FormattableString.Invariant($"M34,0 H120 L86,{BannerCard.High} H0 Z")));

    BannerInk(Color tone)
    {
        Color hot = FK.Lerp(tone, White, .7);
        Badge = Fixed(new LinearGradientBrush(FK.Lerp(tone, White, .32), tone, 60));
        Label = Fixed(new SolidColorBrush(FK.Lerp(tone, White, .45)));
        Wash = Radial(Stop(tone, .3, 0), Stop(tone, .12, .45), Stop(tone, 0, 1));
        Halo = Radial(Stop(tone, .5, 0), Stop(tone, .28, .5), Stop(tone, 0, 1));
        Burst = Radial(Stop(White, .95, 0), Stop(hot, .7, .16), Stop(tone, .34, .45), Stop(tone, 0, 1));
        // Frente fina e clara com uma esteira que some para dentro.
        Ring = Radial(Stop(tone, 0, .5), Stop(tone, .16, .82), Stop(tone, .5, .93), Stop(hot, .95, .968), Stop(tone, 0, 1));
        Track = Line(tone, .2, 2);
        Edge = new[] { Line(tone, .05, 18), Line(tone, .07, 12), Line(tone, .12, 7.5), Line(tone, 1, 3.6), Line(hot, .9, 1.6) };
        Tail = new Pen[Tz.Banner.Tail];
        for (int k = 0; k < Tail.Length; k++)
        {
            double u = (double)k / Tail.Length;
            double wide = 8.4 * Math.Pow(1 - u, 1.15) + .5;
            // Opaca enquanto é grossa: com transparência, a emenda dos trechos apareceria como contas.
            Tail[k] = Line(FK.Lerp(White, tone, Math.Min(1, u * 1.8)), Math.Min(1, wide / 2.4), wide);
        }
        Spark = new Pen[8];
        for (int l = 0; l < Spark.Length; l++)
        {
            double a = (l + 1.0) / Spark.Length;
            Spark[l] = Line(FK.Lerp(tone, White, a * .8), a, .9 + a * 1.1);
        }
    }

    static T Fixed<T>(T f) where T : Freezable { f.Freeze(); return f; }
    static GradientStop Stop(Color c, double alpha, double at) => new(c with { A = (byte)Math.Round(255 * alpha) }, at);
    static Brush Radial(params GradientStop[] stops) => Fixed(new RadialGradientBrush(new GradientStopCollection(stops)));

    static Pen Line(Color color, double alpha, double width) => Fixed(new Pen(
        Fixed(new SolidColorBrush(color with { A = (byte)Math.Round(255 * Math.Clamp(alpha, 0, 1)) })), width)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
}
