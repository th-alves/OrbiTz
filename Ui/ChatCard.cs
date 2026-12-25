using System.Windows.Automation;

namespace TzOrbity;

/// <summary>Em que ponto está a resposta de uma mensagem.</summary>
internal enum ReplyStage { Ask, Write, Sending, Sent, Choose, Failed }

/// <summary>
/// Uma mensagem do WhatsApp como um pedaço da conversa: o balão cinza de quem escreveu e, embaixo, a resposta. As peças verdes
/// se esticam e rompem como a ilha ao descolar do topo (<see cref="Goo"/>): "Não" sai de dentro do "Sim"; o "Sim" engole o
/// "Não", vira o seu balão e solta o botão de enviar; ao enviar, o balão engole o botão. Tudo sai de <see cref="Pose"/>, por
/// tempo. Quem envia e quem fecha é a ilha (<c>IslandWindow.Reply.cs</c>).
/// </summary>
internal sealed class ChatCard : Panel, IFrameSink
{
    internal const double Row = 36, Side = 18, Face = 38, Gap = 8, NoWide = 72, YesWide = 138, MostField = 104;
    const double Top = 15, NameHigh = 17, Under = 12, Foot = 16, Talk = Side + Face + 8, Curve = 18, Point0 = 5, Pad = 14;
    /// <summary>Duração da entrada, contada da batida da gota no retrato (s).</summary>
    internal const double EnterTime = 1.3;
    const double DotsUntil = .36, SweepTime = 1.15;

    internal static readonly Color Green = Color.FromRgb(0x25, 0xD3, 0x66);
    static readonly Color Mine = Color.FromRgb(0x1B, 0x7F, 0x45), Quiet = Color.FromRgb(0x15, 0x16, 0x1C), Bad = Color.FromRgb(0x7D, 0x43, 0x22), Theirs = Color.FromRgb(0x1F, 0x20, 0x28);
    static readonly Brush TheirBrush = Fixed(new SolidColorBrush(Theirs)), Soft = Fixed(new SolidColorBrush(Color.FromRgb(0x7F, 0xE0, 0xA5)));
    static T Fixed<T>(T f) where T : Freezable { f.Freeze(); return f; }

    readonly TextBlock _name = K.T("", 13, K.Fg, true), _text = K.T("", 13), _no = K.T("Não", 13, K.Fg, true), _yes = K.T("Sim, responder", 13, K.Ink, true), _note = K.T("", 12, K.Dim), _ruler = K.T("", 13);
    readonly Grid _face = new() { Width = Face, Height = Face, IsHitTestVisible = false, RenderTransformOrigin = new Point(.5, .5) };
    readonly Border _photo = new() { CornerRadius = new CornerRadius(Face / 2) };
    Task<ImageSource?>? _coming;        // a foto que se espera agora: a de um aviso anterior não entra
    (string Who, ImageSource Photo)? _shown;
    /// <summary>O retrato mostra a foto, e não as iniciais.</summary>
    internal bool HasPhoto => _shown != null;
    readonly ScaleTransform _pop = new(1, 1);
    readonly TranslateTransform _fly = new(), _nameShift = new();
    readonly IconHost _plane = Ico.Make("send", 15, K.Ink, 2), _again = Ico.Make("refresh", 15, K.Ink, 2);
    readonly Button _left, _right, _app;
    readonly OrbSpy _spy = new();
    internal OrbSpy Spy => _spy;
    readonly StackPanel _picks = new() { Orientation = Orientation.Horizontal };

    public TextBox Box { get; } = K.Box("Mensagem", true);
    public ReplyStage Stage { get; private set; }
    /// <summary>Altura que o cartão pede.</summary>
    public double Wanted { get; private set; } = 140;
    /// <summary>Centro do retrato: é onde a gota do aviso bate.</summary>
    public Point Portrait => new(Side + Face / 2, Top + NameHigh + 5 + _bubble.Height - Face / 2);

    public event Action? Yes, No, Submit, OpenApp, Resized;
    public event Action<string>? Picked;

    ReplyStage _before;                 // de onde a mudança em curso saiu
    double _t = 99, _enter = EnterTime, _sweep;
    bool _appOnly, _attached;
    Size _bubble = new(120, 38);
    double _mineWide = 150, _mineHigh = 38;

    public ChatCard()
    {
        _face.RenderTransform = _pop;
        _face.Children.Add(_photo);
        _face.Children.Add(new WhatsAppMark { Width = 19, Height = 19, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -7, -8) });
        _text.TextWrapping = _note.TextWrapping = TextWrapping.Wrap;
        _name.RenderTransform = _nameShift;
        _plane.RenderTransform = _fly;

        // Os botões só recebem o clique e o foco: quem os desenha é o chiclete, em OnRender.
        Button Ghost(string name, Action click)
        {
            var b = new Button { Style = K.Fill, Background = Brushes.Transparent, Tag = new CornerRadius(Row / 2), Padding = new Thickness(0) };
            AutomationProperties.SetName(b, name);
            b.Click += (_, _) => click();
            return b;
        }
        _left = Ghost("Não", () => { if (Stage == ReplyStage.Ask) No?.Invoke(); });
        _right = Ghost("Sim, responder", () => { if (Stage == ReplyStage.Ask) Yes?.Invoke(); else if (Stage is ReplyStage.Write or ReplyStage.Failed) Submit?.Invoke(); });
        _app = FK.GhostPill("Abrir o WhatsApp", null, () => OpenApp?.Invoke(), Row, Row / 2);
        foreach (var b in new[] { _left, _right })
        {
            b.PreviewMouseLeftButtonDown += (_, _) => Squeeze(b, 1);
            b.PreviewMouseLeftButtonUp += (_, _) => Squeeze(b, 0);
            b.MouseLeave += (_, _) => { Squeeze(b, 0); Near(b, 0); };
            b.MouseEnter += (_, _) => Near(b, 1);
        }

        Box.Background = Brushes.Transparent;
        Box.FontSize = _text.FontSize;
        Box.MaxLength = WhatsApp.MaxText;
        Box.Padding = new Thickness(Pad, 0, Pad - 4, 0);
        Box.VerticalContentAlignment = VerticalAlignment.Center;
        Box.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="TextBox">
  <Grid Background="Transparent">
    <ScrollViewer x:Name="PART_ContentHost" Margin="-2,9,2,9" VerticalAlignment="Center" VerticalScrollBarVisibility="Hidden" HorizontalScrollBarVisibility="Disabled"/>
    <TextBlock x:Name="hint" Text="{TemplateBinding Tag}" Foreground="#B8FFFFFF" Margin="{TemplateBinding Padding}" IsHitTestVisible="False" Visibility="Collapsed" FontSize="{TemplateBinding FontSize}" VerticalAlignment="Center" TextTrimming="CharacterEllipsis"/>
  </Grid>
  <ControlTemplate.Triggers><Trigger Property="Text" Value=""><Setter TargetName="hint" Property="Visibility" Value="Visible"/></Trigger></ControlTemplate.Triggers>
</ControlTemplate>
""");
        Box.PreviewKeyDown += (_, e) =>
        {
            // Enter envia; Shift+Enter quebra a linha.
            if (e.Key != Key.Enter || (Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;
            e.Handled = true;
            if (Stage is ReplyStage.Write or ReplyStage.Failed) Submit?.Invoke();
        };
        Box.TextChanged += (_, _) =>
        {
            // Mexer no texto depois de uma falha é tentar de novo.
            if (Stage == ReplyStage.Failed && Box.IsKeyboardFocusWithin) { Show(ReplyStage.Write, "", true); return; }
            _spy.Read(Box.Text, Stage == ReplyStage.Write);
            InvalidateMeasure(); InvalidateArrange(); InvalidateVisual();
        };
        _spy.Watch = Watched;
        foreach (UIElement child in new UIElement[] { _name, _text, _face, _note, _no, _yes, _plane, _again, _left, _right, Box, _spy, _picks, _app }) Children.Add(child);
        foreach (var quiet in new UIElement[] { _name, _text, _note, _no, _yes, _plane, _again }) quiet.IsHitTestVisible = false;
        Show(ReplyStage.Ask, "", false);
    }

    /// <summary>O que o Orb acompanha: o cursor do texto; depois de enviar, o meio do balão.</summary>
    Point Watched()
    {
        if (Stage is ReplyStage.Write or ReplyStage.Failed && Box.IsArrangeValid && Box.ActualWidth > 0 && Box.GetRectFromCharacterIndex(Box.CaretIndex) is { IsEmpty: false } r && double.IsFinite(r.X + r.Y))
            return Box.TranslatePoint(new Point(r.X, r.Y + r.Height / 2), this);
        return new(_a.Left + _a.Width * (Stage == ReplyStage.Sending ? Math.Clamp(_sweep / SweepTime % 1, 0, 1) : .5), _a.Top + _a.Height / 2);
    }

    public bool HasText => Box.Text.Trim().Length > 0;

    // ---------------- Conteúdo ----------------

    /// <summary>Iniciais de quem escreveu; vazio quando o nome não tem letras (um número).</summary>
    internal static string Initials(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => char.IsLetter(w[0])).ToList();
        string both = words.Count switch { 0 => "", 1 => words[0][..1], _ => words[0][..1] + words[^1][..1] };
        return both.ToUpper(CultureInfo.CurrentCulture);
    }

    static readonly (string From, string To)[] Faces =
        { ("#7C9BFF", "#4C5FE0"), ("#FF9A8B", "#E0527A"), ("#FFC46B", "#E8803A"), ("#6FD6E8", "#2F8FC4"), ("#C79BFF", "#8A56DC"), ("#8FDDB0", "#2E9E77") };

    /// <summary>Quem escreveu e o quê. Pode mudar com a resposta aberta: o que está sendo escrito fica.</summary>
    public void Say(InboxItem it)
    {
        var last = _shown;
        _shown = null;
        _name.Text = it.Title;
        _text.Text = it.Text.Length > 0 ? it.Text : "Nova mensagem";
        int pick = it.Title.Aggregate(0, (sum, c) => (sum * 31 + c) & 0xFFFFFF) % Faces.Length;
        static Color Of(string hex) => ((SolidColorBrush)K.Hex(hex)).Color;
        _photo.Background = Fixed(new LinearGradientBrush(Of(Faces[pick].From), Of(Faces[pick].To), 65));
        string letters = Initials(it.Title);
        FrameworkElement face = letters.Length > 0 ? K.T(letters, 12, K.White, true) : Ico.Make("user", 19, K.White, 2);
        face.HorizontalAlignment = HorizontalAlignment.Center; face.VerticalAlignment = VerticalAlignment.Center;
        face.Margin = new Thickness(0, 0, 2, 3);        // o símbolo ocupa o canto de baixo
        _photo.Child = face;
        _coming = it.Photo;
        if (_coming is { IsCompletedSuccessfully: true, Result: { } ready }) Portrayed(ready, false);
        else if (_coming is { IsCompleted: false })
        {
            // Outra mensagem da mesma pessoa: a foto dela fica enquanto a nova não chega, sem piscar as iniciais.
            if (last is { } same && same.Who == it.Title) Portrayed(same.Photo, false);
            Await(_coming);
        }
        InvalidateMeasure(); InvalidateArrange(); InvalidateVisual();
    }

    async void Await(Task<ImageSource?> coming)
    {
        try
        {
            if (await coming is not { } photo || coming != _coming) return;
            if (HasPhoto) { Portrayed(photo, false); return; }
            Portrayed(photo, true);
            await Task.Delay(500);
            if (coming == _coming) Portrayed(photo, false);
        }
        catch (Exception e) { Log.Write(e); }
    }

    /// <summary>A foto no lugar das iniciais. Quando chega com o balão já aberto, aparece aos poucos por cima delas.</summary>
    void Portrayed(ImageSource photo, bool live)
    {
        _shown = (_name.Text, photo);
        var over = new Border { CornerRadius = _photo.CornerRadius, Background = Fixed(new ImageBrush(photo) { Stretch = Stretch.UniformToFill }) };
        if (!live || !Settings.Current.Animate)
        {
            _photo.Child = over;
            _photo.Background = null;       // a cor das iniciais vazaria na borda
            return;
        }
        var letters = _photo.Child;
        _photo.Child = null;
        var both = new Grid();
        if (letters != null) both.Children.Add(letters);
        both.Children.Add(over);
        _photo.Child = both;
        MotionEngine.Jump(over, OpacityProperty, 0);
        MotionEngine.To(over, OpacityProperty, 1, Tz.Springs.Fade);
    }

    /// <summary>Muda de ponto. <paramref name="live"/> falso = estado final na hora.</summary>
    public void Show(ReplyStage stage, string note, bool live, IReadOnlyList<string>? options = null, bool app = false)
    {
        _before = Stage;
        bool wasApp = _appOnly;
        Stage = stage;
        _appOnly = stage == ReplyStage.Failed && app;
        _note.Text = note;
        _note.Foreground = stage switch { ReplyStage.Failed => K.Orange, ReplyStage.Sent => Soft, _ => K.Fg };
        _app.Visibility = _appOnly ? Visibility.Visible : Visibility.Collapsed;
        _picks.Children.Clear();
        foreach (string one in options ?? Array.Empty<string>())
        {
            string name = one;
            var pill = FK.GhostPill(WhatsApp.Short(name, 22), null, () => Picked?.Invoke(name), 32, 16);
            pill.Margin = new Thickness(8, 0, 0, 0);
            _picks.Children.Add(pill);
        }
        _picks.Visibility = _picks.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        bool writes = stage is ReplyStage.Write or ReplyStage.Failed;
        Box.IsReadOnly = !writes;
        Box.Focusable = Box.IsHitTestVisible = writes;
        Box.Visibility = stage == ReplyStage.Ask ? Visibility.Collapsed : Visibility.Visible;
        _left.Visibility = stage == ReplyStage.Ask ? Visibility.Visible : Visibility.Collapsed;
        _right.Visibility = stage is ReplyStage.Ask or ReplyStage.Write || stage == ReplyStage.Failed && !app ? Visibility.Visible : Visibility.Collapsed;
        _right.ToolTip = stage switch { ReplyStage.Write => "Enviar", ReplyStage.Failed => "Tentar de novo", _ => null };
        AutomationProperties.SetName(_right, stage switch { ReplyStage.Ask => "Sim, responder", ReplyStage.Failed => "Tentar de novo", _ => "Enviar" });
        _squeeze = _near = 0; _held = null;
        // Só há caminho desenhado entre estes pontos; o resto troca na hora.
        bool path = (_before, stage) is (ReplyStage.Ask, ReplyStage.Write) or (ReplyStage.Write, ReplyStage.Sending) or (ReplyStage.Failed, ReplyStage.Sending) or (ReplyStage.Failed, ReplyStage.Write)
            or (ReplyStage.Sending, ReplyStage.Sent) or (ReplyStage.Sending, ReplyStage.Failed) or (ReplyStage.Sending, ReplyStage.Choose) && !wasApp;
        _t = live && path ? 0 : 99;
        _sweep = 0;
        if (live) _enter = EnterTime;
        InvalidateMeasure(); InvalidateArrange();
        Pose();
        _spy.Follow(stage, live);
        if (live && (path || stage == ReplyStage.Sending)) Run(); else if (!live) Halt();
    }

    // ---------------- Tempo ----------------

    /// <summary>Entrada: segundos desde a batida da gota. Quem conta é o balão.</summary>
    public void Enter(double seconds) { _enter = Math.Clamp(seconds, -1, EnterTime); InvalidateArrange(); Pose(); }

    /// <summary>Folha de quadros: a mudança para o ponto atual, <paramref name="t"/> segundos depois.</summary>
    internal void Seek(double t, ReplyStage from) { Halt(); _before = from; _t = t; _sweep = t; InvalidateArrange(); Pose(); }

    void Run() { if (_attached) return; _attached = true; MotionHost.Attach(this); }
    public void Halt() { _spy.Rest(); if (_attached) { _attached = false; MotionHost.Detach(this); } }

    const double Longest = .95;
    public bool Step(double dt)
    {
        _t += dt; _sweep += dt;
        bool press = Math.Abs(_squeeze - _squeezeTo) > .01 || Math.Abs(_near - _nearTo) > .01;
        if (press)
        {
            double k = 1 - Math.Exp(-22 * dt);
            _squeeze += (_squeezeTo - _squeeze) * k; _near += (_nearTo - _near) * k;
        }
        else { _squeeze = _squeezeTo; _near = _nearTo; }
        InvalidateArrange(); Pose();
        bool more = _t < Longest || Stage == ReplyStage.Sending || press;
        if (!more) _attached = false;
        return more;
    }

    Button? _held;
    double _squeeze, _squeezeTo, _near, _nearTo;
    static bool Moves => Settings.Current.Animate && IslandWindow.Instance?.RenderOnly != true;
    void Squeeze(Button b, double to) { if (to > 0) _held = b; else if (_held != b) return; _squeezeTo = to; if (Moves) Run(); else { _squeeze = to; Pose(); } }
    /// <summary>O mouse chega perto e o botão incha um pouco na direção dele.</summary>
    void Near(Button b, double to) { if (to > 0) _held = b; else if (_held != b) return; _nearTo = to; if (Moves) Run(); else { _near = to; Pose(); } }

    // ---------------- Onde está cada peça agora ----------------

    /// <summary>A: "Não" ou o seu balão. B: "Sim" ou o botão de enviar. Age: tempo desde que o pescoço rompeu; negativo = juntos.</summary>
    Rect _a, _b, _said;
    Color _ca, _cb;
    double _age = 99, _rim, _tail, _flash, _check, _dots, _textShown = 1;
    internal Rect Shape0 => _a;
    internal Rect Shape1 => _solo ? _a : _b;
    bool _solo;             // só o seu balão, já com o botão dentro

    static double Ramp(double t, double from, double to) => Math.Clamp((t - from) / (to - from), 0, 1);
    static double Mix(double a, double b, double t) => a + (b - a) * t;
    static Color Blend(Color a, Color b, double t) => FK.Lerp(a, b, Math.Clamp(t, 0, 1));
    double Line => Top + NameHigh + 5 + _bubble.Height + Under;       // topo da fileira da resposta

    void Pose()
    {
        double w = ActualWidth > 0 ? ActualWidth : double.IsFinite(Width) ? Width : 398, r = w - Side, y = Line, high = _mineHigh, t = _t, e = _enter;
        double yes = r - YesWide, noRight = yes - Gap, noLeft = noRight - NoWide, circle = r - Row, mineRight = circle - Gap, foot = y + high;
        _flash = _check = 0; _rim = 0; _tail = 0; _solo = false; _dots = -1; _textShown = 1; _age = 99;
        double noShown = 0, yesShown = 0, plane = 0, again = 0, box = 1, noteShown = 1, shake = 0, picks = 1;
        _fly.X = _fly.Y = 0;

        // ---- quem escreveu
        _pop.ScaleX = _pop.ScaleY = Math.Max(0, BannerIntro.Pop(Math.Min(BannerIntro.Total, BannerIntro.Impact + (e >= EnterTime ? 9 : e))));
        _name.Opacity = Goo.Ease(Ramp(e, .06, .28)); _nameShift.X = -10 * (1 - _name.Opacity);
        double bottom = Top + NameHigh + 5 + _bubble.Height, born = Goo.Bounce(e - .04), grown = Goo.Bounce(e - DotsUntil);
        double bw = Mix(54, _bubble.Width, grown), bh = Mix(34, _bubble.Height, Math.Min(1, grown));
        _said = new Rect(Talk, bottom - bh * born, Math.Max(0, bw * born), Math.Max(0, bh * born));
        _textShown = Ramp(e, DotsUntil + .06, DotsUntil + .24);
        if (e < DotsUntil + .06) _dots = e;

        switch (Stage)
        {
            case ReplyStage.Ask:
            {
                double s = e - .72;
                double full = Goo.Bounce(e - .5), wide = Math.Max(1, Mix(Row, YesWide, Math.Min(1.04, full)) * Math.Min(1, full * 2.4)), tall = Row * Math.Min(1, full * 2.4);
                _b = new Rect(r - wide, y + (Row - tall) / 2, wide, tall);
                var (gap, age) = Goo.Split(s, -Row, Gap);
                double left = Mix(_b.Left, noLeft, Goo.Ease(s / Goo.Pull)) - (age >= 0 ? gap - Gap : 0);
                _a = new Rect(Math.Min(left, _b.Left - gap - Row), y, 1, Row);
                _a.Width = Math.Max(Row, _b.Left - gap - _a.Left);
                _age = age; _solo = s <= 0;
                if (_solo) { _a = _b; }
                double cool = age < 0 ? 0 : Goo.Ease(age / .2);
                _ca = Blend(Green, Quiet, cool); _cb = Green; _rim = cool;
                noShown = age < 0 ? 0 : Ramp(age, 0, .14); yesShown = Ramp(e, .6, .76); box = 0; noteShown = 0;
                break;
            }
            case ReplyStage.Write when _before == ReplyStage.Ask && t < Longest:
            {
                noShown = 1 - Ramp(t, 0, .07); yesShown = 1 - Ramp(t, .04, .13); noteShown = 0;
                if (t < .17)
                {
                    // O verde engole o "Não".
                    double u = t / .17, pull = u * u;
                    _b = new Rect(yes, y, YesWide, Row);
                    double left = Mix(noLeft, yes, pull);
                    _a = new Rect(left, y, Math.Max(Row, yes - Mix(Gap, -Row, pull) - left), Row);
                    _ca = Blend(Quiet, Green, u * 1.8); _cb = Green; _rim = 1 - Math.Min(1, u * 3);
                    _age = yes - _a.Right > Gap - 1.5 ? 99 : -1;
                    box = 0;
                }
                else
                {
                    // Vira o seu balão, e o botão de enviar se solta dele.
                    double u = Math.Min(1.05, Goo.Bounce(t - .17));
                    _b = new Rect(Mix(yes, circle, Math.Min(1, u)), foot - Row, 0, Row); _b.Width = r - _b.Left;
                    var (gap, age) = Goo.Split(t - .36, 0, Gap);
                    double left = Mix(yes, mineRight - _mineWide, u);
                    _a = new Rect(left, foot - Mix(Row, high, Math.Min(1, u)), Math.Max(Row, _b.Left - gap - left), Mix(Row, high, Math.Min(1, u)));
                    _age = age; _ca = Blend(Green, Mine, Ramp(t, .17, .42)); _cb = Green; _tail = age < 0 ? 0 : Goo.Ease(age / .14);
                    box = Ramp(t, .34, .5); plane = Ramp(t, .4, .55);
                }
                break;
            }
            case ReplyStage.Write:
            case ReplyStage.Failed when !_appOnly:
            {
                bool bad = Stage == ReplyStage.Failed, fell = bad && _before == ReplyStage.Sending && t < Longest;
                _b = new Rect(circle, foot - Row, Row, Row); _cb = Green; _tail = 1;
                double right = mineRight;
                _ca = bad ? Bad : Mine;
                if (fell)
                {
                    // Não foi: o balão balança a cabeça e devolve o botão.
                    var (gap, age) = Goo.Split(t - .3, -Row, Gap);
                    right = circle - gap; _age = age; _solo = t < .3;
                    shake = 7 * Math.Exp(-7 * t) * Math.Sin(36 * t);
                    _ca = Blend(Mine, Bad, Ramp(t, 0, .18)); _cb = Blend(_ca, Green, Ramp(t, .32, .5)); _tail = age < 0 ? 0 : Goo.Ease(age / .14);
                    noteShown = Ramp(t, .1, .3); again = Ramp(t, .42, .56);
                }
                else if (bad) again = 1;
                else { plane = 1; if (_before == ReplyStage.Failed) _ca = Blend(Bad, Mine, Ramp(t, 0, .2)); }
                _a = new Rect(right - _mineWide, y, _mineWide, high);
                break;
            }
            default:
            {
                // Daqui em diante é uma mensagem: um balão só, encostado à direita.
                double slide = 1;
                _ca = _appOnly ? Bad : Mine; _cb = _ca; _solo = true; _tail = 1;
                if (Stage == ReplyStage.Sending && _before is ReplyStage.Write or ReplyStage.Failed && t < .45)
                {
                    slide = Goo.Bounce(t * 1.25);
                    _solo = t > .26; _tail = Ramp(t, .24, .38);
                    if (_before == ReplyStage.Failed) _ca = Blend(Bad, Mine, Ramp(t, 0, .2));
                    _cb = Blend(Green, _ca, Ramp(t, .05, .24));
                    double out1 = Goo.Ease(t / .24);
                    plane = 1 - Ramp(t, .1, .24); _fly.X = 20 * out1; _fly.Y = -18 * out1;
                }
                double right = Mix(mineRight, r, slide);
                _b = new Rect(circle, foot - Row, Row, Row);
                _a = new Rect(right - _mineWide, y, _mineWide, high);
                _age = right < circle - Gap + 1.5 ? 99 : -1;
                if (Stage == ReplyStage.Sent)
                {
                    double beat = t < Longest ? Math.Exp(-9 * t) : 0;
                    _flash = .3 * beat; _a.Y -= 4 * beat * Math.Sin(16 * t);
                    _check = t < Longest ? Goo.Ease(Ramp(t, .1, .34)) : 1; noteShown = Ramp(t, .2, .38);
                }
                else if (Stage == ReplyStage.Choose) { noteShown = Ramp(t, .02, .2); picks = Ramp(t, .1, .3); }
                else if (_appOnly && t < Longest) { shake = 7 * Math.Exp(-7 * t) * Math.Sin(36 * t); noteShown = picks = Ramp(t, .1, .3); _ca = _cb = Blend(Mine, Bad, Ramp(t, 0, .18)); }
                else if (Stage == ReplyStage.Sending) noteShown = 0;
                break;
            }
        }
        if (shake != 0) _a.X += shake;
        // O dedo aperta; o mouse perto faz inchar.
        if (_held != null)
        {
            double by = .9 * _near - 2.2 * _squeeze;
            if (_held == _left && Stage == ReplyStage.Ask && !_solo) _a.Inflate(by, by);
            else if (_held == _right && _right.IsVisible && !_solo) _b.Inflate(by, by);
        }
        _no.Opacity = noShown; _yes.Opacity = yesShown; _plane.Opacity = HasText || Stage != ReplyStage.Write ? plane : plane * .45; _again.Opacity = again;
        Box.Opacity = box; _note.Opacity = noteShown; _text.Opacity = _textShown; _picks.Opacity = _app.Opacity = picks;
        if (Stage != ReplyStage.Ask) _spy.Place(_a);
        InvalidateVisual();
    }

    // ---------------- Medidas ----------------

    double MostMine => ActualOr(Width) - Side - Talk + Face + 4 - Row - Gap;
    static double ActualOr(double w) => double.IsFinite(w) ? w : 398;

    protected override Size MeasureOverride(Size room)
    {
        double w = double.IsFinite(room.Width) && room.Width > 0 ? room.Width : ActualOr(Width);
        _name.Measure(new Size(w - Talk - Side, 40));
        // O balão abraça a mensagem, em até três linhas.
        double most = w - Talk - Side - 14 - 2 * Pad;
        _text.MaxHeight = double.PositiveInfinity;
        _ruler.Text = "A\nA\nA"; _ruler.Measure(new Size(400, 200));
        _text.Measure(new Size(most, _ruler.DesiredSize.Height + 2));
        _bubble = new Size(Math.Ceiling(_text.DesiredSize.Width) + 2 * Pad, Math.Ceiling(_text.DesiredSize.Height) + 20);

        double field = w - Side - Side - (OrbSpy.Wanted ? OrbSpy.Room : 26) - Row - Gap;
        _ruler.TextWrapping = TextWrapping.NoWrap;
        _ruler.Text = Box.Text.Length > 0 ? Box.Text : Box.Tag as string ?? "";
        _ruler.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double needs = _ruler.DesiredSize.Width + 2 * Pad + 6;
        _mineWide = Math.Ceiling(Math.Clamp(needs, 60, field));
        Box.Measure(new Size(_mineWide, MostField));
        _mineHigh = Math.Clamp(Math.Ceiling(Box.DesiredSize.Height), Row, MostField);

        foreach (UIElement one in new UIElement[] { _face, _no, _yes, _plane, _again, _left, _right, _picks, _app }) one.Measure(new Size(w, 200));
        _spy.Measure(new Size(w, 200));
        _note.Measure(new Size(w - 2 * Side, double.PositiveInfinity));
        double note = Math.Ceiling(_note.DesiredSize.Height), under = Stage switch
        {
            ReplyStage.Ask => Row,
            ReplyStage.Sent => _mineHigh + 6 + note,
            ReplyStage.Choose => _mineHigh + 12 + note + 8 + 32,
            ReplyStage.Failed => _mineHigh + 8 + note + (_appOnly ? 10 + Row : 0),
            _ => _mineHigh
        };
        double tall = Math.Ceiling(Line + under + Foot);
        if (Math.Abs(tall - Wanted) > .5) { Wanted = tall; Dispatcher.BeginInvoke(() => Resized?.Invoke(), DispatcherPriority.Render); }
        return new Size(w, tall);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double w = size.Width;
        Pose();
        void Middle(UIElement el, Rect at) { var d = el.DesiredSize; el.Arrange(new Rect(at.Left + (at.Width - d.Width) / 2, at.Top + (at.Height - d.Height) / 2, d.Width, d.Height)); }
        _spy.Arrange(new Rect(size));
        _name.Arrange(new Rect(Talk + 1, Top, Math.Max(0, w - Talk - Side), NameHigh));
        double top = Top + NameHigh + 5;
        _text.Arrange(new Rect(Talk + Pad, top + 10, Math.Max(0, _bubble.Width - 2 * Pad), Math.Max(0, _bubble.Height - 20)));
        _face.Arrange(new Rect(Side, top + _bubble.Height - Face, Face, Face));
        double yes = w - Side - YesWide;
        var no = new Rect(yes - Gap - NoWide, Line, NoWide, Row);
        Middle(_no, no); Middle(_yes, new Rect(yes, Line, YesWide, Row));
        _left.Arrange(no);
        var send = new Rect(w - Side - Row, Line + _mineHigh - Row, Row, Row);
        _right.Arrange(Stage == ReplyStage.Ask ? new Rect(yes, Line, YesWide, Row) : send);
        Middle(_plane, send); Middle(_again, send);
        // O texto anda com o balão; durante a virada, o balão ainda não tem a largura final.
        double shift = Stage == ReplyStage.Write && _t < Longest ? _a.Right - _mineWide : _a.Left;
        Box.Arrange(new Rect(shift, _a.Bottom - _mineHigh, _mineWide, _mineHigh));
        double under = Line + _mineHigh, note = _note.DesiredSize.Height;
        double nw = Math.Min(_note.DesiredSize.Width, w - 2 * Side);
        _note.Arrange(new Rect(w - Side - nw, under + (Stage switch { ReplyStage.Sent => 6, ReplyStage.Choose => 12, _ => 8 }), nw, note));
        double pw = _picks.DesiredSize.Width;
        _picks.Arrange(new Rect(w - Side - pw, under + 12 + note + 8, pw, 32));
        double aw = _app.DesiredSize.Width;
        _app.Arrange(new Rect(w - Side - aw, under + 8 + note + 10, aw, Row));
        return size;
    }

    // ---------------- Desenho ----------------

    protected override void OnRender(DrawingContext dc)
    {
        if (_said.Width > 2 && _said.Height > 2)
        {
            dc.DrawGeometry(TheirBrush, null, Shape(ctx => Goo.Body(ctx, _said, Curve, left: Point0)));
            if (_dots >= 0)
                for (int i = 0; i < 3; i++)
                {
                    double hop = Math.Max(0, Math.Sin((_dots - .08 - i * .07) * 15)), light = Math.Min(1, _dots * 8) * (1 - Ramp(_dots, DotsUntil - .02, DotsUntil + .06));
                    dc.PushOpacity(light * (.45 + .5 * hop));
                    dc.DrawEllipse(K.White, null, new Point(_said.Left + 16 + i * 11, _said.Bottom - _said.Height / 2 - 3.5 * hop), 3, 3);
                    dc.Pop();
                }
        }

        if (_b.Width <= 1 || _b.Height <= 1) return;
        bool ask = Stage == ReplyStage.Ask;
        if (_solo)
        {
            var only = ask ? _b : _a;
            var shape = Shape(ctx => Goo.Body(ctx, only, Curve, right: ask ? null : Mix(Curve, Point0, _tail)));
            dc.DrawGeometry(new SolidColorBrush(ask ? _cb : _ca), null, shape);
            if (Stage == ReplyStage.Sending) Shine(dc, shape, only);
            if (_flash > .004) { dc.PushOpacity(_flash); dc.DrawGeometry(K.White, null, shape); dc.Pop(); }
            if (_check > 0) Tick(dc);
            return;
        }
        double y = _b.Top + _b.Height / 2, r = Row / 2;
        bool joined = _age < 0;
        var goo = Shape(ctx =>
        {
            Goo.Body(ctx, _a, Curve, right: ask ? null : Mix(Curve, Point0, _tail));
            Goo.Body(ctx, _b, Curve);
            if (joined) Goo.Neck(ctx, _a.Right, _b.Left, y, r);
            else { Goo.Tip(ctx, _a.Right, y, r, 1, _age); Goo.Tip(ctx, _b.Left, y, r, -1, _age); }
        });
        // A cor passa de um para o outro dentro do pescoço.
        double soft = joined ? 6 * (1 - Math.Clamp((_b.Left - _a.Right) / Goo.Snap, 0, 1)) : 0;
        double from = Math.Min(_a.Right, _b.Left) - soft, to = Math.Max(_a.Right, _b.Left) + soft;
        Brush ink = _ca == _cb ? new SolidColorBrush(_ca) : new LinearGradientBrush(new GradientStopCollection { new(_ca, 0), new(_cb, 1) }, new Point(from, 0), new Point(to, 0)) { MappingMode = BrushMappingMode.Absolute };
        // Enviar sem texto espera apagado.
        bool idle = Stage == ReplyStage.Write && !HasText && !joined;
        dc.DrawGeometry(ink, null, goo);
        if (idle) { dc.PushOpacity(.5 * Ramp(_t, .56, .8)); dc.DrawEllipse(K.Ink, null, new Point(_b.Left + _b.Width / 2, y), _b.Width / 2 + .3, _b.Height / 2 + .3); dc.Pop(); }
        if (_rim > .01)
        {
            var ring = _a; ring.Inflate(-.5, -.5);
            dc.PushOpacity(_rim);
            dc.DrawRoundedRectangle(null, RimPen, ring, r, r);
            dc.Pop();
        }
    }

    static readonly Pen RimPen = Fixed(new Pen(Fixed(new SolidColorBrush(Color.FromRgb(0x3A, 0x3C, 0x47))), 1)),
        TickPen = Fixed(new Pen(Soft, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });

    static StreamGeometry Shape(Action<StreamGeometryContext> draw)
    {
        var g = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var ctx = g.Open()) draw(ctx);
        g.Freeze();
        return g;
    }

    static readonly Brush ShineBrush = Fixed(new LinearGradientBrush(new GradientStopCollection
        { new(Color.FromArgb(0, 0x9F, 0xFF, 0xC4), 0), new(Color.FromArgb(0x66, 0x9F, 0xFF, 0xC4), .5), new(Color.FromArgb(0, 0x9F, 0xFF, 0xC4), 1) }, 12));

    /// <summary>Enviando: uma luz atravessa o balão, da esquerda para a direita, até a resposta do WhatsApp.</summary>
    void Shine(DrawingContext dc, Geometry shape, Rect at)
    {
        double wide = Math.Max(90, at.Width * .5), u = _sweep / SweepTime % 1;
        dc.PushClip(shape);
        dc.DrawRectangle(ShineBrush, null, new Rect(at.Left - wide + (at.Width + 2 * wide) * u, at.Top, wide, at.Height));
        dc.Pop();
    }

    /// <summary>O visto se desenha ao lado de "Enviada".</summary>
    void Tick(DrawingContext dc)
    {
        double x = ActualWidth - Side - Math.Min(_note.DesiredSize.Width, ActualWidth) - 17, y = Line + _mineHigh + 6 + _note.DesiredSize.Height / 2;
        Point a = new(x, y + .5), b = new(x + 3.6, y + 4), c = new(x + 10.5, y - 4);
        double first = Math.Min(1, _check / .35), second = Ramp(_check, .35, 1);
        dc.DrawLine(TickPen, a, a + (b - a) * first);
        if (second > 0) dc.DrawLine(TickPen, b, b + (c - b) * second);
    }
}

/// <summary>O símbolo do WhatsApp: o balão com o telefone dentro. A forma é da marca; aqui só diz de onde veio a mensagem.</summary>
internal sealed class WhatsAppMark : FrameworkElement
{
    static Geometry Cut(string data) { var g = Geometry.Parse(data); g.Freeze(); return g; }
    static readonly Geometry
        Phone = Cut("M17.472 14.382c-.297-.149-1.758-.867-2.03-.967-.273-.099-.471-.148-.67.15-.197.297-.767.966-.94 1.164-.173.199-.347.223-.644.075-.297-.15-1.255-.463-2.39-1.475-.883-.788-1.48-1.761-1.653-2.059-.173-.297-.018-.458.13-.606.134-.133.298-.347.446-.52.149-.174.198-.298.298-.497.099-.198.05-.371-.025-.52-.075-.149-.669-1.612-.916-2.207-.242-.579-.487-.5-.669-.51-.173-.008-.371-.01-.57-.01-.198 0-.52.074-.792.372-.272.297-1.04 1.016-1.04 2.479 0 1.462 1.065 2.875 1.213 3.074.149.198 2.096 3.2 5.077 4.487.709.306 1.262.489 1.694.625.712.227 1.36.195 1.871.118.571-.085 1.758-.719 2.006-1.413.248-.694.248-1.289.173-1.413-.074-.124-.272-.198-.57-.347z"),
        Inside = Cut("M12.051 21.785h-.004a9.87 9.87 0 0 1 -5.031 -1.378l-.361-.214-3.741.982.998-3.648-.235-.374a9.86 9.86 0 0 1 -1.51 -5.26c.001-5.45 4.436-9.884 9.888-9.884 2.64 0 5.122 1.03 6.988 2.898a9.825 9.825 0 0 1 2.893 6.994c-.003 5.45-4.437 9.884-9.885 9.884z"),
        Outside = Cut("M20.464 3.488A11.815 11.815 0 0 0 12.05 0C5.495 0 .16 5.335.157 11.892c0 2.096.547 4.142 1.588 5.945L.057 24l6.305-1.654a11.882 11.882 0 0 0 5.683 1.448h.005c6.554 0 11.89-5.335 11.893-11.893a11.821 11.821 0 0 0 -3.48 -8.413z");
    static readonly Pen Cutout = MakePen();
    static readonly Brush Fill = MakeFill();
    static Pen MakePen() { var p = new Pen(K.Ink, 5.4) { LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }
    static Brush MakeFill() { var b = new SolidColorBrush(ChatCard.Green); b.Freeze(); return b; }

    protected override void OnRender(DrawingContext dc)
    {
        double k = Math.Min(ActualWidth, ActualHeight) / 24;
        if (k <= 0) return;
        dc.PushTransform(new ScaleTransform(k, k));
        dc.DrawGeometry(K.Ink, Cutout, Outside);
        dc.DrawGeometry(K.White, null, Outside);
        dc.DrawGeometry(Fill, null, Inside);
        dc.DrawGeometry(K.White, null, Phone);
        dc.Pop();
    }
}
