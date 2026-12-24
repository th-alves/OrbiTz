using System.Windows.Automation;
using Shapes = System.Windows.Shapes;

namespace OrbiTz;

/// <summary>
/// "E aí, Orb": o microfone e a escuta à esquerda; à direita, a conversa por texto ou, antes dela, o que dá para pedir.
/// </summary>
public sealed class OrbPage : PageBase
{
    /// <summary>
    /// O que dá para pedir, por assunto. Cada assunto cabe inteiro no cartão: a lista corrida de antes precisava rolar, e
    /// a faixa da rolagem cobria metade das linhas.
    /// </summary>
    internal static readonly (string Icon, string Title, (string Said, string Note)[] Lines)[] Ideas =
    {
        ("monitor", "Monitores", new[]
        {
            ("diminuir o brilho", "depois, só \"mais\" ou \"menos\""), ("vai diminuindo o brilho", "e \"para\" quando estiver bom"),
            ("brilho do segundo monitor em trinta por cento", ""), ("aumentar o brilho do notebook", ""), ("diminuir o contraste do monitor externo", "")
        }),
        ("music", "Som e música", new[]
        {
            ("volume em quarenta por cento", ""), ("mais baixo", "ou \"mais alto\""), ("silenciar", "e \"ativar o som\""),
            ("próxima música", "ou \"pausar\""), ("o que está tocando", "")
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
            ("manda um oi pra Maria", "a ilha envia e confirma"), ("manda mensagem pro João: chego às 8", ""), ("manda mensagem pra Ana", "o Orb pergunta o texto"),
            ("", "Use o nome como está no seu WhatsApp. Por voz, dá 5 segundos para cancelar.")
        }),
        ("bulb", "Com uma IA ligada", new[]
        {
            ("me lembra em meia hora", "peça do seu jeito"), ("quem inventou o avião", "tire dúvidas"), ("pesquisa o preço do dólar", "ache na internet"),
            ("", "Há opções grátis na página \"E aí, Orb\" das Configurações.")
        })
    };
    internal static int Topic;      // o assunto aberto continua o mesmo ao voltar para a página

    readonly AyaHeader _header = AyaKit.Header("mic", "E aí, Orb");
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
    readonly StackPanel _lines = new();
    readonly ScrollViewer _scroll;
    readonly TextBlock _topicName = K.T("", 13, K.Fg, true);
    readonly Button[] _topics;
    readonly Grid _help = K.Cols("*", "auto");
    readonly TextBlock _helpText = K.T("", 14, K.Fg, true), _helpNote = K.T("", 12, K.Dim);
    readonly Border _helpAction = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly Border _tag = new() { HorizontalAlignment = HorizontalAlignment.Center };
    readonly Shapes.Ellipse _ring = new() { Width = 64, Height = 64, IsHitTestVisible = false };
    readonly VoiceWave _left = new(true), _right = new(false);
    readonly SwitchToggle _always = new SwitchToggle { VerticalAlignment = VerticalAlignment.Center }.Named("Escutar sempre");
    readonly Button _mic;
    readonly StackPanel _side;
    readonly Border _card;
    string _state = "";
    bool? _awake;
    readonly Button _teach;
    bool _active;
    (SpeechFix Fix, bool Installing)? _action;

    public OrbPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        _header.Margin = new Thickness(0, 0, 0, K.Gap / 2);
        Root.Children.Add(_header);

        _mic = FK.RoundButton(Ico.Make("mic", 22, K.Fg, 1.8), "Falar com o Orb", () => { if (_active) Svc.Orb.Talk(); }, 52, K.CardStrong);
        var micHost = new Grid { Width = 64, Height = 64, Margin = new Thickness(8, 0, 8, 0) };
        micHost.Children.Add(_ring);
        micHost.Children.Add(_mic);
        var voice = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        voice.Children.Add(_left.Vc());
        voice.Children.Add(micHost);
        voice.Children.Add(_right.Vc());

        static Grid Choice(string name, string tip, SwitchToggle toggle)
        {
            var row = K.Cols("*", "auto");
            row.Width = 190;
            row.HorizontalAlignment = HorizontalAlignment.Center;
            row.Background = K.Clear;
            row.ToolTip = tip;
            var label = K.T(name, 13, K.Fg);
            label.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(label);
            row.Children.Add(toggle.At(col: 1));
            return row;
        }
        var always = Choice("Escutar sempre", "Deixa o microfone aberto esperando \"E aí, Orb\". O chamado é reconhecido neste PC.", _always);
        _always.SnapTo(Settings.Current.OrbAlways);
        _always.Toggled += on => { Settings.Current.OrbAlways = on; Settings.Apply(SettingsChange.Behavior); };

        _side = new StackPanel { Width = 244, VerticalAlignment = VerticalAlignment.Center };
        _side.Children.Add(voice);
        _side.Children.Add(_tag.M(0, 4, 0, 0));
        _side.Children.Add(always.M(0, 10, 0, 0));
        // Só aparece para quem deixa o microfone aberto e ainda não ensinou a voz.
        _teach = SettingsUi.MakeButton("Ensinar minha voz", () => { IslandWindow.Instance?.Collapse(); Svc.Orb.Teach(); });
        _teach.HorizontalAlignment = HorizontalAlignment.Center;
        _teach.ToolTip = "O Orb aprende como você diz \"E aí, Orb\": ouve melhor e não ativa sozinho.";
        _side.Children.Add(_teach.M(0, 10, 0, 0));

        _ideas.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _ideas.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        var head = K.Cols("*", "auto");
        _topicName.VerticalAlignment = VerticalAlignment.Center;
        _topicName.TextTrimming = TextTrimming.CharacterEllipsis;
        head.Children.Add(_topicName);
        var picks = new StackPanel { Orientation = Orientation.Horizontal };
        _topics = Ideas.Select((idea, i) =>
        {
            var pick = FK.RoundButton(Ico.Make(idea.Icon, 15, K.Fg, 1.8), idea.Title, () => ShowTopic(i), 28, K.Clear);
            pick.Margin = new Thickness(2, 0, 0, 0);
            picks.Children.Add(pick);
            return pick;
        }).ToArray();
        head.Children.Add(picks.At(col: 1));
        _ideas.Children.Add(head);
        // Sem faixa de rolagem: só rola se a ilha estiver bem menor que o normal.
        _scroll = K.Scroll(_lines, edgeFade: false);
        _ideas.Children.Add(_scroll.At(row: 1).M(0, 8, 0, 0));
        ShowTopic(Topic);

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

        _picksRow = new ScrollViewer
        {
            Content = _picks, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false
        };
        _picksRow.PreviewMouseWheel += (_, e) => { e.Handled = true; _picksRow.ScrollToHorizontalOffset(_picksRow.HorizontalOffset - e.Delta / 2.0); };

        _input.Height = 38;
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

        var body = new Grid();
        foreach (string height in new[] { "auto", "*", "auto", "auto" }) body.RowDefinitions.Add(new RowDefinition { Height = K.GL(height) });
        body.Children.Add(_sentBar.M(0, 0, 0, 8));
        body.Children.Add(_ideas.At(row: 1));
        body.Children.Add(_talkScroll.At(row: 1));
        body.Children.Add(_help.At(row: 1));
        body.Children.Add(_picksRow.At(row: 2).M(0, 8, 0, 0));
        body.Children.Add(write.At(row: 3).M(0, 10, 0, 0));
        _card = AyaKit.Card(body, 12, 16);

        var columns = K.Cols("auto", "*");
        columns.Children.Add(_side);
        columns.Children.Add(_card.At(col: 1).M(K.Gap, 0, 0, 0));
        Root.Children.Add(columns.At(row: 1));
        Root.SizeChanged += (_, e) => _header.ShowDate(e.NewSize.Width >= 460);
    }

    void ShowTopic(int index)
    {
        Topic = Math.Clamp(index, 0, Ideas.Length - 1);
        for (int i = 0; i < _topics.Length; i++)
        {
            bool on = i == Topic;
            _topics[i].Background = on ? K.AccentSoft : K.Clear;
            AutomationProperties.SetItemStatus(_topics[i], on ? "aberto" : "");
        }
        _topicName.Text = Ideas[Topic].Title;
        _lines.Children.Clear();
        foreach (var (said, note) in Ideas[Topic].Lines)
        {
            var line = new TextBlock { FontFamily = K.Font, FontSize = K.Snap(13), Foreground = K.Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
            if (said.Length > 0) line.Inlines.Add(new System.Windows.Documents.Run("\"" + said + "\"") { Foreground = K.Fg });
            if (note.Length > 0) line.Inlines.Add(new System.Windows.Documents.Run((said.Length > 0 ? "  " : "") + note) { FontSize = K.Snap(12) });
            if (said.Length == 0) { _lines.Children.Add(line); continue; }
            // Um clique escreve a frase na caixa: dá para mudar antes de enviar.
            line.Margin = default;
            string start = said.EndsWith('…') ? said[..^1] + " " : said;
            var pick = new Button { Style = K.Ghost, Background = K.Clear, Padding = default, Content = line, HorizontalAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 0, 4) };
            FK.Accessible(pick, "Escrever: " + said);
            pick.Click += (_, _) => Write(start);
            _lines.Children.Add(pick);
        }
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

    public override IEnumerable<FrameworkElement> RevealTargets => new FrameworkElement[] { _header, _side, _card };

    public override void Shown()
    {
        if (_active) return;
        _active = true;
        _header.Start();
        Settings.ChangedKind += OnSettingsChanged;
        Svc.Orb.Changed += Sync;
        Svc.Orb.Expire();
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
        _left.Live = _right.Live = false;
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

        bool attending = orb.Awake && orb.Listening;
        string state = orb.Preparing ? "Preparando" : orb.Sending ? "Enviando" : orb.Thinking ? "Pensando" : orb.Mood == OrbMood.Working ? "Fazendo" : orb.Speaking || orb.Attentive && orb.Brief ? "Ouvindo" : orb.Attentive ? "Pode falar" : orb.Answering ? "Pronto" : attending ? "Quer mais algo?" : orb.Awake ? "Iniciando"
            : orb.Listening ? "Esperando \"E aí, Orb\"" : "Aperte " + (Settings.Current.OrbHotkey.Length > 0 ? Settings.Current.OrbHotkey : "o microfone");
        if (state != _state)
        {
            _state = state;
            _tag.Child = AyaKit.Tag(state, attending ? K.Accent : orb.Preparing || orb.Awake ? K.Orange : K.Dim);
        }
        if (_awake != orb.Awake)
        {
            _awake = orb.Awake;
            string action = orb.Awake ? "Parar de falar com o Orb" : "Falar com o Orb";
            _mic.Content = orb.Awake ? K.Glyph("\uE71A", 18, K.Fg) : Ico.Make("mic", 22, K.Fg, 1.8);
            _mic.ToolTip = action;
            AutomationProperties.SetName(_mic, action);
            _ring.Stroke = orb.Awake ? K.Accent : K.CardStroke;
            _ring.StrokeThickness = orb.Awake ? 2 : 1;
        }
        _left.Live = _right.Live = attending;
        _always.IsOn = Settings.Current.OrbAlways;
        _teach.Visibility = Settings.Current.OrbAlways && !orb.Knows && orb.Error == null ? Visibility.Visible : Visibility.Collapsed;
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
            { Who.Length: 0 } => "Nome da pessoa",
            var p => "Mensagem para " + p.Who
        };

        string drawn = string.Join('\n', orb.Turns.Select(t => $"{t.You}|{t.Title}|{t.Text}")) + "\n" + string.Join('|', orb.Pending?.Options ?? Array.Empty<string>());
        if (drawn == _drawn) return;
        _drawn = drawn;
        _talk.Children.Clear();
        foreach (var turn in orb.Turns)
        {
            if (turn.You.Length > 0) _talk.Children.Add(Line("Você", turn.You, "", K.Dim));
            if (turn.Title.Length == 0) continue;
            // O que já está na faixa ou é só o nome do Orb não se repete.
            bool plain = turn.Text.Length > 0 && (turn.Title == "Orb" || turn.Sent);
            _talk.Children.Add(Line("Orb", plain ? turn.Text : turn.Title, plain ? "" : turn.Text, K.Accent));
        }
        _picks.Children.Clear();
        foreach (string row in orb.Pending?.Options ?? Array.Empty<string>())
        {
            var pick = AyaKit.Pill(WhatsApp.Short(row, 28), () => _ = Svc.Orb.ChooseAsync(row), K.Fg, K.CardStrong, 28, 12, 12);
            pick.ToolTip = row;
            _picks.Children.Add(pick.M(0, 0, 6, 0));
        }
        _picksRow.Visibility = _picks.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Root.Dispatcher.InvokeAsync(_talkScroll.ScrollToEnd, DispatcherPriority.Loaded);
    }

    static Grid Line(string who, string text, string note, Brush ink)
    {
        var row = K.Cols("42", "*");
        row.Margin = new Thickness(0, 0, 0, 6);
        row.Children.Add(K.T(who, 12, ink, true).M(0, 1, 0, 0));
        var said = new TextBlock { FontFamily = K.Font, FontSize = K.Snap(13), Foreground = K.Fg, TextWrapping = TextWrapping.Wrap };
        said.Inlines.Add(new System.Windows.Documents.Run(text));
        if (note.Length > 0) said.Inlines.Add(new System.Windows.Documents.Run("  " + note) { Foreground = K.Dim });
        row.Children.Add(said.At(col: 1));
        return row;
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
