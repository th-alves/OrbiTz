using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace TzOrbity;

/// <summary>
/// Azulejo de conexão no estilo de uma Central de Controle: disco que acende quando ligado, título e subtítulo.
/// Quando alterna (Wi-Fi, Bluetooth), o azulejo inteiro é o interruptor.
/// </summary>
sealed class ConnTile : Border
{
    readonly Grid _grid = new();
    readonly TextBlock _title, _sub = K.T("", 11.5, K.Label);
    readonly FrameworkElement? _value;
    readonly string _name;
    readonly bool _toggle;
    bool _on, _available = true;
    bool? _compact;
    double? _valueSize;
    const double NarrowNumber = 154, NarrowWord = 190;     // largura do azulejo em que cabem o nome e "100%", ou uma palavra
    readonly Grid? _valueHost;
    string _subText = "";

    public Border Disc { get; } = new() { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = K.Track, HorizontalAlignment = HorizontalAlignment.Left };
    /// <summary>Ignora cliques enquanto o rádio ainda está mudando de estado.</summary>
    public bool Busy;
    public event Action<bool>? Toggled;

    public ConnTile(string name, bool toggle, FrameworkElement? value = null)
    {
        _name = name; _toggle = toggle; _value = value;
        _title = K.T(name, 13, K.Fg, true);
        CornerRadius = new CornerRadius(20);
        Background = K.Surface; BorderBrush = K.CardStroke; BorderThickness = new Thickness(1);
        Padding = new Thickness(12, 10, 12, 10);

        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = K.GL("*") });
        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _grid.Children.Add(Disc);
        _grid.Children.Add(_title);
        _grid.Children.Add(_sub);
        if (value != null)
        {
            value.HorizontalAlignment = HorizontalAlignment.Right;
            _valueHost = new Grid();
            _valueHost.Children.Add(value);
            _grid.Children.Add(_valueHost);
        }
        Child = _grid;
        SetCompact(false);
        SizeChanged += (_, e) => { if (e.WidthChanged) SyncNarrow(); };
        AutomationProperties.SetName(this, name);

        if (!toggle) return;
        FK.Focusable(this, name);
        Cursor = Cursors.Hand;
        Interaction.Press(this, 0.96);
        MouseEnter += (_, _) => { if (_available) Background = K.Raised; };
        MouseLeave += (_, _) => Background = K.Surface;
        MouseLeftButtonDown += (_, e) => { e.Handled = true; CaptureMouse(); };
        MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!IsMouseCaptured) return;
            bool inside = IsMouseOver;
            ReleaseMouseCapture();
            if (inside) Toggle();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Space or Key.Enter)) return;
            e.Handled = true;
            if (!e.IsRepeat) Toggle();
        };
    }

    void Toggle()
    {
        if (!_available || Busy) return;
        _on = !_on;
        Announce();
        // O disco responde na hora; o subtítulo espera a releitura do rádio.
        Disc.Background = _on ? K.Accent : K.Track;
        if (Disc.Child is IconHost icon) icon.Stroke = _on ? K.Ink : K.Dim;
        if (Settings.Current.Animate) Motion.Pulse(Disc, 1.18);
        Toggled?.Invoke(_on);
    }

    void Announce()
    {
        if (!_toggle) return;
        UIElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty,
            _on ? ToggleState.Off : ToggleState.On, _on ? ToggleState.On : ToggleState.Off);
    }

    /// <param name="lit">Ligado: o disco acende em <paramref name="ink"/> (o ícone deve vir em K.Ink).</param>
    public void Set(string sub, bool lit, Brush ink, FrameworkElement icon, bool available = true)
    {
        bool changed = _on != lit;
        _on = lit; _available = available;
        if (changed) Announce();
        _subText = sub;
        SyncNarrow();
        icon.HorizontalAlignment = HorizontalAlignment.Center; icon.VerticalAlignment = VerticalAlignment.Center;
        Disc.Child = icon;
        Disc.Background = lit ? ink : K.Track;
        // Indisponível apaga pela cor (opacidade sobre o texto em repouso desligaria o ClearType).
        _title.Foreground = available ? K.Fg : K.Muted;
        _sub.Foreground = available ? K.Label : K.Muted;
        BorderBrush = available ? K.CardStroke : K.Stroke;
        ToolTip = $"{_name}: {sub}";
        if (_toggle)
        {
            Cursor = available ? Cursors.Hand : Cursors.Arrow;
            if (!available) Background = K.Surface;
            Focusable = available;
            KeyboardNavigation.SetIsTabStop(this, available);
            AutomationProperties.SetHelpText(this, sub);
        }
        else AutomationProperties.SetName(this, $"{_name}: {sub}");
    }

    /// <summary>Compacto e estreito, a porcentagem toma o lugar da legenda (que continua na dica): lado a lado os dois sairiam cortados.</summary>
    void SyncNarrow()
    {
        // Quem liga e desliga o valor é a página: aqui só se esconde o lugar dele.
        var text = _value is TextBlock { Visibility: Visibility.Visible, Text.Length: > 0 } t ? t.Text : "";
        bool word = text.Length > 4;
        bool narrow = _compact == true && ActualWidth > 0 && text.Length > 0 && ActualWidth < (word ? NarrowWord : NarrowNumber);
        // "Em uso" só sai de cena: o disco aceso já diz isso, e a legenda traz o nome do app.
        _sub.Text = narrow && !word ? text : _subText;
        if (_valueHost != null) _valueHost.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Normal: disco em cima, textos embaixo. Compacto (ilha baixa): disco à esquerda.</summary>
    public void SetCompact(bool compact)
    {
        if (_compact == compact) return;
        _compact = compact;
        MinHeight = compact ? 48 : 72;
        Padding = compact ? new Thickness(10, 8, 10, 8) : new Thickness(12, 10, 12, 10);
        _grid.RowDefinitions.Clear();
        foreach (var h in compact ? new[] { "*", "auto", "auto", "*" } : new[] { "auto", "*", "auto", "auto" })
            _grid.RowDefinitions.Add(new RowDefinition { Height = K.GL(h) });
        Place(Disc, 0, 0, compact ? 4 : 1, 1);
        Disc.VerticalAlignment = compact ? VerticalAlignment.Center : VerticalAlignment.Top;
        Place(_title, compact ? 1 : 2, compact ? 1 : 0, 1, compact ? 1 : 3);
        Place(_sub, compact ? 2 : 3, compact ? 1 : 0, 1, compact ? 1 : 3);
        _title.Margin = _sub.Margin = new Thickness(compact ? 8 : 0, 0, 0, 0);
        if (_value == null) return;
        Place(_valueHost!, 0, compact ? 2 : 1, compact ? 4 : 1, compact ? 1 : 2);
        _value.VerticalAlignment = VerticalAlignment.Center;
        _value.Margin = new Thickness(compact ? 5 : 0, 0, 0, 0);
        if (_value is TextBlock number) { _valueSize ??= number.FontSize; number.FontSize = compact ? 13 : _valueSize.Value; }
        SyncNarrow();
    }

    static void Place(UIElement el, int row, int col, int rowSpan, int colSpan)
    {
        Grid.SetRow(el, row); Grid.SetColumn(el, col);
        Grid.SetRowSpan(el, rowSpan); Grid.SetColumnSpan(el, colSpan);
    }

    protected override AutomationPeer OnCreateAutomationPeer() =>
        _toggle ? new TilePeer(this) : new FrameworkElementAutomationPeer(this);

    sealed class TilePeer : FrameworkElementAutomationPeer, IToggleProvider
    {
        public TilePeer(ConnTile owner) : base(owner) { }
        ConnTile Tile => (ConnTile)Owner;
        protected override string GetClassNameCore() => nameof(ConnTile);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override bool IsEnabledCore() => Tile._available && base.IsEnabledCore();
        public override object? GetPattern(PatternInterface pattern) =>
            pattern == PatternInterface.Toggle ? this : base.GetPattern(pattern);
        public ToggleState ToggleState => Tile._on ? ToggleState.On : ToggleState.Off;
        public void Toggle()
        {
            if (!Tile._available) throw new ElementNotEnabledException();
            Tile.Toggle();
        }
    }
}

/// <summary>
/// Sistema no estilo de uma Central de Controle: quatro azulejos de conexão (Bateria, Wi-Fi, Bluetooth, Microfone),
/// um cartão com os sliders grossos (volume, brilho, contraste) e outro com os dispositivos conectados.
/// </summary>
public sealed class SystemPage : PollingPage, ICardPage
{
    public string PageId => "system";
    bool RenderOnly => (Window.GetWindow(View) as IslandWindow ?? IslandWindow.Instance) is { RenderOnly: true };
    public CardBoard Board { get; }
    public ScrollViewer? Scroller { get; private set; }
    public void Relayout(bool animate = false, bool force = false) => Board.Layout(CardCatalog.For(PageId), animate, force);
    public override IEnumerable<FrameworkElement> RevealTargets =>
        new FrameworkElement[] { _header }.Concat(Board.Cards.Select(c => (FrameworkElement)c.Holder));

    readonly AyaHeader _header = AyaKit.Header("monitor", "Sistema");
    // Conexões
    readonly BatteryGlyph _batGlyph = new() { Width = 22, Height = 12 };
    readonly TextBlock _batPct = K.Num("", 22, K.Fg);
    readonly TextBlock _micState = K.T("Em uso", 11.5, K.Orange, true);
    readonly ConnTile _bat, _wifi, _bt, _mic;
    int _btCount = -1;
    // Controles
    readonly PillSlider _vol = new() { Fill = K.AccentGradient, Height = 28, TrackHeight = 20 };
    readonly TextBlock _volNum = K.Num("", 12, K.Fg);
    readonly Button _mute;
    readonly StackPanel _bri = new();
    // Dispositivos
    readonly StackPanel _devices = new() { Orientation = Orientation.Horizontal };
    readonly TextBlock _devEmpty = K.T("", 11.5, K.Label);
    ScrollViewer? _devScroll;
    bool _devCompact = true;   // começa baixo para os anéis não forçarem rolagem; FitTiles abre quando há altura
    bool _devFresh = true;     // próxima montagem é uma "entrada" (varredura dos LEDs desde 0)
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromSeconds(20) };

    static readonly Brush ShadeLeft = Shade(255, 0), ShadeRight = Shade(0, 255);

    static Brush Shade(byte from, byte to)
    {
        var c = Color.FromRgb(0x12, 0x13, 0x11);      // meio do degradê do cartão (K.Surface): com K.BgColor ficava uma tarja
        var b = new LinearGradientBrush(Color.FromArgb(from, c.R, c.G, c.B), Color.FromArgb(to, c.R, c.G, c.B), 0);
        b.Freeze();
        return b;
    }

    static IconHost TileIcon(string id, bool lit, bool available = true) =>
        Ico.Make(id, 17, lit ? K.Ink : available ? K.Dim : K.Muted, 1.8);

    public SystemPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });

        _header.Margin = new Thickness(0, 0, 0, K.Gap / 4);
        _header.SizeChanged += (_, e) => { if (e.WidthChanged) _header.ShowDate(e.NewSize.Width >= 440); };
        Root.Children.Add(_header);

        // Duas colunas; as duas linhas da grade repartem a altura: os azulejos ocupam as duas, e Controles e
        // Dispositivos esticam até a base deles (topos e bases alinhados).
        Board = new CardBoard(2, new[] { "1.08*", "1*" }, null, false, K.Gap, starRows: true);

        // ---------- Conexões: azulejos 2×2 direto no vidro
        _bat = new ConnTile("Bateria", false, _batPct);
        _wifi = new ConnTile("Wi-Fi", true);
        _bt = new ConnTile("Bluetooth", true);
        _mic = new ConnTile("Microfone", false, _micState);
        var tiles = K.Rows("*", "*");
        tiles.ColumnDefinitions.Add(new ColumnDefinition());
        tiles.ColumnDefinitions.Add(new ColumnDefinition());
        var all = new[] { _bat, _wifi, _bt, _mic };
        for (int i = 0; i < all.Length; i++)
        {
            int r = i / 2, col = i % 2;
            all[i].Margin = new Thickness(col * 4, r * 4, (1 - col) * 4, (1 - r) * 4);
            tiles.Children.Add(all[i].At(r, col));
        }
        // Pela altura do próprio cartão: ele pode ter sido levado para outra página.
        tiles.SizeChanged += (_, e) => { foreach (var tile in all) tile.SetCompact(e.NewSize.Height < 196); };
        _ = new MovableCard("system.connections", "Conexões", tiles, 1, 2);

        // ---------- Controles: sliders grossos com o ícone dentro
        _mute = K.IconBtn("\uE767", "Silenciar", () => { Svc.Audio.Muted = !Svc.Audio.Muted; SyncVol(); }, 13, 22, 22, K.Ink);
        _mute.Padding = new Thickness(0);
        _mute.HorizontalAlignment = HorizontalAlignment.Left;
        _mute.Margin = new Thickness(-1, 0, 0, 0);
        _mute.Content = TileIcon("volume", true);
        var ctl = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        ctl.Children.Add(CtlRow(_mute, "Volume", _vol, _volNum, 0));
        ctl.Children.Add(_bri);
        var g2 = K.Rows("auto", "*");
        g2.Children.Add(FK.Header(Ico.Make("sun", 13, K.Faint, 1.8), "Controles"));
        g2.Children.Add(ctl.At(row: 1));
        var c2 = FK.Card(g2);
        // Respiro fixo: o anel do cartão se ajusta só quando o tamanho muda.
        c2.Padding = new Thickness(K.Gap, 9, K.Gap, 9);
        _ = new MovableCard("system.controls", "Controles", c2);

        // ---------- Dispositivos conectados
        var g3 = K.Rows("auto", "*");
        g3.Children.Add(FK.Header(Ico.Make("headphones", 13, K.Faint, 1.8), "Dispositivos"));
        // uma fileira só, rolando para o lado com a roda do mouse quando há muitos aparelhos
        var sc = new ScrollViewer { Content = _devices, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalAlignment = VerticalAlignment.Center };
        SmoothScroll.Attach(sc, sideways: true);
        // Degradê desenhado por cima (nunca OpacityMask, que apaga o ClearType dos nomes).
        var shadeL = new Border { Width = 22, HorizontalAlignment = HorizontalAlignment.Left, Background = ShadeLeft, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        var shadeR = new Border { Width = 22, HorizontalAlignment = HorizontalAlignment.Right, Background = ShadeRight, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        void Fade()
        {
            bool over = sc.ScrollableWidth > 0.5;
            shadeL.Visibility = over && sc.HorizontalOffset > 0.5 ? Visibility.Visible : Visibility.Collapsed;
            shadeR.Visibility = over && sc.HorizontalOffset < sc.ScrollableWidth - 0.5 ? Visibility.Visible : Visibility.Collapsed;
        }
        sc.ScrollChanged += (_, _) => Fade();
        _devEmpty.TextWrapping = TextWrapping.Wrap;
        sc.SizeChanged += (_, e) =>
        {
            _devEmpty.MaxWidth = Math.Max(1, e.NewSize.Width - 4);
            Fade();
            FitTiles();
        };
        _devScroll = sc;
        var devHost = new Grid { Margin = new Thickness(-4, 6, -4, 0) };
        devHost.Children.Add(sc);
        devHost.Children.Add(shadeL);
        devHost.Children.Add(shadeR);
        g3.Children.Add(devHost.At(row: 1));
        g3.SizeChanged += (_, _) => FitTiles();
        var c3 = FK.Card(g3);
        c3.Padding = new Thickness(K.Gap, 9, K.Gap, 9);
        _ = new MovableCard("system.devices", "Dispositivos", c3);

        // A grade fica num ScrollViewer só para o caso de o usuário trazer mais cartões do que cabem: com os cartões na
        // altura do conteúdo não há o que rolar, e a barra some.
        var sv = K.Scroll(Board.Host);
        Scroller = sv;
        Root.Children.Add(sv.At(row: 1));

        // O mínimo acompanha o viewport nos dois sentidos. Cartões extras ainda podem rolar.
        sv.SizeChanged += (_, e) =>
        {
            var margin = Board.Host.Margin;
            Board.Host.MinHeight = Math.Max(0, e.NewSize.Height - margin.Top - margin.Bottom);
            bool low = e.NewSize.Height < 196;
            // Ilha no tamanho mínimo: as duas fileiras cabem sem rolar.
            c2.Padding = c3.Padding = new Thickness(K.Gap, low ? 5 : 9, K.Gap, low ? 4 : 9);
            ctl.Margin = new Thickness(0, low ? 0 : 4, 0, 0);
            devHost.Margin = new Thickness(-4, low ? 0 : 6, -4, 0);
        };

        _vol.Changed += v => { Svc.Audio.SetLevel(v); SyncVol(); };
        _wifi.Toggled += async on =>
        {
            _wifi.Busy = true;
            try
            {
                await Svc.Network.SetWifiAsync(on);
                await Task.Delay(700);
                if (!Polling) return;
                await Svc.Network.RefreshAsync();
                if (Polling) SyncWifi();
            }
            catch (Exception e) { Log.Write(e); }
            finally { _wifi.Busy = false; }
        };
        _bt.Toggled += async on =>
        {
            _bt.Busy = true;
            try
            {
                await Svc.Bluetooth.SetAsync(on);
                await Task.Delay(500);
                if (!Polling) return;
                await Svc.Bluetooth.RefreshAsync();
                if (Polling) SyncBt();
            }
            catch (Exception e) { Log.Write(e); }
            finally { _bt.Busy = false; }
        };
        _t.Tick += async (_, _) => { try { await LoadAsync(); } catch (Exception e) { Log.Write(e); } };
        SyncBat(); SyncWifi(); SyncBt(); SyncMic(); SyncVol();
    }

    protected override async void StartPolling()
    {
        _header.Start();
        Relayout();
        if (RenderOnly)
        {
            _t.Stop();
            SyncBat(); SyncVol(); SyncMic();
            SyncWifi(); SyncBt(); BuildDevices(); BuildDisplays();
            return;
        }
        Svc.Battery.Changed += SyncBat; Svc.Audio.VolumeChanged += SyncVol; Svc.Audio.MicChanged += SyncMic;
        SyncBat(); SyncVol(); SyncMic();
        BuildDevices();
        try { await LoadAsync(); }
        catch (Exception e) { Log.Write(e); }
    }

    protected override void StopPolling()
    {
        _header.Stop();
        Svc.Battery.Changed -= SyncBat; Svc.Audio.VolumeChanged -= SyncVol; Svc.Audio.MicChanged -= SyncMic;
        _t.Stop();
        _loadVersion++;
        _devFresh = true;
    }

    void SyncBat()
    {
        var b = Svc.Battery;
        if (b.HasBattery) _batGlyph.Set(Math.Max(0, b.Percent), b.Charging);
        _batPct.Text = b.HasBattery ? $"{b.Percent}%" : "";
        _bat.Set(!b.HasBattery ? "Na tomada" : b.Charging ? "Carregando" : "Na bateria", false, K.Accent,
            b.HasBattery ? _batGlyph : TileIcon("zap", false));
    }

    void SyncWifi()
    {
        var n = Svc.Network; bool? on = n.WifiOn;
        string sub = on == null ? "Indisponível" : on == false ? "Desligado" : n.Connected && n.Ssid.Length > 0 ? n.Ssid : "Sem conexão";
        _wifi.Set(sub, on == true, K.Accent, TileIcon(on == true ? "wifi" : "wifi-off", on == true, on != null), on != null);
    }

    void SyncBt()
    {
        var b = Svc.Bluetooth; bool? on = b.RadioOn;
        int n = b.Devices.Count;
        string sub = on == null ? "Indisponível" : on == false ? "Desligado" : n == 0 ? "Ligado" : n == 1 ? "1 conectado" : $"{n} conectados";
        _bt.Set(sub, on == true, K.Accent, TileIcon("bluetooth", on == true, on != null), on != null);
        // Um aparelho conectou: pulso curto de confirmação no disco do Bluetooth.
        if (_btCount >= 0 && n > _btCount && MotionOn) Motion.Pulse(_bt.Disc, 1.3);
        _btCount = n;
    }

    void SyncVol()
    {
        // Volume e Muted consultam o endpoint de áudio diretamente, sem cache.
        if (RenderOnly)
        {
            if (_volNum.Text.Length == 0) _volNum.Text = "—";
            return;
        }
        float v = Svc.Audio.Volume;
        bool muted = Svc.Audio.Muted, off = muted || v <= 0.001f;
        _vol.Value = v;
        var fill = muted ? K.Muted : K.AccentGradient;
        if (!ReferenceEquals(_vol.Fill, fill)) _vol.Fill = fill;
        _volNum.Text = Math.Round(v * 100).ToString(CultureInfo.InvariantCulture) + "%";
        _mute.Content = TileIcon(off ? "volume-off" : v < 0.4f ? "volume-low" : "volume", true);
        _mute.ToolTip = muted ? "Ativar som" : "Silenciar";
        AutomationProperties.SetName(_mute, muted ? "Ativar som" : "Silenciar");
    }

    void SyncMic()
    {
        var a = Svc.Audio;
        bool monitored = Settings.Current.MonitorMicrophone;
        bool use = monitored && a.MicInUse;
        _micState.Visibility = use ? Visibility.Visible : Visibility.Collapsed;
        string sub = !monitored ? "Sem monitoramento" : use ? string.Join(", ", a.MicApps) : "Livre";
        _mic.Set(sub, use, K.Orange, TileIcon("mic", use));
    }

    int _loadVersion;

    async Task LoadAsync()
    {
        if (RenderOnly || !Polling) return;
        _t.Stop();
        int version = _loadVersion;
        try
        {
            await Svc.Network.RefreshAsync();
            if (version != _loadVersion) return;
            SyncWifi();
            await Svc.Bluetooth.RefreshAsync();
            if (version != _loadVersion) return;
            SyncBt(); BuildDevices();
            if (_bri.Children.Count == 0) await Svc.Brightness.RefreshAsync();
            if (version == _loadVersion) BuildDisplays();
        }
        finally
        {
            // A próxima rodada começa 20 s após a conclusão, mesmo em adaptadores lentos.
            if (Polling && version == _loadVersion) _t.Start();
        }
    }

    /// <summary>Escolhe o layout dos blocos pela altura que sobra no card (nome e % embaixo só quando cabem).</summary>
    void FitTiles()
    {
        // a lista é centralizada (mede só o conteúdo), então a altura livre vem da linha do card que a contém
        if (_devScroll?.Parent is not Grid { Parent: Grid g } || g.RowDefinitions.Count < 2 || g.RowDefinitions[1].ActualHeight <= 0) return;
        _devCompact = g.RowDefinitions[1].ActualHeight - 6 < 112;
        foreach (var t in _devices.Children.OfType<DeviceTile>()) t.SetCompact(_devCompact);
    }

    void BuildDevices()
    {
        var list = Svc.Bluetooth.Devices;
        if (list.Count == 0)
        {
            _devices.Children.Clear();
            _devEmpty.Text = Svc.Bluetooth.RadioOn == false ? "Bluetooth desligado" : "Nenhum dispositivo conectado";
            _devEmpty.Margin = new Thickness(4, 4, 0, 0);
            _devices.Children.Add(_devEmpty);
            _devFresh = true;
            return;
        }
        _devices.Children.Remove(_devEmpty);
        // reaproveita os blocos existentes (só animam o que mudou); remove quem desconectou e adiciona quem chegou
        var old = _devices.Children.OfType<DeviceTile>().ToDictionary(t => t.Id);
        foreach (var t in old.Values.Where(t => list.All(d => d.Id != t.Id)).ToList()) _devices.Children.Remove(t);
        int i = 0;
        foreach (var d in list)
        {
            double delay = 0.12 + i * 0.07;
            if (old.TryGetValue(d.Id, out var tile))
            {
                tile.Update(d, _devFresh, delay);
                if (_devFresh && MotionOn) Motion.Reveal(tile, delay - 0.08, 10, 0.9);
            }
            else
            {
                tile = new DeviceTile(d);
                tile.SetCompact(_devCompact);
                _devices.Children.Insert(Math.Min(i, _devices.Children.Count), tile);
                tile.Update(d, true, delay);
                if (MotionOn) Motion.Reveal(tile, delay - 0.08, 10, 0.9);
            }
            i++;
        }
        FitTiles();
        _devFresh = false;
    }

    List<DisplayDevice> _drawn = new();
    List<(uint, uint)> _levels = new();

    void BuildDisplays()
    {
        // A releitura de 20 em 20 s não pode trocar a barra embaixo do mouse ou de quem está no teclado.
        var devs = Svc.Brightness.Devices;
        var levels = devs.Select(d => (d.Cur, d.CCur)).ToList();
        if (_bri.Children.Count > 0 && devs.SequenceEqual(_drawn)
            && (_bri.IsMouseCaptureWithin || _bri.IsKeyboardFocusWithin || levels.SequenceEqual(_levels))) return;
        (_drawn, _levels) = (devs.ToList(), levels);
        _bri.Children.Clear();
        if (devs.Count == 0)
        {
            var t = K.T("Brilho indisponível: nenhum monitor com controle por software (DDC/CI).", 11.5, K.Label);
            t.TextWrapping = TextWrapping.Wrap;
            _bri.Children.Add(t.M(0, 4, 0, 0));
            return;
        }
        for (int i = 0; i < devs.Count; i++)
        {
            var d = devs[i];
            // Com mais de uma tela cada uma vira um bloco próprio, com o nome em cima. Separação por respiro.
            if (devs.Count > 1)
            {
                var n = K.Cap(d.Name, 10.5, K.Label);
                n.Margin = new Thickness(4, i == 0 ? 4 : 10, 0, 0); n.ToolTip = d.Name;
                _bri.Children.Add(n);
            }
            string suffix = devs.Count > 1 ? " · " + d.Name : "";
            _bri.Children.Add(Slider("sun", "Brilho" + suffix, d.Min, d.Max, d.Cur, v => Svc.Brightness.SetBrightness(d, v), 4));
            if (d.HasContrast) _bri.Children.Add(Slider("contrast", "Contraste" + suffix, d.CMin, d.CMax, d.CCur, v => Svc.Brightness.SetContrast(d, v), 4));
        }
    }

    /// <summary>Linha padrão dos controles: barra grossa com o ícone dentro, à esquerda, e o valor ao lado.</summary>
    static Grid CtlRow(FrameworkElement icon, string label, PillSlider s, TextBlock num, double top)
    {
        var g = K.Cols("*", "44");
        g.Margin = new Thickness(0, top, 0, 0);
        s.ToolTip = label;
        AutomationProperties.SetName(s, label);
        g.Children.Add(s);
        icon.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(icon);
        num.HorizontalAlignment = HorizontalAlignment.Right;
        g.Children.Add(num.At(col: 1).Vc());
        return g;
    }

    static UIElement Slider(string icon, string label, uint min, uint max, uint cur, Action<uint> set, double top)
    {
        var s = new PillSlider { Value = max > min ? (cur - min) / (double)(max - min) : 0, Fill = K.AccentGradient, Height = 28, TrackHeight = 20 };
        var num = K.Num(Math.Round(s.Value * 100).ToString(CultureInfo.InvariantCulture) + "%", 12, K.Fg);
        // Envio serializado e com borda final: um único worker grava sempre o último valor pedido.
        // Antes o filtro de 90 ms descartava o valor final (soltar o slider logo após um envio deixava o brilho errado)
        // e vários Task.Run em paralelo podiam gravar fora de ordem.
        long pend = -1; int busy = 0;
        void Pump()
        {
            if (Interlocked.Exchange(ref busy, 1) != 0) return;
            Task.Run(() =>
            {
                try
                {
                    long p;
                    while ((p = Interlocked.Exchange(ref pend, -1)) >= 0)
                    {
                        set((uint)p);
                        Thread.Sleep(70);
                    }
                }
                finally
                {
                    Volatile.Write(ref busy, 0);
                    if (Volatile.Read(ref pend) >= 0) Pump();
                }
            });
        }
        s.Changed += v =>
        {
            num.Text = Math.Round(v * 100).ToString(CultureInfo.InvariantCulture) + "%";
            Interlocked.Exchange(ref pend, (long)(min + v * (max - min)));
            Pump();
        };
        var mark = Ico.Make(icon, 13, K.Ink, 1.9);
        mark.HorizontalAlignment = HorizontalAlignment.Left;
        mark.Margin = new Thickness(3.5, 0, 0, 0);
        return CtlRow(mark, label, s, num, top);
    }
}

/// <summary>Um arquivo da bandeja num botão qualquer: abrir, arrastar para fora e o menu de contexto.</summary>
static class FileItem
{
    public static void Open(TrayFile file)
    {
        // Um clique na ilha é para ver um arquivo. "Relatório.pdf.exe" chegou sozinho da internet: quem decide rodar vê o nome
        // inteiro no Explorador, com o aviso do Windows.
        if (Outside.Runs(file.Path) && (file.Auto || Outside.Downloaded(file.Path)))
        {
            Reveal(file);
            Hub.Notify("Arquivos", "Isto é um programa", Outside.FileName(file.Name, 60) + " pode mexer neste PC. Se você confia nele, abra pelo Explorador.", false);
            return;
        }
        try { Process.Start(new ProcessStartInfo(file.Path) { UseShellExecute = true }); }
        catch (Exception e) { Log.Write(e); Hub.Notify("Arquivos", "Não foi possível abrir", file.Name, false); }
    }

    static void Reveal(TrayFile file)
    {
        // Uma aspa no caminho terminaria o argumento do Explorador; nenhum arquivo de verdade tem uma.
        if (file.Path.Contains('"')) return;
        try { Process.Start(Native.Explorer, "/select,\"" + file.Path + "\"")?.Dispose(); }
        catch (Exception e) { Log.Write(e); }
    }

    /// <param name="file">Lido no começo do gesto e mantido até o fim: um download que chega no meio dele troca o
    /// arquivo da linha, mas não o que o usuário apertou.</param>
    public static void Attach(Button button, Func<TrayFile?> file)
    {
        Point? down = null;
        TrayFile? held = null, target = null;
        button.PreviewMouseLeftButtonDown += (_, e) => { down = e.GetPosition(button); held = file(); };
        button.PreviewKeyDown += (_, _) => held = null;
        button.Click += (_, _) => { if ((held ?? file()) is { } f) Open(f); held = null; };
        button.ContextMenuOpening += (_, _) => target = file();
        button.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || down == null) return;
            if ((e.GetPosition(button) - down.Value).Length < 8) return;
            down = null;
            if (held is { } f && (File.Exists(f.Path) || Directory.Exists(f.Path)))
                DragDrop.DoDragDrop(button, new DataObject(DataFormats.FileDrop, new[] { f.Path }), DragDropEffects.Copy | DragDropEffects.Move);
        };
        var menu = new ContextMenu();
        void Item(string text, Action<TrayFile> run)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => { if (target is { } f) run(f); };
            menu.Items.Add(item);
        }
        Item("Abrir", Open);
        Item("Mostrar no Explorador", Reveal);
        Item("Remover da lista (não apaga o arquivo)", f => Svc.Files.Remove(f));
        button.ContextMenu = menu;
    }
}

/// <summary>
/// Painel Arquivos do ambiente unificado Prateleira/Arquivos: lista de arquivos arrastados,
/// monitoramento de downloads e capturas de tela e acesso rápido ao Explorador.
/// </summary>
sealed class FilesPanel : Grid
{
    readonly WrapPanel _tiles = new();
    internal int TileCount => _tiles.Children.Count;
    readonly Button _dl, _ss, _clear;
    readonly StackPanel _empty;
    bool _shown;

    public FilesPanel()
    {
        IsVisibleChanged += (_, _) => ReleaseHiddenTiles();
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });

        var top = new WrapPanel { Margin = new Thickness(4, 8, 4, 8) };
        _dl = K.TextBtn("Downloads", () => Toggle(true)); _ss = K.TextBtn("Capturas de tela", () => Toggle(false));
        top.Children.Add(_dl); top.Children.Add(_ss.M(6, 0, 0, 0));
        var add = K.TextBtn("+ Adicionar", Pick, true);
        top.Children.Add(add.M(6, 0, 0, 0));
        _clear = K.TextBtn("Esvaziar", () => Svc.Files.Clear());
        top.Children.Add(_clear.M(6, 0, 0, 0));
        top.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            bool compact = e.NewSize.Width < 462;
            ((TextBlock)_ss.Content).Text = compact ? "Capturas" : "Capturas de tela";
            foreach (Button button in top.Children)
                button.Padding = new Thickness(compact ? 9 : 13, 0, compact ? 9 : 13, 0);
        };
        Children.Add(top.At(row: 0));

        _empty = AyaKit.EmptyState(Ico.Make("folder", 28, K.Dim, 1.4),
            "Nenhum arquivo", "Arraste arquivos para cá ou clique em Adicionar.");
        var host = new Grid { Margin = new Thickness(4, 0, 4, 0) };
        host.Children.Add(K.Scroll(_tiles));
        host.Children.Add(_empty);
        Children.Add(host.At(row: 1));
        SyncToggles();
    }

    public void Shown()
    {
        if (_shown) return;
        _shown = true;
        Svc.Files.Items.CollectionChanged += OnChange;
        SyncToggles();
        Rebuild();
    }

    public void Hidden()
    {
        if (!_shown) return;
        _shown = false;
        Svc.Files.Items.CollectionChanged -= OnChange;
        ReleaseHiddenTiles();
    }

    void ReleaseHiddenTiles()
    {
        if (!_shown && !IsVisible) ClearTiles();
    }

    void ClearTiles()
    {
        // Encerra as entradas antes de remover os botões, mesmo com o relógio de animações pausado.
        foreach (FrameworkElement tile in _tiles.Children) Motion.Rest(tile);
        _tiles.Children.Clear();
    }

    void OnChange(object? s, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => Rebuild();

    void Toggle(bool downloads)
    {
        if (downloads) Settings.Current.WatchDownloads = !Settings.Current.WatchDownloads;
        else Settings.Current.WatchScreenshots = !Settings.Current.WatchScreenshots;
        Settings.Apply(); SyncToggles();
    }

    void SyncToggles()
    {
        _dl.Background = Settings.Current.WatchDownloads ? K.StrokeHi : K.Card;
        _ss.Background = Settings.Current.WatchScreenshots ? K.StrokeHi : K.Card;
        _dl.ToolTip = "Monitoramento automático da pasta Downloads: " + (Settings.Current.WatchDownloads ? "ativo" : "inativo");
        _ss.ToolTip = "Monitoramento automático da pasta de capturas: " + (Settings.Current.WatchScreenshots ? "ativo" : "inativo");
    }

    void Pick()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Adicionar arquivos" };
        if (dlg.ShowDialog() == true) foreach (var f in dlg.FileNames) Svc.Files.Add(f);
    }

    void Rebuild()
    {
        ClearTiles();
        _clear.IsEnabled = Svc.Files.Items.Count > 0;
        _empty.Visibility = Svc.Files.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        int i = 0;
        foreach (var f in Svc.Files.Items)
        {
            var t = Tile(f);
            if (i < 12) K.FadeIn(t, i * 30, 6);
            _tiles.Children.Add(t); i++;
        }
    }

    static readonly string[] ImgExt = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" };

    UIElement Tile(TrayFile f)
    {
        var s = new StackPanel { Width = 80 };
        UIElement thumb;
        if (ImgExt.Contains(System.IO.Path.GetExtension(f.Path).ToLowerInvariant()) && File.Exists(f.Path))
        {
            try
            {
                // Uma imagem pequena no disco pode abrir gigante na memória: o tamanho é lido antes, sem decodificar.
                using (var file = System.IO.File.OpenRead(f.Path))
                    if (BitmapDecoder.Create(file, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0] is var head && (long)head.PixelWidth * head.PixelHeight > 100_000_000)
                        throw new NotSupportedException();
                var bi = new BitmapImage();
                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 120; bi.UriSource = new Uri(f.Path); bi.EndInit(); bi.Freeze();
                thumb = new Image { Source = bi, Stretch = Stretch.UniformToFill };
            }
            catch { thumb = K.Glyph("\uE8B9", 22); }
        }
        else thumb = K.Glyph(Directory.Exists(f.Path) ? "\uE8B7" : "\uE8A5", 22, K.Dim);

        var tb = new Border { Width = 60, Height = 50, CornerRadius = new CornerRadius(10), Background = K.CardStrong, Child = thumb, HorizontalAlignment = HorizontalAlignment.Center };
        if (thumb is FrameworkElement thumbFe) K.RoundClip(thumbFe, 9);
        s.Children.Add(tb);
        var name = K.T(Outside.FileName(f.Name, 15), 10, K.Fg); name.TextAlignment = TextAlignment.Center; name.Margin = new Thickness(0, 3, 0, 0);
        s.Children.Add(name);
        if (f.Auto) { var o = K.T(f.Origin == "Downloads" ? "↓ novo" : "▣ nova", 9, K.Sky); o.HorizontalAlignment = HorizontalAlignment.Center; s.Children.Add(o); }

        var btn = new Button { Content = s, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(4), Background = K.Clear, Tag = new CornerRadius(12), ToolTip = Outside.Line(f.Path, 1000) };
        btn.Style = K.Ghost;
        FK.Accessible(btn, Outside.Line(f.Name));
        Interaction.Press(btn, 0.96);
        FileItem.Attach(btn, () => f);
        return btn;
    }
}
