using System.Windows.Automation;
using Shapes = System.Windows.Shapes;

namespace TzOrbity;

/// <summary>
/// "E aí, Orb": ele em pessoa à esquerda (<see cref="OrbSphere"/>, que também é o botão do microfone); à direita, a conversa
/// ou, antes dela, sugestões que se fazem com um clique.
/// </summary>
public sealed class OrbPage : PageBase
{
    /// <summary>
    /// O que dá para pedir, por assunto. Cada assunto cabe inteiro na página, em até três linhas de cartões (<see cref="Pack"/>):
    /// frase curta ocupa meia linha, frase longa ou com explicação à vista ocupa uma.
    /// </summary>
    internal static readonly (string Icon, string Title, (string Said, string Note)[] Lines)[] Ideas =
    {
        ("monitor", "Monitores", new[]
        {
            ("diminuir o brilho", "depois, só \"mais\" ou \"menos\""), ("vai diminuindo o brilho", "e \"para\" quando estiver bom"),
            ("brilho do segundo monitor em trinta por cento", ""), ("brilho no máximo", ""), ("diminuir o contraste", "")
        }),
        ("music", "Som e música", new[]
        {
            ("volume em quarenta por cento", ""), ("mais baixo", "ou \"mais alto\""), ("silenciar", "e \"ativar o som\""),
            ("próxima música", "ou \"pausar o vídeo\""), ("o que está tocando", "")
        }),
        ("timer", "Tempo", new[]
        {
            ("timer de dez minutos", ""), ("timer de quarenta e cinco segundos", ""), ("cancelar o timer", ""), ("iniciar pomodoro", ""), ("que horas são", "")
        }),
        ("home", "Ilha", new[]
        {
            ("abrir o espelho", "ou outra seção"), ("abrir configurações", ""), ("não perturbar", ""), ("bebi água", ""), ("como está o tempo", "")
        }),
        ("zap", "Programas e atalhos", new[]
        {
            ("abrir…", "e o nome de um programa"), ("abrir…", "e o nome de um atalho seu"), ("rotina…", "e o nome de uma rotina salva")
        }),
        ("chat", "WhatsApp", new[]
        {
            ("enviar mensagem", "por voz ou escrito: o Orb pergunta para quem"), ("manda um oi pra Maria", "com o nome que está no seu WhatsApp"), ("manda mensagem pro João: chego às 8", ""), ("manda mensagem pra Ana", "o Orb pergunta o texto")
        }),
        ("bulb", "Com uma IA ligada", new[]
        {
            ("me lembra em meia hora", "peça do seu jeito"), ("quem inventou o avião", "tire dúvidas"), ("pesquisa o preço do dólar", "ache na internet"),
            ("", "Há opções grátis na página \"E aí, Orb\" das Configurações.")
        })
    };
    /// <summary>A cor de cada assunto, aqui e nas Configurações (<see cref="SettingsCards.Ink"/>).</summary>
    internal static readonly string[] Inks = { "violet", "pink", "orange", "blue", "sky", "accent", "orange" };
    internal static int Topic = -1;      // -1 = "Para agora"; o assunto aberto continua o mesmo ao voltar para a página

    /// <summary>Mandar mensagem e falar com a IA pedem o texto da pessoa: o clique só escreve o começo na caixa.</summary>
    static bool Writes(string icon, string said) => said.EndsWith('…') || icon is "chat" or "bulb";

    /// <summary>O que faz sentido pedir agora: o que está tocando ou contando vem antes, depois a hora do dia.</summary>
    internal static List<(string Icon, string Said)> ForNow(DateTime now, bool media, bool playing, bool timer, bool pomodoro, bool video = false, bool next = true)
    {
        var some = new List<(string, string)>();
        bool night = now.Hour is >= 18 or < 6, work = now.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && now.Hour is >= 8 and < 18;
        if (media && playing)
        {
            if (next) some.Add(("music", video ? "próximo vídeo" : "próxima música"));
            some.Add(("music", video ? "pausar o vídeo" : "pausar a música"));
        }
        else if (media) some.Add(("music", video ? "continuar o vídeo" : "tocar música"));
        if (timer) some.Add(("timer", "cancelar o timer"));
        if (pomodoro) some.Add(("timer", "parar o pomodoro"));
        if (now.Hour is >= 5 and < 12) some.Add(("home", "como está o tempo"));
        if (work && !pomodoro) some.Add(("timer", "iniciar pomodoro"));
        some.Add(("monitor", night ? "diminuir o brilho" : "aumentar o brilho"));
        if (!timer) some.Add(("timer", "timer de dez minutos"));
        some.Add(("home", "bebi água"));
        if (night) some.Add(("home", "não perturbar"));
        some.Add(("music", "mais baixo"));
        some.Add(("home", "abrir o espelho"));
        some.Add(("home", "abrir configurações"));
        return some.Take(6).ToList();
    }

    static List<(string Icon, string Said)> ForNow() => ForNow(DateTime.Now, Svc.Media.HasSession, Svc.Media.Playing, Svc.Focus.Timer.Running, Svc.Focus.Pomo.Running, Svc.Media.Watching, Svc.Media.CanNext);

    internal static string Hello(int hour) => hour switch { >= 5 and < 12 => "Bom dia! Por onde começamos?", >= 12 and < 18 => "Boa tarde! O que vamos fazer?", _ => "Boa noite! Precisa de algo?" };

    /// <summary>Encaixa os cartões em duas colunas: o longo toma a linha, os curtos se juntam em pares e o que sobra se estica.</summary>
    internal static (int Row, int Col, int Span)[] Pack(IReadOnlyList<bool> wide)
    {
        var at = new (int Row, int Col, int Span)[wide.Count];
        int rows = 0, half = -1;
        for (int i = 0; i < at.Length; i++)
        {
            if (wide[i]) at[i] = (rows++, 0, 2);
            else if (half >= 0) { at[i] = (at[half].Row, 1, 1); half = -1; }
            else { at[i] = (rows++, 0, 1); half = i; }
        }
        if (half >= 0) at[half].Span = 2;
        return at;
    }

    static Brush InkOf(string icon) => SettingsCards.Ink(Inks[Math.Max(0, Array.FindIndex(Ideas, i => i.Icon == icon))]);

    readonly AyaHeader _header = AyaKit.Header("orb", "E aí, Orb");
    readonly StackPanel _talk = new();                      // a conversa
    readonly ScrollViewer _talkScroll;
    readonly Grid _sent = K.Cols("auto", "*", "auto");
    readonly Border _sentBar;
    readonly TextBlock _sentText = K.T("", 13, K.Fg, true);
    readonly StackPanel _picks = new() { Orientation = Orientation.Horizontal };
    readonly ScrollViewer _picksRow;
    readonly TextBox _input = K.SlimBox("O que você quer fazer?");
    readonly Button _go, _new;
    OrbTurn? _seen;                  // a faixa de "enviada" que a pessoa já fechou
    string _drawn = "";
    bool _busy, _typed;
    readonly Grid _ideas = new();
    readonly Grid _tiles = new() { VerticalAlignment = VerticalAlignment.Top };
    readonly ScrollViewer _scroll;
    readonly TextBlock _hello = K.T("", 17, K.Fg, true);
    readonly (Button Pill, IconHost Icon, TextBlock Name, Brush Ink)[] _topics;
    bool _narrow;
    readonly Grid _help = K.Cols("*", "auto");
    readonly TextBlock _helpText = K.T("", 14, K.Fg, true), _helpNote = K.T("", 12, K.Dim);
    readonly Border _helpAction = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly OrbSphere _orb = new();
    readonly TextBlock _title = K.T("", 15, K.Fg, true), _sub = K.T("", 12, K.Dim);
    readonly SwitchToggle _always = new SwitchToggle { VerticalAlignment = VerticalAlignment.Center }.Named("Escutar sempre");
    readonly Button _mic;
    readonly StackPanel _side;
    readonly Grid _main = new();
    bool? _awake;
    OrbTurn? _reacted;               // a última resposta a que os olhos reagiram
    readonly Button _teach;
    bool _active;
    (SpeechFix Fix, bool Installing)? _action;

    public OrbPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        _header.Margin = new Thickness(0, 0, 0, K.Gap / 2);
        Root.Children.Add(_header);

        // A esfera é o botão: tocar nela é falar com ele.
        _mic = new Button { Style = K.Ghost, Width = OrbSphere.Size, Height = OrbSphere.Size, Padding = default, Background = K.Clear, Tag = new CornerRadius(OrbSphere.Size / 2), Content = _orb, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Center };
        FK.Accessible(_mic, "Falar com o Orb");
        Interaction.Press(_mic);
        _mic.Click += (_, _) => { if (_active) Svc.Orb.Talk(); };

        // O mesmo interruptor de antes, numa cápsula só.
        var row = K.Cols("*", "auto");
        var label = K.T("Escutar sempre", 12.8, K.Fg);
        row.Children.Add(label.Vc());
        row.Children.Add(_always.At(col: 1).M(10, 0, 0, 0));
        var always = new Border
        {
            Height = 34, CornerRadius = new CornerRadius(17), Background = K.Card, BorderBrush = K.Stroke, BorderThickness = new Thickness(1), Padding = new Thickness(14, 0, 6, 0),
            HorizontalAlignment = HorizontalAlignment.Center, Child = row, ToolTip = "Deixa o microfone aberto esperando \"E aí, Orb\". O chamado é reconhecido neste PC."
        };
        _always.SnapTo(Settings.Current.OrbAlways);
        _always.Toggled += on => { Settings.Current.OrbAlways = on; Settings.Apply(SettingsChange.Behavior); };

        _title.TextAlignment = _sub.TextAlignment = TextAlignment.Center;
        _title.TextTrimming = _sub.TextTrimming = TextTrimming.CharacterEllipsis;
        _side = new StackPanel { Width = 196, VerticalAlignment = VerticalAlignment.Center };
        _side.Children.Add(_mic.M(0, OrbSphere.Spill, 0, OrbSphere.Spill));
        _side.Children.Add(_title);
        // Só aparece para quem deixa o microfone aberto e ainda não ensinou a voz, no lugar da segunda linha.
        _teach = AyaKit.Pill("Ensinar minha voz", () => { IslandWindow.Instance?.Collapse(); Svc.Orb.Teach(); }, K.Accent, null, 24, 12, 12);
        _teach.HorizontalAlignment = HorizontalAlignment.Center;
        _teach.ToolTip = "O Orb aprende como você diz \"E aí, Orb\": ouve melhor e não ativa sozinho.";
        var second = new Grid { Height = 24 };
        second.Children.Add(_sub.Vc());
        second.Children.Add(_teach);
        _side.Children.Add(second.M(0, 2, 0, 0));
        _side.Children.Add(always.M(0, 8, 0, 0));

        foreach (string height in new[] { "auto", "auto", "*" }) _ideas.RowDefinitions.Add(new RowDefinition { Height = K.GL(height) });
        _hello.TextTrimming = TextTrimming.CharacterEllipsis;
        _ideas.Children.Add(_hello);
        var picks = new StackPanel { Orientation = Orientation.Horizontal };
        _topics = Ideas.Select((idea, i) => (idea.Icon, idea.Title, Ink: SettingsCards.Ink(Inks[i]))).Prepend((Icon: "sparkle", Title: "Para agora", Ink: K.Accent)).Select((topic, i) =>
        {
            var icon = Ico.Make(topic.Icon, 15, K.Dim, 1.8);
            var name = K.Lbl(topic.Title, 12, topic.Ink, true).M(7, 0, 2, 0);
            var face = new StackPanel { Orientation = Orientation.Horizontal };
            face.Children.Add(icon.Vc());
            face.Children.Add(name);
            var pill = new Button { Style = K.Ghost, Height = 28, MinWidth = 28, Padding = new Thickness(6.5, 0, 6.5, 0), Tag = new CornerRadius(14), Content = face, ToolTip = topic.Title, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 3, 0) };
            FK.Accessible(pill, topic.Title);
            Interaction.Press(pill);
            pill.Click += (_, _) => ShowTopic(i - 1, true);
            picks.Children.Add(pill);
            return (pill, icon, name, topic.Ink);
        }).ToArray();
        _ideas.Children.Add(Sideways(picks).At(row: 1).M(-6, 8, 0, 0));
        // Sem faixa de rolagem: só rola se a ilha estiver bem menor que o normal.
        _scroll = K.Scroll(_tiles, edgeFade: false);
        _ideas.Children.Add(_scroll.At(row: 2).M(0, 8, 0, 0));
        ShowTopic(Topic);
        _ideas.SizeChanged += (_, e) => { bool narrow = e.NewSize.Width < 300; if (narrow != _narrow) { _narrow = narrow; Greet(); ShowTopic(Topic); } };

        // Problema que o usuário consegue resolver: ocupa o cartão, com o botão que resolve.
        _helpText.TextWrapping = _helpNote.TextWrapping = TextWrapping.Wrap;
        _help.VerticalAlignment = VerticalAlignment.Center;
        var problem = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        problem.Children.Add(_helpText);
        problem.Children.Add(_helpNote.M(0, 4, 0, 0));
        _help.Children.Add(problem);
        _help.Children.Add(_helpAction.At(col: 1).M(16, 0, 0, 0));

        _talkScroll = K.Scroll(_talk, edgeFade: false);
        // A faixa "Enviada para…" encolhe a conversa: a última fala continua à vista.
        _talkScroll.SizeChanged += (_, _) => _talkScroll.ScrollToEnd();
        AutomationProperties.SetLiveSetting(_talk, AutomationLiveSetting.Polite);

        _sent.Children.Add(Ico.Make("check", 16, K.Accent, 2.2).Vc());
        _sentText.TextTrimming = TextTrimming.CharacterEllipsis;
        _sent.Children.Add(_sentText.Vc().At(col: 1).M(10, 0, 8, 0));
        _sent.Children.Add(AyaKit.Circle("x", "Fechar aviso", () => { _seen = Svc.Orb.Turns.LastOrDefault(); Sync(); }, 22, K.Clear, K.Dim, 12).At(col: 2));
        _sentBar = new Border
        {
            Background = K.AccentSoft, BorderBrush = AyaKit.Soft(K.Accent, 0x60), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 5, 6, 5), Child = _sent
        };

        _picksRow = Sideways(_picks);

        _input.Height = 40;
        _input.FontSize = K.Snap(13);
        _input.Padding = new Thickness(14, 0, 44, 0);
        _input.MaxLength = WhatsApp.MaxText + 100;
        AutomationProperties.SetName(_input, "Escrever para o Orb");
        _input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; if (!e.IsRepeat) Send(); } };
        _go = AyaKit.Circle("send", "Enviar", () => { if (Svc.Orb.Busy) Svc.Orb.Cancel(); else Send(); }, 30, K.Accent, Brushes.Black, 15);
        _go.HorizontalAlignment = HorizontalAlignment.Right;
        _go.Margin = new Thickness(0, 0, 4, 0);
        _new = AyaKit.Circle("plus", "Nova conversa", () => { Svc.Orb.NewChat(); _input.Focus(); }, 30, K.CardStrong, K.Dim, 14);
        var write = K.Cols("auto", "*");
        write.Children.Add(_new.M(0, 0, 8, 0));
        var box = new Grid();
        box.Children.Add(_input);
        box.Children.Add(_go);
        write.Children.Add(box.At(col: 1));

        var body = _main;
        foreach (string height in new[] { "auto", "*", "auto", "auto" }) body.RowDefinitions.Add(new RowDefinition { Height = K.GL(height) });
        body.Children.Add(_sentBar.M(0, 0, 0, 8));
        body.Children.Add(_ideas.At(row: 1));
        body.Children.Add(_talkScroll.At(row: 1));
        body.Children.Add(_help.At(row: 1));
        body.Children.Add(_picksRow.At(row: 2).M(0, 8, 0, 0));
        body.Children.Add(write.At(row: 3).M(0, 10, 0, 0));

        var columns = K.Cols("auto", "*");
        columns.Children.Add(_side);
        columns.Children.Add(_main.At(col: 1).M(K.Gap, 0, 4, 2));
        Root.Children.Add(columns.At(row: 1));
        Root.SizeChanged += (_, e) => _header.ShowDate(e.NewSize.Width >= 460);
        Root.Background = K.Clear;       // o olhar segue o mouse também nos vãos
        Root.PreviewMouseMove += (_, e) => { if (_active) _orb.Look(e.GetPosition(_orb)); };
    }

    /// <summary>Uma fileira que rola para os lados com a roda, sem barra.</summary>
    static ScrollViewer Sideways(UIElement content)
    {
        var row = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        return SmoothScroll.Attach(row, sideways: true);
    }

    void Greet()
    {
        string hello = Hello(DateTime.Now.Hour);
        _hello.Text = _narrow ? hello[..(hello.IndexOf('!') + 1)] : hello;
    }

    void ShowTopic(int index, bool picked = false)
    {
        Topic = Math.Clamp(index, -1, Ideas.Length - 1);
        for (int i = 0; i < _topics.Length; i++)
        {
            var (pill, icon, name, ink) = _topics[i];
            bool on = i == Topic + 1;
            pill.Background = on ? AyaKit.Soft(ink) : K.Clear;
            icon.Stroke = on ? ink : K.Dim;
            name.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetItemStatus(pill, on ? "aberto" : "");
            if (on && picked) pill.BringIntoView();
        }
        _tiles.Children.Clear();
        _tiles.RowDefinitions.Clear();
        _tiles.ColumnDefinitions.Clear();
        var lines = Topic < 0 ? ForNow().Select(n => (n.Icon, n.Said, Note: "")).ToArray() : Ideas[Topic].Lines.Select(l => (Ideas[Topic].Icon, l.Said, l.Note)).ToArray();
        var at = Pack(lines.Select(l => _narrow || l.Said.Length is 0 or > 24 || l.Said.EndsWith('…') || l.Icon == "chat" || l.Said.Length > 22 && l.Icon == "bulb").ToArray());
        for (int i = 0; i < 2; i++) _tiles.ColumnDefinitions.Add(new ColumnDefinition { Width = K.GL("*") });
        for (int i = 0; i < lines.Length; i++)
        {
            while (_tiles.RowDefinitions.Count <= at[i].Row) _tiles.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var tile = Tile(lines[i].Icon, lines[i].Said, lines[i].Note, at[i].Span == 2);
            // Vão de 6 entre os cartões, sem sobra nas bordas.
            tile.Margin = new Thickness(at[i].Col == 1 ? 3 : 0, at[i].Row > 0 ? 6 : 0, at[i] is { Col: 0, Span: 1 } ? 3 : 0, 0);
            _tiles.Children.Add(tile.At(at[i].Row, at[i].Col, 1, at[i].Span));
            if (picked && MotionOn) K.FadeIn(tile, i * 28, 8);
        }
        _scroll.ScrollToTop();
    }

    /// <summary>Uma sugestão. O clique faz na hora; se falta o texto da pessoa (lápis), escreve o começo na caixa.</summary>
    FrameworkElement Tile(string icon, string said, string note, bool wide)
    {
        var words = new TextBlock { FontFamily = K.Font, FontSize = K.Snap(12.8), Foreground = K.Fg, TextTrimming = TextTrimming.CharacterEllipsis };
        if (said.Length == 0) { words.Text = note; words.Foreground = K.Dim; words.FontSize = K.Snap(12); words.TextWrapping = TextWrapping.Wrap; return words.M(2, 0, 0, 0); }
        bool writes = Writes(icon, said);
        words.Inlines.Add(new System.Windows.Documents.Run(char.ToUpper(said[0], AyaKit.Pt) + said[1..]));
        if (wide && note.Length > 0) words.Inlines.Add(new System.Windows.Documents.Run("  " + note) { Foreground = K.Dim, FontSize = K.Snap(12) });
        var ink = InkOf(icon);
        var face = K.Cols("auto", "*", "auto");
        face.Children.Add(Ico.Make(icon, 15, ink, 1.8).Vc());
        face.Children.Add(words.Vc().At(col: 1).M(8, 0, 0, 0));
        if (writes && wide) face.Children.Add(Ico.Make("pen", 12, K.Faint, 1.8).Vc().At(col: 2));
        var tile = new Button
        {
            Style = K.Ghost, Height = 34, Padding = default, Tag = new CornerRadius(12), Background = K.Card, BorderBrush = K.Stroke, BorderThickness = new Thickness(1), Content = face, Cursor = Cursors.Hand,
            ToolTip = (writes ? "Escrever na caixa" : "Fazer agora") + (note.Length > 0 && !wide ? $" ({note})" : "")
        };
        // O modelo do botão centraliza o conteúdo: a largura vem do próprio cartão.
        tile.SizeChanged += (_, e) => face.Width = Math.Max(0, e.NewSize.Width - 22);
        FK.Accessible(tile, (writes ? "Escrever: " : "Pedir: ") + said);
        Interaction.Press(tile, .97);
        string start = said.EndsWith('…') ? said[..^1] + " " : said;
        tile.Click += (_, _) => { if (writes) Write(start); else Ask(said); };
        return tile;
    }

    async void Ask(string said)
    {
        if (Svc.Orb.Busy) return;
        // O cartão some com a resposta: quem está no teclado continua na caixa.
        if (_main.IsKeyboardFocusWithin) Write("");
        await Svc.Orb.WriteAsync(said);
    }

    /// <summary>Põe o cursor na caixa, com o começo de um pedido já escrito.</summary>
    public void Write(string start)
    {
        if (start.Length > 0) _input.Text = start;
        _input.Focus();
        Keyboard.Focus(_input);
        _input.CaretIndex = _input.Text.Length;
    }

    async void Send()
    {
        string text = _input.Text.Trim();
        if (text.Length == 0 || Svc.Orb.Busy) return;
        _input.Text = "";
        _typed = true;
        await Svc.Orb.WriteAsync(text);
    }

    public override bool KeepOpen => Svc.Orb.Awake || Svc.Orb.Busy;

    public override IEnumerable<FrameworkElement> RevealTargets => new FrameworkElement[] { _header, _side, _main };

    public override void Shown()
    {
        if (_active) return;
        _active = true;
        _header.Start();
        Settings.ChangedKind += OnSettingsChanged;
        Svc.Orb.Changed += Sync;
        Svc.Orb.Expire();
        Greet();
        if (Topic < 0) ShowTopic(Topic);
        _reacted = Svc.Orb.Turns.LastOrDefault();
        _orb.Greet();
        _always.SnapTo(Settings.Current.OrbAlways);
        Sync();
        if (IslandWindow.Instance?.RenderOnly != true && !Settings.Ephemeral) _ = Svc.Orb.PrepareAsync();
    }

    public override void Hidden()
    {
        if (!_active) return;
        _active = false;
        _header.Stop();
        Settings.ChangedKind -= OnSettingsChanged;
        Svc.Orb.Changed -= Sync;
        _orb.Rest();
        Svc.Orb.Forget();
    }

    void OnSettingsChanged(SettingsChange kind)
    {
        if ((kind & (SettingsChange.Motion | SettingsChange.Behavior)) != 0) Sync();
    }

    void Sync()
    {
        if (!_active) return;
        var orb = Svc.Orb;
        // Sem microfone ainda dá para escrever: com a conversa começada, ela fica no lugar do aviso.
        bool talk = orb.Turns.Count > 0, help = orb.Error != null && !talk;
        if (help) SyncHelp(orb);
        _help.Visibility = help ? Visibility.Visible : Visibility.Collapsed;
        _talkScroll.Visibility = talk ? Visibility.Visible : Visibility.Collapsed;
        _ideas.Visibility = help || talk ? Visibility.Collapsed : Visibility.Visible;
        _new.Visibility = talk ? Visibility.Visible : Visibility.Collapsed;
        SyncTalk(orb);

        (_title.Text, _sub.Text) = Words(orb);
        _title.Foreground = orb.Awake || orb.Busy ? K.Accent : K.Fg;
        if (_awake != orb.Awake)
        {
            _awake = orb.Awake;
            string action = orb.Awake ? "Parar de falar com o Orb" : "Falar com o Orb";
            _mic.ToolTip = action;
            AutomationProperties.SetName(_mic, action);
        }
        _orb.Set(orb.Preparing ? OrbMood.Waking : orb.Mood == OrbMood.None && orb.Awake && orb.Listening ? OrbMood.Waiting : orb.Mood, orb.Listening);
        if (orb.Turns.LastOrDefault() is { Title.Length: > 0 } turn && !orb.Busy && !ReferenceEquals(turn, _reacted)) { _reacted = turn; _orb.Act(OrbActs.For(turn.Title, turn.Sent)); }
        _always.IsOn = Settings.Current.OrbAlways;
        _teach.Visibility = Settings.Current.OrbAlways && !orb.Knows && orb.Error == null && !orb.Awake && !orb.Busy ? Visibility.Visible : Visibility.Collapsed;
        _sub.Visibility = _teach.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>O que ele está fazendo e, embaixo, o que a pessoa pode fazer.</summary>
    static (string Title, string Sub) Words(OrbService orb)
    {
        const string stop = "Toque nele para parar";
        string key = Settings.Current.OrbHotkey;
        if (orb.Preparing) return ("Preparando…", "Na primeira vez demora um pouco");
        if (orb.Sending) return ("Enviando…", "");
        if (orb.Thinking) return ("Pensando…", "");
        if (orb.Mood == OrbMood.Working) return ("Fazendo…", "");
        if (orb.Speaking || orb.Attentive && orb.Brief) return ("Ouvindo…", stop);
        if (orb.Attentive) return ("Pode falar", stop);
        if (orb.Answering) return ("Pronto", "");
        if (orb.Awake) return orb.Listening ? ("Quer mais algo?", stop) : ("Iniciando…", "");
        if (orb.Listening) return ("Diga \"E aí, Orb\"", "ou toque nele e fale");
        return ("Toque e fale", key.Length > 0 ? "ou aperte " + key : "ou escreva ao lado");
    }

    void SyncTalk(OrbService orb)
    {
        var last = orb.Turns.LastOrDefault();
        bool sent = last is { Sent: true } && !ReferenceEquals(last, _seen);
        _sentBar.Visibility = sent ? Visibility.Visible : Visibility.Collapsed;
        if (sent) _sentText.Text = last!.Title.Replace("Mensagem enviada", "Enviada");

        if (_busy != orb.Busy)
        {
            _busy = orb.Busy;
            _go.Content = Ico.Make(_busy ? "x" : "send", 15, Brushes.Black, 1.8);
            _go.ToolTip = _busy ? "Cancelar" : "Enviar";
            AutomationProperties.SetName(_go, _busy ? "Cancelar" : "Enviar");
            // O WhatsApp pegou o teclado por um instante: a caixa volta a ter o cursor de quem estava escrevendo.
            if (!_busy && _typed) { _typed = false; Root.Dispatcher.InvokeAsync(() => { if (_active && Root.IsVisible) Write(""); }, DispatcherPriority.Background); }
        }
        _input.Tag = orb.Pending switch
        {
            null => "O que você quer fazer?",
            { Options.Count: > 0 } => "Ou escreva o nome completo",
            { Confirm: true } => "Ou escreva outro pedido",
            { Who.Length: 0 } => "Nome da pessoa",
            var p => "Mensagem para " + p.Who
        };

        string drawn = string.Join('\n', orb.Turns.Select(t => $"{t.You}|{t.Title}|{t.Text}|{t.Generated}")) + "\n" + string.Join('|', orb.Pending?.Options ?? Array.Empty<string>()) + $"\n{sent}|{orb.Busy}|{orb.Pending != null}|{orb.Pending?.Confirm}";
        if (drawn == _drawn) return;
        _drawn = drawn;
        _talk.Children.Clear();
        foreach (var turn in orb.Turns)
        {
            if (turn.You.Length > 0) _talk.Children.Add(Bubble(turn.You, "", true));
            if (turn.Title.Length == 0) continue;
            // O que já está na faixa ou é só o nome do Orb não se repete.
            bool plain = turn.Text.Length > 0 && (turn.Title == "Orb" || turn.Sent);
            var said = Bubble(plain ? turn.Text : turn.Title, plain ? "" : turn.Text, false);
            _talk.Children.Add(turn.Generated ? Reportable(said) : said);
        }
        if (MotionOn && _talk.Children.Count > _bubbles && _bubbles > 0) K.FadeIn(_talk.Children[^1], 0, 8);
        _bubbles = _talk.Children.Count;
        _picks.Children.Clear();
        foreach (string row in orb.Pending?.Options ?? Array.Empty<string>())
        {
            var pick = AyaKit.Pill(WhatsApp.Short(row, 28), () => _ = Svc.Orb.ChooseAsync(row), K.Fg, K.CardStrong, 28, 12, 12);
            pick.ToolTip = row;
            _picks.Children.Add(pick.M(0, 0, 6, 0));
        }
        if (orb.Pending is { Confirm: true })
        {
            _picks.Children.Add(AyaKit.Pill("Enviar", () => _ = Svc.Orb.ConfirmAsync(), Brushes.Black, K.Accent, 28, 12, 14).M(0, 0, 6, 0));
            _picks.Children.Add(AyaKit.Pill("Não enviar", () => Svc.Orb.Refuse(), K.Fg, K.CardStrong, 28, 12, 12));
        }
        // Respondeu: o próximo pedido já está ali, a um clique.
        if (orb.Turns.Count > 0 && orb.Pending == null && !orb.Busy && !sent)
            foreach (var (icon, said) in ForNow().Where(n => n.Said != orb.Turns[^1].You).Take(4))
                _picks.Children.Add(AyaKit.Pill(char.ToUpper(said[0], AyaKit.Pt) + said[1..], () => Ask(said), InkOf(icon), null, 28, 12, 12).M(0, 0, 6, 0));
        _picksRow.Visibility = _picks.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Root.Dispatcher.InvokeAsync(_talkScroll.ScrollToEnd, DispatcherPriority.Loaded);
    }

    int _bubbles;

    /// <summary>Uma fala: a da pessoa à direita, na cor de acento; a do Orb à esquerda.</summary>
    static Border Bubble(string text, string note, bool mine)
    {
        var said = new TextBlock { FontFamily = K.Font, FontSize = K.Snap(12.8), Foreground = K.Fg, TextWrapping = TextWrapping.Wrap };
        said.Inlines.Add(new System.Windows.Documents.Run(text));
        if (note.Length > 0) said.Inlines.Add(new System.Windows.Documents.Run("  " + note) { Foreground = K.Dim });
        var bubble = new Border
        {
            Child = said, Padding = new Thickness(12, 6, 12, 7), Margin = new Thickness(mine ? 48 : 0, 0, mine ? 0 : 48, 6),
            Background = mine ? K.AccentSoft : K.CardStrong, CornerRadius = mine ? new CornerRadius(14, 14, 4, 14) : new CornerRadius(14, 14, 14, 4),
            HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left
        };
        // Sem os lados, quem ouve a tela precisa saber quem falou.
        AutomationProperties.SetName(said, (mine ? "Você: " : "Orb: ") + text + (note.Length > 0 ? ". " + note : ""));
        return bubble;
    }

    /// <summary>A resposta escrita por uma IA leva, ao lado, o botão que avisa quem faz o app.</summary>
    internal static Grid Reportable(Border said)
    {
        said.Margin = new Thickness(0, 0, 0, 6);
        var row = K.Cols("auto", "auto");
        row.HorizontalAlignment = HorizontalAlignment.Left;
        // A coluna "auto" não quebra o texto sozinha: a largura vem da conversa, menos o botão.
        row.SizeChanged += (_, _) => Fit();
        row.Loaded += (_, _) => Fit();
        row.Children.Add(said);
        var flag = AyaKit.Circle("flag", "Avisar sobre esta resposta da IA", ReportAnswer, 24, Brushes.Transparent, K.Dim, 13);
        flag.VerticalAlignment = VerticalAlignment.Bottom;
        row.Children.Add(flag.M(6, 0, 0, 7).At(col: 1));
        return row;

        void Fit() { if (row.Parent is FrameworkElement { ActualWidth: > 80 } talk) said.MaxWidth = talk.ActualWidth - 48; }
    }

    internal static void ReportAnswer()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Diagnostics.AiReportUrl()) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) { Log.Write(e); }
    }

    void SyncHelp(OrbService orb)
    {
        _helpText.Text = orb.Installing ? "O Windows está instalando o pacote de fala" : orb.Error!;
        _helpNote.Text = orb.Fix switch
        {
            SpeechFix.InstallLanguage when orb.Installing => "Leva alguns minutos. Acompanhe na janela que abriu.",
            SpeechFix.InstallLanguage => "O download é do próprio Windows e pede permissão de administrador.",
            SpeechFix.SpeechPrivacy => "Ligue \"Reconhecimento de fala online\" e toque no microfone de novo.",
            SpeechFix.Microphone => "Libere o microfone para aplicativos da área de trabalho e toque no microfone de novo.",
            _ => ""
        };
        _helpNote.Visibility = _helpNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_action == (orb.Fix, orb.Installing)) return;
        _action = (orb.Fix, orb.Installing);
        _helpAction.Child = orb.Installing ? null : orb.Fix switch
        {
            SpeechFix.InstallLanguage => AyaKit.Pill("Instalar", () => _ = Svc.Orb.InstallLanguageAsync(), K.Accent),
            SpeechFix.SpeechPrivacy => AyaKit.Pill("Abrir ajuste", () => OpenWindowsSettings("privacy-speech"), K.Accent),
            SpeechFix.Microphone => AyaKit.Pill("Abrir ajuste", () => OpenWindowsSettings("privacy-microphone"), K.Accent),
            _ => null
        };
    }

    static void OpenWindowsSettings(string page)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:" + page) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) { Log.Write(e); }
    }
}
