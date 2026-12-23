using System.Windows.Automation;
using Windows.Media;

namespace TzIsland;

internal static class TrackTransition
{
    internal static void Update(Image cover, TextBlock title, TextBlock artist, ref bool ready, bool motion)
    {
        var m = Svc.Media;
        bool animate = ready && motion;
        if (ready && !motion) Reset(cover, title, artist);
        ready = motion;
        SetText(title, m.HasSession && m.Title.Length > 0 ? m.Title : "Nada tocando", animate, 0);
        SetText(artist, m.HasSession ? (m.Artist.Length > 0 ? m.Artist : m.App) : "Abra um reprodutor",
            animate, Tz.Delays.Content);

        // A arte pode chegar depois dos metadados.
        var next = m.Cover;
        if (ReferenceEquals(cover.Source, next)) return;
        cover.Source = next;
        if (animate && next != null) Reveal(cover, 0);
    }

    static void SetText(TextBlock block, string value, bool animate, double delay)
    {
        if (block.Text == value) return;
        block.Text = value;
        if (animate && block.IsVisible && value.Length > 0) Reveal(block, delay);
    }

    static void Reveal(UIElement element, double delay)
    {
        // Em sequência rápida, o conteúdo mais recente herda a mola em curso.
        if (MotionEngine.IsAnimating(element, UIElement.OpacityProperty)) return;
        MotionEngine.Jump(element, UIElement.OpacityProperty, .62);
        MotionEngine.To(element, UIElement.OpacityProperty, 1, Tz.Springs.Fade, delay);
    }

    internal static void Reset(Image cover, TextBlock title, TextBlock artist)
    {
        MotionEngine.Jump(cover, UIElement.OpacityProperty, 1);
        MotionEngine.Jump(title, UIElement.OpacityProperty, 1);
        MotionEngine.Jump(artist, UIElement.OpacityProperty, 1);
    }
}

/// <summary>Vinil, informações da faixa e letra no mesmo espaço, sem redimensionar a ilha.</summary>
public sealed class MediaPage : PollingPage
{
    const double Diameter = 156, LabelSize = 72;
    readonly Grid _disc = new() { Width = Diameter, Height = Diameter, RenderTransformOrigin = new Point(.5, .5) };
    readonly Grid _label = new() { Width = LabelSize, Height = LabelSize, Background = K.CardStrong };
    readonly Image _cover = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    // A miniatura é o fundo de um Border com CornerRadius (e não um Image com Clip): o canto arredondado
    // vale nos quatro cantos, inclusive embaixo, sem vazar pelo recorte.
    readonly ImageBrush _bgBrush = new() { Stretch = Stretch.UniformToFill };
    readonly Border _bg = new() { Opacity = .28, CornerRadius = new CornerRadius(K.Radius), IsHitTestVisible = false };
    // Véu escuro entre a capa e o conteúdo: garante contraste do cabeçalho, dos textos e dos botões
    // mesmo quando a miniatura de fundo é clara. Reforçado no topo (cabeçalho) e no pé (controles).
    readonly Border _scrim = new() { Background = Scrim(), CornerRadius = new CornerRadius(K.Radius), IsHitTestVisible = false };
    readonly AyaHeader _header = new("");
    readonly TextBlock _title = K.T("Nada tocando", 19, K.Fg, true);
    readonly TextBlock _artist = K.T("", 13, K.Dim);
    readonly TextBlock _cur = K.Num("00:00", 11, K.Fg), _dur = K.Num("--:--", 11, K.Fg);
    readonly PillSlider _prog = new PillSlider
    {
        ReadOnly = true, Fill = K.Fg, Height = 18, TrackHeight = 4, ShowThumb = true, ThumbRadius = 5, Halo = false,
        Snake = true
    }.Named("Progresso da música");
    readonly Button _play, _lyricsBtn, _volume;
    readonly ContextMenu _options = new();
    readonly MenuItem _shuffle = new() { Header = "Aleatório" }, _repeat = new() { Header = "Repetir" };
    readonly StackPanel _info = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly Grid _lyricsHost = new() { ClipToBounds = true, Visibility = Visibility.Collapsed };
    readonly LyricsPane _pane = new();
    readonly ScrollViewer _plain;
    readonly TextBlock _plainText = K.T("", 13, K.Fg);
    readonly DispatcherTimer _lt = new() { Interval = TimeSpan.FromMilliseconds(180) };
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromMilliseconds(500) };
    bool _lyricsOn;
    bool _trackReady;
    bool? _playing;
    readonly RotateTransform _rotation = new();
    MotionHandle? _spin;
    readonly Border _labelIcon = new() { Child = Ico.Make("music", 26, K.Faint, 1.6) };
    string _labelIconId = "music";

    void SyncSpin()
    {
        bool on = PillSlider.MediaMotionEnabled(Polling);
        _prog.Flowing = on;
        if (!on)
        {
            _spin?.Stop();
            _spin = null;
            return;
        }
        if (_spin?.IsAlive == true) return;
        double start = _rotation.Angle;
        _spin = MotionEngine.Wave(_rotation, RotateTransform.AngleProperty,
            t => (start + 360 * t / Tz.VinylPeriod) % 360);
    }
    public override FrameworkElement Hero => _label;
    public override bool KeepOpen => _options.IsOpen;

    static Brush Scrim()
    {
        var c = K.BgColor;
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0xE6, c.R, c.G, c.B), 0.0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0xC4, c.R, c.G, c.B), 0.34));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0xAD, c.R, c.G, c.B), 0.62));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0xE3, c.R, c.G, c.B), 1.0));
        g.Freeze();
        return g;
    }

    /// <summary>Botão de ação com superfície própria (cartão escuro + contorno) para não sumir sobre a capa.</summary>
    static Button ActionButton(string glyph, string tip, Action click, double size, double w, double h, Brush fg, Brush? bg = null)
    {
        var b = K.IconBtn(glyph, tip, click, size, w, h, fg);
        b.Style = K.Fill;
        b.Background = bg ?? K.CardStrong;
        b.BorderBrush = bg == null ? K.CardStroke : Brushes.Transparent;
        b.BorderThickness = new Thickness(1);
        return b;
    }

    public MediaPage()
    {
        // A capa chega em alta resolução e é reduzida para a etiqueta/fundo: o modo HighQuality
        // (Fant) evita o serrilhado da escala bilinear padrão do WPF.
        RenderOptions.SetBitmapScalingMode(_cover, BitmapScalingMode.HighQuality);
        RenderOptions.SetBitmapScalingMode(_bgBrush, BitmapScalingMode.HighQuality);
        _bg.Background = _bgBrush;
        _disc.UseLayoutRounding = false;
        _disc.SnapsToDevicePixels = false;
        _disc.RenderTransform = _rotation;
        Root.Children.Add(_bg);
        Root.Children.Add(_scrim);
        var layout = K.Cols("*", "2*");
        layout.ColumnDefinitions[0].MaxWidth = Diameter + K.Gap;
        Root.Children.Add(layout);

        // Os sulcos compartilham um único desenho congelado. Só a arte da etiqueta muda entre faixas.
        var grooves = new DrawingGroup();
        using (var dc = grooves.Open())
        {
            var center = new Point(Diameter / 2, Diameter / 2);
            dc.DrawEllipse(K.Card, new Pen(K.CardStroke, 1), center, Diameter / 2 - 1, Diameter / 2 - 1);
            var fine = new Pen(AyaKit.Soft(K.Fg, 12), .8);
            var band = new Pen(K.RowHover, 1);
            for (int r = 74; r > LabelSize / 2; r -= 3)
                dc.DrawEllipse(null, r % 4 == 0 ? band : fine, center, r, r);
        }
        grooves.Freeze();
        _disc.Children.Add(new Image { Source = new DrawingImage(grooves), IsHitTestVisible = false });
        K.RoundClip(_label, LabelSize / 2);
        _label.Children.Add(_labelIcon.Vc());
        AutomationProperties.SetName(_cover, "Capa do álbum");
        _label.Children.Add(_cover);
        _disc.Children.Add(_label);
        _disc.Children.Add(new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Fill = K.Ink, Stroke = K.Stroke, StrokeThickness = 1 });
        _shuffle.Click += (_, _) => Svc.Media.ToggleShuffle();
        _repeat.Click += (_, _) => Svc.Media.CycleRepeat();
        _options.Items.Add(_shuffle);
        _options.Items.Add(_repeat);
        var discButton = new Button
        {
            Style = K.Ghost, Padding = new Thickness(0), Background = K.Clear, Tag = new CornerRadius(Diameter / 2),
            Cursor = Cursors.Hand, Content = _disc, ContextMenu = _options, ToolTip = "Aleatório e repetição"
        };
        FK.Accessible(discButton, "Opções de reprodução");
        Interaction.Press(discButton, 0.97);
        discButton.Click += (_, _) => { _options.PlacementTarget = discButton; _options.IsOpen = true; };
        layout.Children.Add(new Viewbox { Child = discButton, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(0, 0, K.Gap, 0) });

        var right = K.Rows("auto", "*", "auto", "auto");
        right.Margin = new Thickness(4, 0, 4, 4);
        layout.Children.Add(right.At(col: 1));
        right.Children.Add(_header);
        _info.Children.Add(_title);
        _info.Children.Add(_artist.M(0, 4));
        right.Children.Add(_info.At(row: 1));
        _plainText.TextWrapping = TextWrapping.Wrap;
        _plainText.TextTrimming = TextTrimming.None;
        _plain = K.Scroll(_plainText, edgeFade: false);
        _lyricsHost.Children.Add(_pane);
        _lyricsHost.Children.Add(_plain);
        right.Children.Add(_lyricsHost.At(row: 1));

        var bar = K.Cols("auto", "*", "auto");
        bar.Children.Add(_cur);
        bar.Children.Add(_prog.At(col: 1).M(10, 0, 10, 0).Vc());
        bar.Children.Add(_dur.At(col: 2));
        right.Children.Add(bar.At(row: 2));

        var controls = K.Cols("auto", "*", "auto");
        _lyricsBtn = ActionButton("", "Buscar letra da música", () => SetLyrics(!_lyricsOn), 16, 34, 34, K.Fg);
        _lyricsBtn.Content = Bubble(K.Fg);
        controls.Children.Add(_lyricsBtn);
        var transport = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        transport.Children.Add(ActionButton("\uE892", "Anterior", () => Svc.Media.Prev(), 15, 34, 34, K.Fg));
        _play = ActionButton("\uE768", "Reproduzir ou pausar", () => Svc.Media.PlayPause(), 19, 44, 34, K.Ink, K.White);
        transport.Children.Add(_play.M(8, 0, 8, 0));
        transport.Children.Add(ActionButton("\uE893", "Próxima", () => Svc.Media.Next(), 15, 34, 34, K.Fg));
        controls.Children.Add(transport.At(col: 1));
        _volume = AyaKit.Circle("volume", "Volume do sistema", () => Svc.Audio.Muted = !Svc.Audio.Muted, 34, K.CardStrong, K.Fg, 18);
        _volume.Style = K.Fill;
        _volume.BorderBrush = K.CardStroke;
        _volume.BorderThickness = new Thickness(1);
        _volume.PreviewMouseWheel += (_, e) =>
        {
            Svc.Audio.Volume += Math.Sign(e.Delta) * .02f;
            e.Handled = true;
        };
        controls.Children.Add(_volume.At(col: 2));
        right.Children.Add(controls.At(row: 3).M(0, 6));
        _lt.Tick += (_, _) => SyncLyrics();
        _t.Tick += (_, _) => Tick();
        Root.IsVisibleChanged += (_, _) => ReleaseHiddenCover();
    }

    static Grid Bubble(Brush ink)
    {
        var bubble = new Grid { Width = 22, Height = 20, IsHitTestVisible = false };
        bubble.Children.Add(new System.Windows.Shapes.Path
        {
            Stroke = ink, StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round,
            Data = Geometry.Parse("M7 2 H15 A6 6 0 0 1 21 8 V9 A6 6 0 0 1 15 15 H10 L5 18 L6 15 A6 6 0 0 1 1 9 V8 A6 6 0 0 1 7 2 Z")
        });
        foreach (int x in new[] { 6, 10, 14 })
            bubble.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 2, Height = 2, Fill = ink, Margin = new Thickness(x, 7, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
            });
        return bubble;
    }

    internal void ShotLyrics()
    {
        // Letra sintética para conferir o painel sem consultar a rede.
        _lyricsOn = true;
        _lyricsBtn.Content = Bubble(K.Accent);
        _info.Visibility = _plain.Visibility = Visibility.Collapsed;
        _lyricsHost.Visibility = _pane.Visibility = Visibility.Visible;
        _pane.SetLines(LyricsService.ParseLrc("[00:00]Luzes na janela\n[00:05]A cidade acorda devagar\n[00:10]O céu já muda de cor"));
        _pane.Update(1);
    }

    internal bool HasCoverReferences => _cover.Source != null || _bgBrush.ImageSource != null;

    internal bool ShotDiscOk()
    {
        if (_disc.ActualWidth <= 0 || Math.Abs(_disc.ActualWidth - _disc.ActualHeight) > .01 ||
            _cover.Source == null || _cover.ActualWidth <= 0 || _cover.ActualHeight <= 0) return false;
        var center = _cover.TranslatePoint(new Point(_cover.ActualWidth / 2, _cover.ActualHeight / 2), _disc);
        return Math.Abs(center.X - _disc.ActualWidth / 2) <= .4 && Math.Abs(center.Y - _disc.ActualHeight / 2) <= .4;
    }

    protected override void StartPolling()
    {
        Settings.Changed += OnSettings;
        Game.Changed += SyncSpin;
        _lyricsEnabled = Settings.Current.LyricsEnabled;
        _header.Start();
        Svc.Media.Changed += OnMedia;
        Svc.Lyrics.Changed += OnLyrics;
        Svc.Audio.VolumeChanged += OnVolume;
        OnVolume();
        OnMedia();
    }

    protected override void StopPolling()
    {
        if (_trackReady) TrackTransition.Reset(_cover, _title, _artist);
        _trackReady = false;
        Settings.Changed -= OnSettings;
        Game.Changed -= SyncSpin;
        SyncSpin();
        _options.IsOpen = false;
        _header.Stop();
        Svc.Media.Changed -= OnMedia;
        Svc.Lyrics.Changed -= OnLyrics;
        Svc.Audio.VolumeChanged -= OnVolume;
        _t.Stop();
        _lt.Stop();
        ReleaseHiddenCover();
    }

    bool _lyricsEnabled;

    // Opções de capa e letra valem na hora, sem esperar a próxima faixa.
    void OnSettings()
    {
        SyncSpin();
        Svc.Media.RefreshAccent();
        SyncLook();
        if (_lyricsEnabled == Settings.Current.LyricsEnabled) return;
        _lyricsEnabled = Settings.Current.LyricsEnabled;
        if (_lyricsOn) RequestLyrics();
    }

    void SyncLook()
    {
        var m = Svc.Media;
        var s = Settings.Current;
        _cover.Stretch = s.CoverContain ? Stretch.Uniform : Stretch.UniformToFill;
        _bgBrush.ImageSource = s.MediaBlurBackground ? m.Cover : null;
        _prog.Fill = s.DynamicCoverColor && m.Cover != null ? new SolidColorBrush(m.Accent) : K.Fg;
    }

    void ReleaseHiddenCover()
    {
        if (Polling || Root.IsVisible) return;
        _cover.Source = null;
        _bgBrush.ImageSource = null;
    }

    void OnVolume()
    {
        bool muted = Svc.Audio.Muted;
        float level = Svc.Audio.Volume;
        string icon = muted || level == 0 ? "volume-off" : level < .5 ? "volume-low" : "volume";
        _volume.Content = Ico.Make(icon, 18, K.Fg, 1.8);
        string action = muted ? "Ativar som" : "Silenciar";
        _volume.ToolTip = $"{action} · Volume do sistema {level:P0} · Role para ajustar";
        AutomationProperties.SetName(_volume, $"{action} o som do sistema, volume {level:P0}");
    }

    /// <summary>Sem capa, o rótulo do vinil usa a plataforma reconhecida (Netflix, Prime Video...) ou a nota musical.</summary>
    void SyncLabelIcon(MediaService m)
    {
        string id = m.Platform != VideoPlatform.None ? Ico.PlatformIcon(m.Platform) : "music";
        if (id == _labelIconId) return;
        _labelIcon.Child = Ico.Make(id, 26, K.Faint, 1.6);
        _labelIconId = id;
    }

    void SetLyrics(bool on)
    {
        _lyricsOn = on;
        _lyricsBtn.Content = Bubble(on ? K.Accent : K.Fg);
        string tip = on ? "Voltar à faixa" : "Buscar letra da música";
        _lyricsBtn.ToolTip = tip;
        AutomationProperties.SetName(_lyricsBtn, tip);
        AutomationProperties.SetHelpText(_lyricsBtn, tip);
        _info.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        _lyricsHost.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on) RequestLyrics();
        else _lt.Stop();
    }

    void RequestLyrics()
    {
        var m = Svc.Media;
        if (Settings.Current.LyricsEnabled && !Settings.Ephemeral)
        {
            var (_, d) = m.Timeline();
            Svc.Lyrics.Request(m.HasSession ? m.Title : "", m.Artist, m.Album, d);
        }
        OnLyrics();
    }

    void OnLyrics()
    {
        if (!_lyricsOn) return;
        _lt.Stop();
        var l = Svc.Lyrics;
        bool enabled = Settings.Current.LyricsEnabled && !Settings.Ephemeral;
        bool plain = enabled && l.State == LyricsState.Plain;
        _plain.Visibility = plain ? Visibility.Visible : Visibility.Collapsed;
        _pane.Visibility = plain ? Visibility.Collapsed : Visibility.Visible;
        if (!enabled)
        {
            _pane.SetMessage(Settings.Ephemeral ? "Letras indisponíveis no modo temporário" : "Ative as letras em Configurações → Mídia e som");
            return;
        }
        switch (l.State)
        {
            case LyricsState.Synced:
                _pane.SetLines(l.Lines);
                SyncLyrics();
                if (Svc.Media.Playing) _lt.Start();
                break;
            case LyricsState.Plain:
                if (_plainText.Text != l.Plain) { _plainText.Text = l.Plain; _plain.ScrollToTop(); }
                break;
            case LyricsState.Loading: _pane.SetMessage("Buscando letra…"); break;
            case LyricsState.Instrumental: _pane.SetMessage("Instrumental"); break;
            case LyricsState.NotFound: _pane.SetMessage("Letra não encontrada para esta faixa"); break;
            case LyricsState.Error: _pane.SetMessage("Sem conexão com o serviço de letras"); break;
            default: _pane.SetMessage(Svc.Media.HasSession ? "Faixa sem título" : "Nada tocando"); break;
        }
    }

    void SyncLyrics()
    {
        if (!_lyricsOn || Svc.Lyrics.State != LyricsState.Synced) return;
        var (p, _) = Svc.Media.Timeline();
        _pane.Update(Svc.Lyrics.IndexAt(p + .25));
    }

    void Tick()
    {
        var (p, d) = Svc.Media.Timeline();
        _prog.Value = d > 0 ? p / d : 0;
        if (_lyricsOn && !Svc.Media.Playing && Svc.Lyrics.State == LyricsState.Synced)
            _pane.Update(Svc.Lyrics.IndexAt(p + .25));
        _cur.Text = K.Fmt(p);
        _dur.Text = d > 0 ? "−" + K.Fmt(Math.Max(0, d - p)) : "--:--";
    }

    void OnMedia()
    {
        if (!Polling) return;
        var m = Svc.Media;
        SyncLook();
        TrackTransition.Update(_cover, _title, _artist, ref _trackReady, Polling && MotionOn);
        SyncLabelIcon(m);
        SyncSpin();
        bool playing = m.Playing;
        // O SMTC pode mudar a posição em pausa sem avisar o serviço.
        _t.IsEnabled = Polling && m.HasSession;
        if (_playing != playing)
        {
            bool animate = _playing.HasValue && Polling && MotionOn;
            _play.Content = K.Glyph(playing ? "\uE769" : "\uE768", 19, K.Ink);
            _playing = playing;
            if (animate && _play.Content is FrameworkElement playIcon) Motion.IconIn(playIcon);
        }
        _shuffle.IsEnabled = m.CanShuffle;
        _shuffle.IsChecked = m.Shuffle;
        _repeat.IsEnabled = m.CanRepeat;
        _repeat.IsChecked = m.Repeat != MediaPlaybackAutoRepeatMode.None;
        _repeat.Header = m.Repeat == MediaPlaybackAutoRepeatMode.Track ? "Repetir faixa" : "Repetir";
        Tick();
        if (_lyricsOn) RequestLyrics();
    }
}

/// <summary>
/// Inbox / Notification Center: Apple Notification Hub with category stacks,
/// priority highlights, and instant triage capabilities.
/// </summary>
public sealed class InboxPage : PageBase
{
    readonly StackPanel _list = new();
    readonly TextBlock _count = K.T("", 12, K.Dim);
    readonly Button _clear;
    readonly StackPanel _empty;
    readonly TextBlock _emptyStatus = K.T("", 11.5, K.Dim);

    public InboxPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(_count.Vc().M(0, 0, 10, 0));
        _clear = K.TextBtn("Limpar tudo", Hub.ClearInbox);
        right.Children.Add(_clear.Vc());
        Root.Children.Add(K.PageHead("bell", "Notificações", null, right));

        _empty = AyaKit.EmptyState(Ico.Make("bell", 28, K.Dim, 1.4), "Nenhuma notificação", _emptyStatus);
        var host = new Grid();
        host.Children.Add(K.Scroll(_list));
        host.Children.Add(_empty);
        Root.Children.Add(host.At(row: 1));
    }

    public override void Shown()
    {
        Hub.Inbox.CollectionChanged -= OnChange;
        Hub.Inbox.CollectionChanged += OnChange;
        Svc.WinNotifs.StatusChanged -= UpdateStatus;
        Svc.WinNotifs.StatusChanged += UpdateStatus;
        Rebuild(true);
    }
    public override void Hidden()
    {
        Hub.Inbox.CollectionChanged -= OnChange;
        Svc.WinNotifs.StatusChanged -= UpdateStatus;
    }
    void UpdateStatus() => _emptyStatus.Text = "Notificações do Windows: " + Svc.WinNotifs.Status;
    void OnChange(object? s, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => Rebuild(false);

    void Rebuild(bool animate)
    {
        _list.Children.Clear();
        int count = Hub.Inbox.Count;
        _count.Text = count switch { 0 => "", 1 => "1 notificação", _ => $"{count} notificações" };
        _clear.IsEnabled = count > 0;
        UpdateStatus();
        _empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (count == 0) return;
        int i = 0;
        foreach (var grp in Hub.Inbox.GroupBy(x => x.Source).OrderByDescending(g => g.Any(x => x.Important)).ThenByDescending(g => g.Max(x => x.Time)))
        {
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 8, 0, 4) };
            var brandId = Brand.Match(grp.Key);
            if (brandId != null) { var bb = Brand.Badge(brandId, 20); bb.Margin = new Thickness(0, 0, 8, 0); head.Children.Add(bb); }
            head.Children.Add(K.T($"{grp.Key} · {grp.Count()}", 11, K.Label, true).Vc());
            _list.Children.Add(head);
            foreach (var it in grp.OrderByDescending(x => x.Important).ThenByDescending(x => x.Time))
            {
                var row = Build(it);
                if (animate) K.FadeIn(row, Math.Min(i * 35, 380));
                _list.Children.Add(row);
                i++;
            }
        }
    }

    UIElement Build(InboxItem it)
    {
        var g = K.Cols("8", "*", "auto", "auto");
        var dot = new Border
        {
            Width = 6,
            Height = 6,
            CornerRadius = new CornerRadius(3),
            Background = it.Important ? K.Orange : K.Clear,
            VerticalAlignment = VerticalAlignment.Center
        };
        g.Children.Add(dot);

        var s = new StackPanel { Margin = new Thickness(10, 0, 8, 0) };
        s.Children.Add(K.T(it.Title, 13, K.Fg, true));
        if (it.Text.Length > 0) s.Children.Add(K.T(it.Text, 12, K.Dim));
        g.Children.Add(s.At(col: 1));

        g.Children.Add(K.T(it.Time.ToString("HH:mm"), 10, K.Faint).At(col: 2).Vc().M(0, 0, 8, 0));
        var btns = new StackPanel { Orientation = Orientation.Horizontal };
        btns.Children.Add(K.IconBtn(it.Important ? "\uE735" : "\uE734", "Marcar como importante", () => { it.Important = !it.Important; Rebuild(false); }, 12, 28, 26, it.Important ? K.Orange : K.Dim));
        btns.Children.Add(K.IconBtn("\uE711", "Dispensar", () => Hub.Inbox.Remove(it), 11, 28, 26, K.Dim));
        g.Children.Add(btns.At(col: 3));

        return new Border
        {
            Background = K.Card,
            CornerRadius = new CornerRadius(16),
            BorderBrush = K.CardStroke,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 11, 10, 11),
            Margin = new Thickness(0, 0, 0, 6),
            Child = g
        };
    }
}

/// <summary>Recicla cinco linhas, inclusive em saltos longos e arquivos LRC extensos.</summary>
public sealed class LyricsPane : Grid
{
    const double Slot = 24;
    readonly TextBlock[] _rows = new TextBlock[5];
    readonly TextBlock _msg = K.T("", 12.5, K.Dim);
    readonly StackPanel _stack = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly TranslateTransform _offset = new();
    int _cur = -2;
    IReadOnlyList<LyricLine>? _lines;

    public LyricsPane()
    {
        ClipToBounds = true;
        MaxHeight = Slot * 3;
        _stack.RenderTransform = _offset;
        var viewport = new Canvas { ClipToBounds = true };
        viewport.SizeChanged += (_, _) =>
        {
            _stack.Width = viewport.ActualWidth;
            Canvas.SetTop(_stack, (viewport.ActualHeight - Slot * _rows.Length) / 2);
        };
        viewport.Children.Add(_stack);
        Children.Add(viewport);
        for (int i = 0; i < _rows.Length; ++i)
        {
            var line = K.T("", 14, K.Fg, true);
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            _rows[i] = line;
            _stack.Children.Add(new Border { Height = Slot, Child = line.Vc() });
        }
        _msg.VerticalAlignment = VerticalAlignment.Center;
        _msg.TextWrapping = TextWrapping.Wrap;
        Children.Add(_msg);
    }

    public void SetMessage(string text)
    {
        _lines = null;
        _cur = -2;
        _msg.Text = text;
        _stack.Visibility = Visibility.Collapsed;
    }

    public void SetLines(IReadOnlyList<LyricLine> lines)
    {
        if (ReferenceEquals(lines, _lines)) return;
        _lines = lines;
        _msg.Text = "";
        _stack.Visibility = Visibility.Visible;
        _cur = -2;
    }

    public void Update(int idx)
    {
        if (_lines == null || idx == _cur) return;
        int delta = Math.Max(0, idx) - Math.Max(0, _cur);
        bool slide = _cur != -2 && Math.Abs(delta) == 1 && Settings.Current.Animations && !SystemMotion.Reduced;
        _cur = idx;
        for (int i = 0; i < _rows.Length; ++i)
        {
            int n = Math.Max(0, idx) + i - 2;
            var row = _rows[i];
            row.Text = n >= 0 && n < _lines.Count ? _lines[n].Text : "";
            double opacity = n == idx ? 1 : .62;
            if (slide)
            {
                MotionEngine.Jump(row, OpacityProperty, n == idx - delta ? 1 : .62);
                MotionEngine.To(row, OpacityProperty, opacity, Tz.Springs.Fade);
            }
            else MotionEngine.Jump(row, OpacityProperty, opacity);
        }
        MotionEngine.Jump(_offset, TranslateTransform.YProperty, slide ? delta * Slot : 0);
        if (slide) MotionEngine.To(_offset, TranslateTransform.YProperty, 0, Tz.Springs.Content);
    }
}
