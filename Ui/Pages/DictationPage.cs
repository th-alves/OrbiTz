using System.Windows.Automation;
using System.Windows.Documents;
using Shapes = System.Windows.Shapes;

namespace OrbiTz;

/// <summary>
/// Voice Dictation Page: Hands-free enterprise speech recognition with live hypotheses,
/// pulsing audio indicators, and active window injection.
/// </summary>
public sealed class DictationPage : PageBase
{
    readonly AyaHeader _header = AyaKit.Header("mic", "Ditado");
    // Dois trechos no mesmo parágrafo: o confirmado e o provisório, este em cor mais fraca.
    readonly Run _done = new(), _hyp = new() { Foreground = K.Faint };
    readonly RichTextBox _text;
    readonly TextBlock _hint = K.T("O que você disser aparece aqui em tempo real.", 14, K.Faint);
    readonly Grid _help = K.Cols("*", "auto");
    readonly TextBlock _helpText = K.T("", 14, K.Fg, true), _helpNote = K.T("", 12, K.Dim);
    readonly Border _helpAction = new() { VerticalAlignment = VerticalAlignment.Center };
    DictationFix? _fix;
    readonly Border _tag = new() { HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBlock _support = K.T("", 11.5, K.Dim), _err = K.T("", 11, K.Red);
    readonly Shapes.Ellipse _ring = new() { Width = 64, Height = 64, IsHitTestVisible = false };
    readonly VoiceWave _left = new(true), _right = new(false);
    readonly Button _mic, _paste, _copy, _clear;
    readonly Grid _top, _foot;
    readonly Border _card;
    string _state = "";
    bool? _recording;
    bool _active;

    public DictationPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _header.Margin = new Thickness(0, 0, 0, K.Gap / 2);
        Root.Children.Add(_header);

        _mic = FK.RoundButton(Ico.Make("mic", 22, K.Fg, 1.8), "Iniciar ditado por voz", () =>
        {
            if (_active && Settings.Current.IsOn("dictation")) _ = Svc.Dictation.ToggleAsync();
        }, 52, K.CardStrong);
        var micHost = new Grid { Width = 64, Height = 64, Margin = new Thickness(12, 0, 12, 0) };
        micHost.Children.Add(_ring);
        micHost.Children.Add(_mic);

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        info.Children.Add(_tag);
        info.Children.Add(_support.M(0, 6, 8, 0));

        // As duas colunas "*" iguais mantêm o microfone no centro da página.
        _top = K.Cols("*", "auto", "auto", "auto", "*");
        _top.Margin = new Thickness(0, 0, 0, K.Gap / 2);
        _top.Children.Add(info);
        _top.Children.Add(_left.At(col: 1).Vc());
        _top.Children.Add(micHost.At(col: 2));
        _top.Children.Add(_right.At(col: 3).Vc());
        Root.Children.Add(_top.At(row: 1));

        double size = K.Snap(14);
        var doc = new FlowDocument(new Paragraph { Margin = new Thickness(0), Inlines = { _done, _hyp } })
        {
            PagePadding = new Thickness(0), FontFamily = K.Font, FontSize = size, TextAlignment = TextAlignment.Left
        };
        _text = new RichTextBox
        {
            Document = doc, IsReadOnly = true, IsUndoEnabled = false, BorderThickness = new Thickness(0),
            Padding = new Thickness(0), Background = K.Card, Foreground = K.Fg, FontFamily = K.Font, FontSize = size,
            FontWeight = FontWeights.Medium, SelectionBrush = K.White, SelectionOpacity = 0.3,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden
        };
        AutomationProperties.SetName(_text, "Texto reconhecido");
        _hint.TextWrapping = TextWrapping.Wrap;
        _hint.VerticalAlignment = VerticalAlignment.Top;
        _hint.IsHitTestVisible = false;
        var body = new Grid();
        body.Children.Add(_text);
        body.Children.Add(_hint);
        // Problema que o usuário consegue resolver: ocupa o cartão, com o botão que resolve.
        _helpText.TextWrapping = _helpNote.TextWrapping = TextWrapping.Wrap;
        // Lado a lado: empilhado, o botão não cabe no cartão na altura padrão da ilha.
        _help.VerticalAlignment = VerticalAlignment.Center;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(_helpText);
        words.Children.Add(_helpNote.M(0, 4, 0, 0));
        _help.Children.Add(words);
        _help.Children.Add(_helpAction.At(col: 1).M(16, 0, 0, 0));
        body.Children.Add(_help);
        _card = AyaKit.Card(body, 12, 16);
        Root.Children.Add(_card.At(row: 2));

        _paste = AyaKit.Pill("Colar na janela ativa", () => Svc.Dictation.PasteToActiveWindow(), K.Accent);
        _copy = AyaKit.Circle("copy", "Copiar texto", Copy);
        _clear = AyaKit.Circle("trash", "Limpar texto", () => Svc.Dictation.Clear());
        _err.TextWrapping = TextWrapping.Wrap;
        var errors = K.Scroll(_err, edgeFade: false);
        errors.MaxHeight = 32;
        errors.VerticalAlignment = VerticalAlignment.Center;
        _foot = K.Cols("auto", "auto", "auto", "*");
        _foot.Margin = new Thickness(0, K.Gap / 2, 0, 0);
        _foot.Children.Add(_paste);
        _foot.Children.Add(_copy.At(col: 1).M(8, 0, 0, 0));
        _foot.Children.Add(_clear.At(col: 2).M(8, 0, 0, 0));
        _foot.Children.Add(errors.At(col: 3).M(12, 0, 0, 0));
        Root.Children.Add(_foot.At(row: 3));

        Root.SizeChanged += (_, e) => _header.ShowDate(e.NewSize.Width >= 460);
    }

    public override bool KeepOpen => Svc.Dictation.Requested;

    public override IEnumerable<FrameworkElement> RevealTargets => new FrameworkElement[] { _header, _top, _card, _foot };

    public override void Shown()
    {
        if (_active) return;
        _active = true;
        _header.Start();
        Settings.ChangedKind += OnSettingsChanged;
        Svc.Dictation.Changed += Sync; Sync();
    }

    public override void Hidden()
    {
        if (!_active) return;
        _active = false;
        _header.Stop();
        Settings.ChangedKind -= OnSettingsChanged;
        Svc.Dictation.Changed -= Sync;
        _left.Live = _right.Live = false;
    }

    void OnSettingsChanged(SettingsChange kind)
    {
        if ((kind & (SettingsChange.Motion | SettingsChange.Behavior)) != 0) Sync();
    }

    static void Copy()
    {
        if (Svc.Dictation.Text.Length == 0) return;
        // Outro app pode estar segurando a área de transferência.
        try { Clipboard.SetText(Svc.Dictation.Text); }
        catch (Exception e) { Log.Write(e); }
    }

    void Sync()
    {
        if (!_active) return;
        var d = Svc.Dictation;
        string hyp = d.Hypothesis.Length > 0 ? (d.Text.Length > 0 ? " " : "") + d.Hypothesis : "";
        if (_done.Text != d.Text || _hyp.Text != hyp)
        {
            // Só o trecho que mudou é reescrito: a seleção no texto confirmado sobrevive às hipóteses.
            if (_done.Text != d.Text) _done.Text = d.Text;
            _hyp.Text = hyp;
            _text.ScrollToEnd();
        }
        // O aviso só ocupa o cartão vazio: texto já ditado nunca some por causa de um erro.
        bool empty = d.Text.Length == 0 && hyp.Length == 0, help = empty && d.Fix != DictationFix.None && d.Error != null;
        if (help) SyncHelp(d);
        _help.Visibility = help ? Visibility.Visible : Visibility.Collapsed;
        _foot.Visibility = help ? Visibility.Collapsed : Visibility.Visible;     // sem texto não há o que colar: o espaço é do aviso
        _hint.Visibility = empty && !help ? Visibility.Visible : Visibility.Collapsed;

        string state = d.Requested ? (d.Listening ? "Ouvindo" : "Iniciando") : (d.Listening ? "Encerrando" : "Pronto");
        if (state != _state)
        {
            _state = state;
            var tag = AyaKit.Tag(state, state == "Ouvindo" ? K.Red : state == "Pronto" ? K.Dim : K.Orange);
            tag.HorizontalAlignment = HorizontalAlignment.Left;
            _tag.Child = tag;
        }
        var s = Settings.Current;
        _support.Text = $"{s.DictationLanguage} · {s.DictationHotkey}";
        _support.ToolTip = $"Idioma {s.DictationLanguage}, atalho global {s.DictationHotkey}";

        if (_recording != d.Requested)
        {
            _recording = d.Requested;
            string action = d.Requested ? "Parar ditado por voz" : "Iniciar ditado por voz";
            _mic.Content = d.Requested ? K.Glyph("\uE71A", 18, K.Fg) : Ico.Make("mic", 22, K.Fg, 1.8);
            _mic.Background = d.Requested ? K.Red : K.CardStrong;
            _mic.ToolTip = action;
            AutomationProperties.SetName(_mic, action);
            _ring.Stroke = d.Requested ? K.Red : K.CardStroke;
            _ring.StrokeThickness = d.Requested ? 2 : 1;
        }
        _left.Live = _right.Live = d.Listening;

        bool hasText = !string.IsNullOrWhiteSpace(d.Text);
        _paste.IsEnabled = _copy.IsEnabled = hasText;
        _clear.IsEnabled = hasText || d.Hypothesis.Length > 0;

        _err.Text = help ? "" : d.Error ?? "";
        _err.Visibility = _err.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        IslandWindow.Instance?.RefreshMini();
    }

    bool _installing;

    void SyncHelp(DictationService d)
    {
        _helpText.Text = d.Installing ? "O Windows está instalando o pacote de fala" : d.Error!;
        _helpNote.Text = d.Fix switch
        {
            DictationFix.InstallLanguage when d.Installing => "Leva alguns minutos. Acompanhe na janela que abriu.",
            DictationFix.InstallLanguage => "O download é do próprio Windows e pede permissão de administrador.",
            DictationFix.SpeechPrivacy => "Ligue \"Reconhecimento de fala online\" e toque no microfone de novo.",
            _ => "Libere o microfone para aplicativos da área de trabalho e toque no microfone de novo."
        };
        if (_fix == d.Fix && _installing == d.Installing) return;
        _fix = d.Fix; _installing = d.Installing;
        _helpAction.Child = d.Installing ? null : d.Fix == DictationFix.InstallLanguage
            ? AyaKit.Pill("Instalar pacote de fala", () => _ = Svc.Dictation.InstallLanguageAsync(), K.Accent)
            : AyaKit.Pill("Abrir ajuste do Windows", () => OpenWindowsSettings(d.Fix == DictationFix.SpeechPrivacy ? "privacy-speech" : "privacy-microphone"), K.Accent);
    }

    static void OpenWindowsSettings(string page)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:" + page) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) { Log.Write(e); }
    }
}
