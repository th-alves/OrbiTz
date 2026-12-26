using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace TzOrbity;

/// <summary>
/// Pílula de conexão no estilo de uma Central de Controle: disco que acende quando ligado, título e subtítulo; ligada, a
/// pílula inteira ganha um banho da mesma cor. Quando alterna (Wi-Fi, Bluetooth), ela toda é o interruptor.
/// </summary>
sealed class ConnTile : Border
{
    readonly Grid _grid = new();
    readonly TextBlock _title, _sub = K.T("", 11.5, K.Label);
    readonly FrameworkElement? _value;
    readonly string _name;
    readonly bool _toggle;
    bool _on, _available = true;
    const double NarrowNumber = 154, NarrowWord = 190;     // largura da pílula em que cabem o nome e "100%", ou uma palavra
    readonly Grid? _valueHost;
    string _subText = "";
    static readonly Brush Rest = K.Hex("#12FFFFFF"), Over = K.Hex("#1FFFFFFF");
    static readonly Brush DiscOff = K.Hex("#1CFFFFFF");
    Brush _wash = Rest, _washOver = Over;

    public Border Disc { get; } = new() { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = DiscOff, VerticalAlignment = VerticalAlignment.Center };
    /// <summary>Ignora cliques enquanto o rádio ainda está mudando de estado.</summary>
    public bool Busy;
    public event Action<bool>? Toggled;

    public ConnTile(string name, bool toggle, FrameworkElement? value = null)
    {
        _name = name; _toggle = toggle; _value = value;
        _title = K.T(name, 13, K.Fg, true);
        Background = Rest;
        MinHeight = 38; MaxHeight = 84;

        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = K.GL("*") });
        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _grid.Children.Add(Disc);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 0) };
        words.Children.Add(_title);
        words.Children.Add(_sub);
        _grid.Children.Add(words.At(col: 1));
        if (value != null)
        {
            _valueHost = new Grid { Margin = new Thickness(5, 0, 0, 0) };
            _valueHost.Children.Add(value.Vc());
            _grid.Children.Add(_valueHost.At(col: 2));
        }
        Child = _grid;
        SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) SyncNarrow();
            if (!e.HeightChanged) return;
            Disc.Width = Disc.Height = e.NewSize.Height >= 62 ? 42 : 32;
            Disc.CornerRadius = new CornerRadius(Disc.Height / 2);
            // O disco acompanha a ponta da pílula; na alta ele encosta mais, para "Microfone" caber inteiro.
            CornerRadius = new CornerRadius(e.NewSize.Height / 2);
            Padding = new Thickness(Math.Clamp((e.NewSize.Height - Disc.Height) / 2, 3, 13), 0, e.NewSize.Height >= 62 ? 8 : 14, 0);
        };
        AutomationProperties.SetName(this, name);

        if (!toggle) return;
        FK.Focusable(this, name);
        Cursor = Cursors.Hand;
        Interaction.Press(this, 0.96);
        MouseEnter += (_, _) => { if (_available) Background = _washOver; };
        MouseLeave += (_, _) => Background = _wash;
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
        Disc.Background = _on ? K.Accent : DiscOff;
        Wash(_on ? K.Accent : null);
        if (Disc.Child is IconHost icon) icon.Stroke = _on ? K.Ink : K.Dim;
        if (Settings.Current.Animate) Motion.Pulse(Disc, 1.18);
        Toggled?.Invoke(_on);
    }

    void Wash(Brush? ink)
    {
        _wash = ink == null ? Rest : AyaKit.Soft(ink, 0x1F);
        _washOver = ink == null ? Over : AyaKit.Soft(ink, 0x2E);
        Background = _available && _toggle && IsMouseOver ? _washOver : _wash;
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
        Disc.Background = lit ? ink : DiscOff;
        Wash(lit ? ink : null);
        // Indisponível apaga pela cor (opacidade sobre o texto em repouso desligaria o ClearType).
        _title.Foreground = available ? K.Fg : K.Muted;
        _sub.Foreground = available ? K.Label : K.Muted;
        ToolTip = $"{_name}: {sub}";
        if (_toggle)
        {
            Cursor = available ? Cursors.Hand : Cursors.Arrow;
            Focusable = available;
            KeyboardNavigation.SetIsTabStop(this, available);
            AutomationProperties.SetHelpText(this, sub);
        }
        else AutomationProperties.SetName(this, $"{_name}: {sub}");
    }

    /// <summary>Na pílula estreita, a porcentagem toma o lugar da legenda (que continua na dica): lado a lado os dois sairiam cortados.</summary>
    void SyncNarrow()
    {
        // Quem liga e desliga o valor é a página: aqui só se esconde o lugar dele.
        var text = _value is TextBlock { Visibility: Visibility.Visible, Text.Length: > 0 } t ? t.Text : "";
        bool word = text.Length > 4;
        bool narrow = ActualWidth > 0 && text.Length > 0 && ActualWidth < (word ? NarrowWord : NarrowNumber);
        // "Em uso" só sai de cena: o disco aceso já diz isso, e a legenda traz o nome do app.
        _sub.Text = narrow && !word ? text : _subText;
        if (_valueHost != null) _valueHost.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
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
/// Sistema no estilo de uma Central de Controle: quatro pílulas de conexão (Bateria, Wi-Fi, Bluetooth, Microfone), os
/// aparelhos conectados em anéis e, ao lado, as cápsulas de brilho e contraste das telas (o volume mora no Mixer). Tudo direto no vidro, sem cartões,
/// e na altura mínima da ilha: até quatro cápsulas aparecem juntas; com mais telas, um seletor mostra uma por vez.
/// </summary>
public sealed class SystemPage : PollingPage, ICardPage
{
    public string PageId => "system";
    bool RenderOnly => (Window.GetWindow(View) as IslandWindow ?? IslandWindow.Instance) is { RenderOnly: true };
    public CardBoard Board { get; }
    public ScrollViewer? Scroller { get; private set; }
    public void Relayout(bool animate = false, bool force = false) 
    {
        Board.Layout(CardCatalog.For(PageId), animate, force);
        FillColumn();
    }
    public override IEnumerable<FrameworkElement> RevealTargets =>
        new FrameworkElement[] { _header }.Concat(Board.Cards.Select(c => (FrameworkElement)c.Holder));

    readonly AyaHeader _header = AyaKit.Header("monitor", "Sistema");
    // Conexões
    readonly BatteryGlyph _batGlyph = new() { Width = 22, Height = 12 };
    readonly TextBlock _batPct = K.Num("", 13, K.Fg);
    readonly TextBlock _micState = K.T("Em uso", 11.5, K.Orange, true);
    readonly ConnTile _bat, _wifi, _bt, _mic;
    int _btCount = -1;
    // Controles
    readonly Grid _controls = new() { Margin = new Thickness(0, -4, 0, -4) };
    readonly Border _screens = new() { Height = 28, CornerRadius = new CornerRadius(14), Background = K.Hex("#12FFFFFF"), Padding = new Thickness(3) };
    bool _screensRead;
    string? _screen;           // monitor escolhido no seletor (a chave dele)
    // Dispositivos
    readonly StackPanel _devices = new() { Orientation = Orientation.Horizontal };
    readonly TextBlock _devEmpty = K.T("", 11.5, K.Label);
    readonly StackPanel _devNone = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 0) };
    Grid? _devHost;
    bool _devFresh = true;     // próxima montagem é uma "entrada" (varredura dos LEDs desde 0)
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromSeconds(20) };

    static IconHost TileIcon(string id, bool lit, bool available = true) =>
        Ico.Make(id, 17, lit ? K.Ink : available ? K.Dim : K.Muted, 1.8);

    public SystemPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });

        _header.Margin = new Thickness(0, 0, 0, K.Gap / 4);
        _header.SizeChanged += (_, e) => { if (e.WidthChanged) _header.ShowDate(e.NewSize.Width >= 440); };
        Root.Children.Add(_header);

        // Duas colunas: conexões e, embaixo, aparelhos; os controles ocupam as duas linhas ao lado.
        Board = new CardBoard(2, new[] { "1.08*", "1*" }, null, false, K.Gap, starRows: true);

        // ---------- Conexões: pílulas 2×2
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
        _ = new MovableCard("system.connections", "Conexões", tiles);

        // ---------- Controles: cápsulas com o ícone, o nome e o valor dentro
        PlaceControls(Array.Empty<LevelPill>(), false, 0);
        _ = new MovableCard("system.controls", "Controles", _controls, 1, 2);

        // ---------- Dispositivos conectados: uma fileira de anéis; muitos aparelhos andam para o lado com a roda
        var sc = new ScrollViewer { Content = _devices, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
        SmoothScroll.Attach(sc, sideways: true);
        _devEmpty.TextWrapping = TextWrapping.Wrap;
        _devNone.Children.Add(Ico.Make("headphones", 18, K.Muted, 1.7).Vc());
        _devNone.Children.Add(_devEmpty.M(10, 0, 0, 0));
        _devHost = new Grid { MinHeight = 60 };
        _devHost.Children.Add(sc);
        _devHost.SizeChanged += (_, e) => { _devEmpty.MaxWidth = Math.Max(1, e.NewSize.Width - 36); FitTiles(); };
        _ = new MovableCard("system.devices", "Dispositivos", _devHost);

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
        };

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
        SyncBat(); SyncWifi(); SyncBt(); SyncMic();
    }

    protected override async void StartPolling()
    {
        _header.Start();
        Relayout();
        if (RenderOnly)
        {
            _t.Stop();
            SyncBat(); SyncMic();
            SyncWifi(); SyncBt(); BuildDevices(); BuildDisplays();
            return;
        }
        Svc.Battery.Changed += SyncBat; Svc.Audio.MicChanged += SyncMic;
        SyncBat(); SyncMic();
        BuildDevices();
        try { await LoadAsync(); }
        catch (Exception e) { Log.Write(e); }
    }

    protected override void StopPolling()
    {
        _header.Stop();
        Svc.Battery.Changed -= SyncBat; Svc.Audio.MicChanged -= SyncMic;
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

    async Task LoadScreensAsync(int version)
    {
        // Uma vez só: sem monitor compatível, a busca pelo DDC/CI se repetiria a cada rodada.
        if (!_screensRead) await Svc.Brightness.RefreshAsync();
        if (version != _loadVersion) return;
        _screensRead = true;
        BuildDisplays();
    }

    async Task LoadAsync()
    {
        if (RenderOnly || !Polling) return;
        _t.Stop();
        int version = _loadVersion;
        try
        {
            // As telas não esperam o Wi-Fi e o Bluetooth: a coluna delas ficava vazia até os dois responderem.
            var screens = LoadScreensAsync(version);
            await Svc.Network.RefreshAsync();
            if (version != _loadVersion) return;
            SyncWifi();
            await Svc.Bluetooth.RefreshAsync();
            if (version != _loadVersion) return;
            SyncBt(); BuildDevices();
            await screens;
        }
        finally
        {
            // A próxima rodada começa 20 s após a conclusão, mesmo em adaptadores lentos.
            if (Polling && version == _loadVersion) _t.Start();
        }
    }

    /// <summary>Até dois aparelhos, nome ao lado do anel; mais que isso, embaixo; quando nem assim cabem, só o anel e a %.</summary>
    void FitTiles()
    {
        if (_devHost is not { ActualWidth: > 0 } host) return;
        var tiles = _devices.Children.OfType<DeviceTile>().ToList();
        if (tiles.Count == 0) return;
        double w = host.ActualWidth;
        var look = tiles.Count * 88 > w ? DeviceLook.Mini : host.ActualHeight >= 112 ? DeviceLook.Full
            : tiles.Count * 150 <= w + 8 ? DeviceLook.Row : DeviceLook.Small;
        foreach (var t in tiles) t.SetLook(look);
    }

    /// <summary>Sem aparelhos, as conexões ocupam a coluna inteira: a linha vazia só repetia o que a pílula do Bluetooth diz.</summary>
    void FillColumn()
    {
        var top = Board.Cards.FirstOrDefault(c => c.Id == "system.connections")?.Holder;
        var low = Board.Cards.FirstOrDefault(c => c.Id == "system.devices")?.Holder;
        if (low == null) return;
        // Só quando um está embaixo do outro: os cartões podem ter sido reordenados.
        bool pair = top != null && Grid.GetColumn(top) == Grid.GetColumn(low) && Grid.GetRow(low) == Grid.GetRow(top) + 1;
        bool alone = pair && Svc.Bluetooth.Devices.Count == 0;
        low.Visibility = alone ? Visibility.Collapsed : Visibility.Visible;
        if (pair) Grid.SetRowSpan(top!, alone ? 2 : 1);
    }

    void BuildDevices()
    {
        FillColumn();
        var list = Svc.Bluetooth.Devices;
        if (list.Count == 0)
        {
            _devices.Children.Clear();
            _devEmpty.Text = Svc.Bluetooth.RadioOn == false ? "Bluetooth desligado" : "Nenhum dispositivo conectado";
            _devices.Children.Add(_devNone);
            _devFresh = true;
            return;
        }
        _devices.Children.Remove(_devNone);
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
        if (_drawn.Count > 0 && devs.SequenceEqual(_drawn)
            && (_controls.IsMouseCaptureWithin || _controls.IsKeyboardFocusWithin || levels.SequenceEqual(_levels))) return;
        (_drawn, _levels) = (devs.ToList(), levels);
        ShowScreen(_screen);
    }

    const int Together = 4;      // cápsulas que cabem na altura mínima da ilha

    /// <summary>
    /// Todas as telas juntas enquanto couberem, cada cápsula com o nome da sua. Com mais que isso, uma por vez no seletor,
    /// que não sai do lugar: a tela sem contraste guarda o espaço da cápsula que falta.
    /// </summary>
    void ShowScreen(string? key)
    {
        if (_drawn.Count == 0) { PlaceControls(Array.Empty<LevelPill>(), false, 0); return; }
        static int Count(DisplayDevice x) => x.HasContrast ? 2 : 1;
        if (_drawn.Sum(Count) <= Together)
        {
            var all = _drawn.SelectMany(x => Pills(x, _drawn.Count > 1)).ToList();
            PlaceControls(all, false, all.Count);
            return;
        }
        var d = _drawn.FirstOrDefault(x => x.Key == key) ?? _drawn.FirstOrDefault(x => x.Primary) ?? _drawn[0];
        _screen = d.Key;
        BuildScreens(d);
        PlaceControls(Pills(d, false), true, _drawn.Max(Count));
    }

    List<LevelPill> Pills(DisplayDevice d, bool named)
    {
        string suffix = _drawn.Count > 1 ? " · " + d.Name : "";
        var pills = new List<LevelPill> { Slider("sun", "Brilho", suffix, named, d.Min, d.Max, d.Cur, v => Svc.Brightness.SetBrightness(d, v)) };
        if (d.HasContrast) pills.Add(Slider("contrast", "Contraste", suffix, named, d.CMin, d.CMax, d.CCur, v => Svc.Brightness.SetContrast(d, v)));
        return pills;
    }

    void BuildScreens(DisplayDevice now)
    {
        bool hadFocus = _screens.IsKeyboardFocusWithin;
        var row = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        Button? chosen = null;
        foreach (var d in _drawn)
        {
            bool on = ReferenceEquals(d, now);
            var name = K.T(d.Name, 11.5, on ? K.Fg : K.Label, on);
            var b = new Button
            {
                Style = K.Ghost, Height = 22, Padding = new Thickness(8, 0, 8, 0), Tag = new CornerRadius(11), Content = name,
                Background = on ? K.Hex("#24FFFFFF") : K.Clear, ToolTip = d.Name, Cursor = on ? Cursors.Arrow : Cursors.Hand
            };
            FK.Accessible(b, "Controles de " + d.Name);
            AutomationProperties.SetItemStatus(b, on ? "selecionado" : "");
            b.Click += (_, _) => { if (_screen != d.Key) ShowScreen(d.Key); };
            row.Children.Add(b);
            if (on) chosen = b;
        }
        _screens.Child = row;
        if (hadFocus) chosen?.Focus();
    }

    /// <summary>O seletor de monitor (se precisar dele) e as cápsulas dele, com a mesma altura; sem monitor compatível, o aviso.</summary>
    void PlaceControls(IReadOnlyList<LevelPill> screen, bool many, int slots)
    {
        _controls.Children.Clear();
        _controls.RowDefinitions.Clear();
        static RowDefinition PillRow() => new() { Height = K.GL("1*"), MaxHeight = 90 };
        void Add(FrameworkElement el, bool stretch)
        {
            int row = _controls.RowDefinitions.Count;
            _controls.RowDefinitions.Add(stretch ? PillRow() : new RowDefinition { Height = GridLength.Auto });
            // Metade do vão de cada lado: com o vão só em cima, a primeira cápsula saía mais alta que as outras.
            el.Margin = new Thickness(0, 4, 0, 4);
            _controls.Children.Add(el.At(row: row));
        }
        // As folgas de cima e de baixo só aparecem numa ilha alta, quando as cápsulas já estão na altura máxima.
        void Slack() => _controls.RowDefinitions.Add(new RowDefinition { Height = K.GL("0.001*") });
        Slack();
        if (many) Add(_screens, false);
        foreach (var pill in screen) Add(pill, true);
        for (int i = screen.Count; i < slots; i++) _controls.RowDefinitions.Add(PillRow());
        if (screen.Count == 0)
            Add(_screensRead || RenderOnly
                ? AyaKit.EmptyState(Ico.Make("sun", 26, K.Dim, 1.4), "Sem controle de tela", "Nenhum monitor aceita ajuste por software (DDC/CI).")
                : AyaKit.EmptyState(Ico.Make("sun", 26, K.Dim, 1.4), "Procurando telas", "Vendo quais aceitam ajuste de brilho."), false);
        Slack();
    }

    static LevelPill Slider(string icon, string label, string suffix, bool named, uint min, uint max, uint cur, Action<uint> set)
    {
        // Brilho no acento e contraste em branco: dá para saber qual é qual sem ler.
        var s = new LevelPill(Ico.Make(icon, 16, K.Ink, 1.9), named ? label + suffix : label) { Value = max > min ? (cur - min) / (double)(max - min) : 0, Fill = icon == "sun" ? K.AccentGradient : Light, ToolTip = label + suffix };
        AutomationProperties.SetName(s, label + suffix);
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
            Interlocked.Exchange(ref pend, (long)(min + v * (max - min)));
            Pump();
        };
        return s;
    }

    static readonly Brush Light = K.Hex("#FFE4E6EA");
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
