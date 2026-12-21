using Shapes = System.Windows.Shapes;

namespace TzIsland;

/// <summary>
/// Sistema: no mesmo estilo da Início. Uma caixa com o que se liga/desliga (Bateria, Wi-Fi, Bluetooth, Microfone),
/// outra com os controles deslizantes (Volume, Brilho) e uma terceira, empilhada, com os dispositivos conectados.
/// </summary>
public sealed class SystemPage : PollingPage, ICardPage
{
    public string PageId => "system";
    bool RenderOnly => (Window.GetWindow(View) as IslandWindow ?? IslandWindow.Instance) is { RenderOnly: true };
    public CardBoard Board { get; }
    public ScrollViewer? Scroller { get; private set; }
    public void Relayout(bool animate = false, bool force = false) => Board.Layout(CardCatalog.For(PageId), animate, force);
    public override IEnumerable<FrameworkElement> RevealTargets =>
        Root.Children.OfType<StackPanel>().Cast<FrameworkElement>().Concat(Board.Cards.Select(c => (FrameworkElement)c.Holder));
    // Bateria
    readonly BatteryGlyph _batGlyph = new() { Width = 30, Height = 16 };
    readonly TextBlock _batPct = K.Num("", 15), _batSub = K.T("", 10.5, K.Label);
    // Wi-Fi
    readonly Border _wifiIcon = new() { Width = 20, Height = 20 };
    readonly TextBlock _wifiSub = K.T("", 10.5, K.Label);
    readonly SwitchToggle _wifiSw = new SwitchToggle().Named("Wi-Fi");
    // Bluetooth
    readonly Border _btIcon = new() { Width = 20, Height = 20 };
    readonly TextBlock _btSub = K.T("", 10.5, K.Label);
    int _btCount = -1;
    bool _compactConnections;
    readonly SwitchToggle _btSw = new SwitchToggle().Named("Bluetooth");
    // Microfone
    readonly Border _micIcon = new() { Width = 20, Height = 20 };
    readonly TextBlock _micSub = K.T("", 10.5, K.Label), _micState = K.T("", 11, K.Label, true);
    // Controles
    readonly PillSlider _vol = new() { Fill = K.AccentGradient, Height = 16 };
    readonly TextBlock _volNum = K.Num("", 11.5, K.Fg);
    readonly Button _mute;
    readonly StackPanel _bri = new();
    readonly StackPanel _devices = new() { Orientation = Orientation.Horizontal };
    readonly TextBlock _devEmpty = K.T("", 11, K.Label);
    ScrollViewer? _devScroll;
    bool _devFresh = true;     // próxima montagem é uma "entrada" (varredura dos LEDs desde 0)
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromSeconds(20) };

    static Border Circle(UIElement inner)
        => new() { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = K.Raised, BorderBrush = K.Stroke, BorderThickness = new Thickness(1), Child = inner, HorizontalAlignment = HorizontalAlignment.Left };

    static Grid Row(UIElement icon, string title, TextBlock sub, UIElement? right)
    {
        var g = K.Cols("44", "*", "auto");
        g.MinHeight = 36;
        g.Children.Add(icon);
        var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        sub.SetBinding(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding("Text") { Source = sub });
        tx.Children.Add(K.T(title, 13, K.Fg, true)); tx.Children.Add(sub.M(0, 1, 0, 0));
        g.Children.Add(tx.At(col: 1));
        if (right != null) { ((FrameworkElement)right).VerticalAlignment = VerticalAlignment.Center; g.Children.Add(right.At(col: 2)); }
        return g;
    }

    static void SetIcon(Border host, string id, Brush stroke) => host.Child = Ico.Make(id, 18, stroke, 1.7);

    public SystemPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });

        Root.Children.Add(K.PageHead("monitor", "Sistema"));

        // Duas colunas; as duas linhas da grade repartem a altura, então "Controles" e "Dispositivos" esticam até a base
        // de "Conexões" (topos e bases alinhados) e o vão entre eles é o mesmo das colunas. Antes cada um ficava com a
        // altura do próprio conteúdo e sobrava um buraco maior entre os dois do que entre as colunas.
        Board = new CardBoard(2, new[] { "1.08*", "1*" }, null, false, K.Gap, starRows: true);

        // ---------- Caixa 1: itens ativáveis
        // Linhas em estrela com um mínimo apertado: o cartão ocupa as duas linhas da grade e os quatro itens se
        // distribuem nela, sem os ~75 px de intervalo que a linha esticada da página abria entre eles.
        var rows = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        for (int i = 0; i < 4; i++)
            rows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 44 });
        int rowIdx = 0;
        void AddRow(Grid row) { Grid.SetRow(row, rowIdx++); rows.Children.Add(row); }
        var batIcon = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = K.Track, HorizontalAlignment = HorizontalAlignment.Left, Child = _batGlyph };
        _batGlyph.HorizontalAlignment = HorizontalAlignment.Center; _batGlyph.VerticalAlignment = VerticalAlignment.Center; _batGlyph.Width = 22; _batGlyph.Height = 12;
        AddRow(Row(batIcon, "Bateria", _batSub, _batPct));
        AddRow(Row(Circle(_wifiIcon), "Wi-Fi", _wifiSub, _wifiSw));
        AddRow(Row(Circle(_btIcon), "Bluetooth", _btSub, _btSw));
        AddRow(Row(Circle(_micIcon), "Microfone", _micSub, _micState));
        foreach (var sw in new[] { _wifiSw, _btSw }) { sw.RenderTransformOrigin = new Point(1, 0.5); sw.RenderTransform = new ScaleTransform(0.85, 0.85); }
        _wifiIcon.HorizontalAlignment = _btIcon.HorizontalAlignment = _micIcon.HorizontalAlignment = HorizontalAlignment.Center;
        _wifiIcon.VerticalAlignment = _btIcon.VerticalAlignment = _micIcon.VerticalAlignment = VerticalAlignment.Center;

        var g1 = K.Rows("auto", "*");
        g1.Children.Add(FK.Header(Ico.Make("wifi", 13, K.Faint, 1.8), "Conexões"));
        g1.Children.Add(rows.At(row: 1));
        var c1 = FK.Card(g1);
        _ = new MovableCard("system.connections", "Conexões", c1, 1, 2);

        // ---------- Caixa 2: controles deslizantes
        // Volume no topo e brilho na base do cartão (como no cartão Bateria do Início): o espaço livre vira respiro entre
        // as duas faixas em vez de um vazio no pé. Com mais de um monitor, cada tela entra embaixo com o próprio nome.
        // Duas linhas iguais: com Volume e Brilho presos nas pontas (auto/*/auto) o cartão esticado virava um vão
        // no meio; repartindo a altura, cada controle cai no centro da sua metade e o respiro fica parelho.
        var ctl = K.Rows("*", "*");
        ctl.Margin = new Thickness(0, 8, 0, 0);
        // O cartão acompanha a coluna dos vizinhos; sem telas para o brilho (ou com uma só), o grupo inteiro
        // fica centrado em vez de colar no topo e deixar o resto vazio.
        _bri.VerticalAlignment = VerticalAlignment.Center;
        _mute = K.IconBtn("\uE767", "Silenciar", () => { Svc.Audio.Muted = !Svc.Audio.Muted; SyncVol(); }, 13, 26, 24, K.Fg);
        ctl.Children.Add(CtlRow(_mute, "Volume", _vol, _volNum, 0));
        ctl.Children.Add(_bri.At(row: 1));
        var g2 = K.Rows("auto", "*");
        g2.Children.Add(FK.Header(Ico.Make("sun", 13, K.Faint, 1.8), "Controles"));
        g2.Children.Add(ctl.At(row: 1));
        var c2 = FK.Card(g2);
        _ = new MovableCard("system.controls", "Controles", c2);

        // ---------- Caixa 3: dispositivos conectados (itens individuais empilhados)
        var g3 = K.Rows("auto", "*");
        g3.Children.Add(FK.Header(Ico.Make("headphones", 13, K.Faint, 1.8), "Dispositivos"));
        // uma fileira só, rolando para o lado com a roda do mouse quando há muitos aparelhos
        var sc = new ScrollViewer { Content = _devices, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(-4, 6, -4, 0), VerticalAlignment = VerticalAlignment.Center };
        sc.PreviewMouseWheel += (_, e) => { if (sc.ScrollableWidth <= 0) return; sc.ScrollToHorizontalOffset(sc.HorizontalOffset - e.Delta * 0.5); e.Handled = true; };
        void Fade()
        {
            if (sc.ScrollableWidth <= 0.5) { sc.OpacityMask = null; return; }
            double w = Math.Max(1, sc.ActualWidth), f = 22 / w;
            bool l = sc.HorizontalOffset > 0.5, r = sc.HorizontalOffset < sc.ScrollableWidth - 0.5;
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            g.GradientStops.Add(new GradientStop(l ? Colors.Transparent : Colors.Black, 0));
            g.GradientStops.Add(new GradientStop(Colors.Black, f));
            g.GradientStops.Add(new GradientStop(Colors.Black, 1 - f));
            g.GradientStops.Add(new GradientStop(r ? Colors.Transparent : Colors.Black, 1));
            sc.OpacityMask = g;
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
        g3.Children.Add(sc.At(row: 1));
        g3.SizeChanged += (_, _) => FitTiles();
        var c3 = FK.Card(g3);
        _ = new MovableCard("system.devices", "Dispositivos", c3);

        foreach (var card in new[] { c1, c2, c3 })
            card.SizeChanged += (_, e) =>
            {
                bool compact = e.NewSize.Width < 265 || e.NewSize.Height < (card == c1 ? 230 : 100);
                card.Padding = compact ? new Thickness(12, 8, 12, 8) : K.CardPad;
            };
        rows.SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < 228;
            if (narrow == _compactConnections) return;
            _compactConnections = narrow;
            SyncBat(); SyncWifi(); SyncBt(); SyncMic();
        };

        // A grade fica num ScrollViewer só para o caso de o usuário trazer mais cartões do que cabem: com os cartões na
        // altura do conteúdo não há o que rolar, e a barra some. (O MinHeight = altura do viewport forçava a grade a
        // ficar 4 px mais alta que o viewport — a margem do topo — e a página ganhava uma barra de rolagem sempre.)
        var sv = K.Scroll(Board.Host);
        Scroller = sv;
        Root.Children.Add(sv.At(row: 1));

        // O mínimo acompanha o viewport nos dois sentidos. Cartões extras ainda podem rolar.
        sv.SizeChanged += (_, e) =>
        {
            var margin = Board.Host.Margin;
            Board.Host.MinHeight = Math.Max(0, e.NewSize.Height - margin.Top - margin.Bottom);
            foreach (var row in rows.RowDefinitions) row.MinHeight = e.NewSize.Height < 234 ? 36 : 44;
        };

        _vol.Changed += v => { Svc.Audio.Volume = (float)v; if (Svc.Audio.Muted && v > 0) Svc.Audio.Muted = false; _volNum.Text = Math.Round(v * 100).ToString(CultureInfo.InvariantCulture) + "%"; };
        _wifiSw.Toggled += async on =>
        {
            _wifiSw.IsHitTestVisible = false;
            try
            {
                await Svc.Network.SetWifiAsync(on);
                await Task.Delay(700);
                if (!Polling) return;
                await Svc.Network.RefreshAsync();
                if (Polling) SyncWifi();
            }
            finally { _wifiSw.IsHitTestVisible = true; }
        };
        _btSw.Toggled += async on =>
        {
            _btSw.IsHitTestVisible = false;
            try
            {
                await Svc.Bluetooth.SetAsync(on);
                await Task.Delay(500);
                if (!Polling) return;
                await Svc.Bluetooth.RefreshAsync();
                if (Polling) SyncBt();
            }
            finally { _btSw.IsHitTestVisible = true; }
        };
        _t.Tick += async (_, _) => await LoadAsync();
        SyncBat(); SyncWifi(); SyncBt(); SyncMic(); SyncVol();
    }

    protected override async void StartPolling()
    {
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
        await LoadAsync();
    }

    protected override void StopPolling()
    {
        Svc.Battery.Changed -= SyncBat; Svc.Audio.VolumeChanged -= SyncVol; Svc.Audio.MicChanged -= SyncMic;
        _t.Stop();
        _loadVersion++;
        _devFresh = true;
    }

    void SyncBat()
    {
        var b = Svc.Battery;
        _batGlyph.Set(b.HasBattery ? Math.Max(0, b.Percent) : 100, b.HasBattery && b.Charging);
        _batPct.Text = b.HasBattery ? $"{b.Percent}%" : "";
        _batSub.Text = b.HasBattery ? (b.Charging ? "Carregando" : "Operando na bateria") : _compactConnections ? "Na tomada" : "Sem bateria · ligado na tomada";
    }

    void SyncWifi()
    {
        var n = Svc.Network; bool? on = n.WifiOn;
        SetIcon(_wifiIcon, on == true ? "wifi" : "wifi-off", on == true ? K.Accent : K.Muted);
        _wifiSub.Text = on == null ? (_compactConnections ? "Indisponível" : "Indisponível neste PC") : on == false ? "Desligado" : n.Connected && n.Ssid.Length > 0 ? n.Ssid : "Sem conexão";
        _wifiSw.IsOn = on == true; _wifiSw.Opacity = on == null ? 0.35 : 1; _wifiSw.IsHitTestVisible = on != null;
    }

    void SyncBt()
    {
        var b = Svc.Bluetooth; bool? on = b.RadioOn;
        SetIcon(_btIcon, "bluetooth", on == true ? K.Accent : K.Muted);
        int n = b.Devices.Count;
        // Um aparelho conectou: pulso curto de confirmação no ícone do Bluetooth.
        if (_btCount >= 0 && n > _btCount && MotionOn) Motion.Pulse(_btIcon, 1.3);
        _btCount = n;
        _btSub.Text = on == null ? (_compactConnections ? "Indisponível" : "Indisponível neste PC") : on == false ? "Desligado"
            : _compactConnections ? (n == 0 ? "Ligado" : n == 1 ? "1 conectado" : $"{n} conectados")
            : n == 0 ? "Ligado · nenhum dispositivo conectado" : n == 1 ? "1 dispositivo conectado" : $"{n} dispositivos conectados";
        _btSw.IsOn = on == true; _btSw.Opacity = on == null ? 0.35 : 1; _btSw.IsHitTestVisible = on != null;
    }

    void SyncVol()
    {
        // Volume e Muted consultam o endpoint de áudio diretamente, sem cache.
        if (RenderOnly)
        {
            if (_volNum.Text.Length == 0) _volNum.Text = "—";
            return;
        }
        _vol.Value = Svc.Audio.Volume;
        _volNum.Text = Math.Round(Svc.Audio.Volume * 100).ToString(CultureInfo.InvariantCulture) + "%";
        bool off = Svc.Audio.Muted || Svc.Audio.Volume <= 0.001f;
        _mute.Content = Ico.Make(off ? "volume-off" : Svc.Audio.Volume < 0.4f ? "volume-low" : "volume", 17, off ? K.Muted : K.Fg, 1.7);
    }

    void SyncMic()
    {
        var a = Svc.Audio;
        bool monitored = Settings.Current.MonitorMicrophone;
        bool use = monitored && a.MicInUse;
        SetIcon(_micIcon, "mic", use ? K.Orange : K.Muted);
        _micState.Text = use ? "Em uso" : "Livre";
        _micState.Foreground = use ? K.Orange : K.Label;
        _micState.Visibility = _compactConnections || !monitored ? Visibility.Collapsed : Visibility.Visible;
        _micSub.Text = !monitored ? "Sem monitoramento"
            : use ? string.Join(", ", a.MicApps)
            : _compactConnections ? "Livre" : "Nenhum app gravando áudio";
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
        if (_devScroll?.Parent is not Grid g || g.RowDefinitions.Count < 2 || g.RowDefinitions[1].ActualHeight <= 0) return;
        bool compact = g.RowDefinitions[1].ActualHeight - 6 < 112;
        foreach (var t in _devices.Children.OfType<DeviceTile>()) t.SetCompact(compact);
    }

    void BuildDevices()
    {
        var list = Svc.Bluetooth.Devices;
        if (list.Count == 0)
        {
            _devices.Children.Clear();
            _devEmpty.Text = Svc.Bluetooth.RadioOn == false ? "Bluetooth desligado" : "Nenhum dispositivo conectado";
            _devEmpty.Margin = new Thickness(0, 4, 0, 0);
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
                if (_devFresh) Motion.Reveal(tile, delay - 0.08, 10, 0.9);
            }
            else
            {
                tile = new DeviceTile(d);
                _devices.Children.Insert(Math.Min(i, _devices.Children.Count), tile);
                tile.Update(d, true, delay);
                Motion.Reveal(tile, delay - 0.08, 10, 0.9);
            }
            i++;
        }
        FitTiles();
        _devFresh = false;
    }

    void BuildDisplays()
    {
        _bri.Children.Clear();
        var devs = Svc.Brightness.Devices;
        if (devs.Count == 0)
        {
            var t = K.T("Brilho indisponível: nenhum monitor com controle por software (DDC/CI).", 10.5, K.Label);
            t.TextWrapping = TextWrapping.Wrap;
            _bri.Children.Add(t);
            return;
        }
        for (int i = 0; i < devs.Count; i++)
        {
            var d = devs[i];
            // Com mais de uma tela cada uma vira um bloco próprio: nome em caixa alta alinhado à coluna dos rótulos,
            // seguido de brilho (e contraste, quando o monitor expõe DDC/CI). Separação por respiro, não por traço.
            if (i > 0) _bri.Children.Add(new Border { Height = 10, Background = Brushes.Transparent, IsHitTestVisible = false });
            if (devs.Count > 1)
            {
                var n = K.Cap(d.Name, 8.5, K.Label);
                n.Margin = new Thickness(28, i == 0 ? 0 : 2, 0, 2); n.ToolTip = d.Name;
                _bri.Children.Add(n);
            }
            _bri.Children.Add(Slider("sun", "Brilho", d.Min, d.Max, d.Cur, v => Svc.Brightness.SetBrightness(d, v), devs.Count > 1 ? 4 : 0));
            if (d.HasContrast) _bri.Children.Add(Slider("contrast", "Contraste", d.CMin, d.CMax, d.CCur, v => Svc.Brightness.SetContrast(d, v), 6));
        }
    }

    /// <summary>Linha padrão dos controles: ícone, rótulo, barra e valor, sempre nas mesmas colunas.</summary>
    static Grid CtlRow(UIElement icon, string label, PillSlider s, TextBlock num, double top)
    {
        var g = K.Cols("26", "auto", "*", "40");
        g.Margin = new Thickness(0, top, 0, 0);
        ((FrameworkElement)icon).VerticalAlignment = VerticalAlignment.Center;
        ((FrameworkElement)icon).HorizontalAlignment = HorizontalAlignment.Left;
        g.Children.Add(icon);
        var caption = K.T(label, 12, K.Dim);
        g.Children.Add(caption.At(col: 1).Vc().M(9, 0, 10, 0));
        s.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(s, label);
        g.SizeChanged += (_, e) => caption.Visibility = e.NewSize.Width < 205 ? Visibility.Collapsed : Visibility.Visible;
        g.Children.Add(s.At(col: 2).M(2, 0, 10, 0).Vc());
        num.HorizontalAlignment = HorizontalAlignment.Right;
        g.Children.Add(num.At(col: 3).Vc());
        return g;
    }

    static UIElement Slider(string icon, string label, uint min, uint max, uint cur, Action<uint> set, double top)
    {
        var s = new PillSlider { Value = max > min ? (cur - min) / (double)(max - min) : 0, ToolTip = label, Fill = K.AccentGradient, Height = 16 }.Named(label);
        var num = K.Num(Math.Round(s.Value * 100).ToString(CultureInfo.InvariantCulture) + "%", 11.5, K.Fg);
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
        return CtlRow(Ico.Make(icon, 15, K.Label, 1.7), label, s, num, top);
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
        var name = K.T(f.Name, 10, K.Fg); name.TextAlignment = TextAlignment.Center; name.Margin = new Thickness(0, 3, 0, 0);
        s.Children.Add(name);
        if (f.Auto) { var o = K.T(f.Origin == "Downloads" ? "↓ novo" : "▣ nova", 9, K.Sky); o.HorizontalAlignment = HorizontalAlignment.Center; s.Children.Add(o); }

        var btn = new Button { Content = s, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(4), Background = K.Clear, Tag = new CornerRadius(12), ToolTip = f.Path };
        btn.Style = K.Ghost;
        FK.Accessible(btn, f.Name);
        Interaction.Press(btn, 0.96);
        btn.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(f.Path) { UseShellExecute = true }); } catch { } };
        Point? down = null;
        btn.PreviewMouseLeftButtonDown += (_, e) => down = e.GetPosition(btn);
        btn.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || down == null) return;
            if ((e.GetPosition(btn) - down.Value).Length < 8) return;
            down = null;
            if (File.Exists(f.Path) || Directory.Exists(f.Path))
                DragDrop.DoDragDrop(btn, new DataObject(DataFormats.FileDrop, new[] { f.Path }), DragDropEffects.Copy | DragDropEffects.Move);
        };
        var menu = new ContextMenu();
        var open = new MenuItem { Header = "Abrir" }; open.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(f.Path) { UseShellExecute = true }); } catch { } };
        var show = new MenuItem { Header = "Mostrar no Explorador" }; show.Click += (_, _) => Process.Start("explorer.exe", "/select,\"" + f.Path + "\"");
        var rem = new MenuItem { Header = "Remover da lista (não apaga o arquivo)" }; rem.Click += (_, _) => Svc.Files.Remove(f);
        menu.Items.Add(open); menu.Items.Add(show); menu.Items.Add(rem);
        btn.ContextMenu = menu;
        return btn;
    }
}

/// <summary>
/// AI Agent Monitor: Real-time telemetry dashboard tracking connected autonomous AI workers,
/// execution phases, progress indicators, and official quota usage metrics.
/// </summary>
public sealed class AiPage : PageBase
{
    readonly StackPanel _list = new();
    readonly StackPanel _empty;
    readonly TextBlock _foot = K.T("As métricas mostram apenas os dados de uso disponíveis.", 10, K.Faint);

    public AiPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        // Cabeçalho das outras páginas, com a faísca do módulo no lugar do ícone de linha.
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 4, 10) };
        head.Children.Add(Brand.Sparkle(14, K.Fg).Vc());
        head.Children.Add(K.T("Agentes de IA", K.CompactTitleSize, K.Fg, true).M(7, 0, 0, 0).Vc());
        Root.Children.Add(head);
        _empty = AyaKit.EmptyState(Brand.Sparkle(28, K.Dim), "Nenhum agente detectado",
            "Abra o Claude, o Codex ou o Cursor para acompanhar o status aqui.");
        var host = new Grid();
        host.Children.Add(K.Scroll(_list));
        host.Children.Add(_empty);
        Root.Children.Add(host.At(row: 1));
        _foot.TextWrapping = TextWrapping.Wrap; _foot.Margin = new Thickness(4, 6, 4, 0);
        Root.Children.Add(_foot.At(row: 2));
    }

    public override void Shown() { Svc.Agents.Changed += Rebuild; Rebuild(); }
    public override void Hidden() { Svc.Agents.Changed -= Rebuild; }

    static (string text, Brush color) Label(AgentState s) => s switch
    {
        AgentState.Working => ("Em execução", K.Green),
        AgentState.NeedsInput => ("Aguardando você", K.Orange),
        AgentState.Done => ("Concluído", K.Sky),
        AgentState.Idle => ("Disponível", K.Dim),
        AgentState.Unavailable => ("Indisponível", K.Red),
        _ => ("Offline", K.Faint)
    };

    void Rebuild()
    {
        _list.Children.Clear();
        bool on = Settings.Current.IsOn("ai");
        _empty.Visibility = on && Svc.Agents.Statuses.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (!on) { _list.Children.Add(K.T("Módulo de Agentes de IA desativado nas Configurações.", 12, K.Dim)); return; }
        foreach (var a in Svc.Agents.Statuses)
        {
            var g = K.Cols("40", "*", "auto");
            var badge = Brand.BadgeFor(a.Name, a.Letter, a.ColorHex, 34);
            badge.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(badge);

            var s = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            var (lbl, col) = Label(a.State);
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            head.Children.Add(K.T(a.Name, 13, K.Fg, true));
            head.Children.Add(K.T("  ·  " + lbl, 11, col, true).Vc());
            s.Children.Add(head);
            if (a.Message.Length > 0) s.Children.Add(K.T(a.Message, 11, K.Dim));
            if (a.Progress != null)
            {
                var bar = new ProgressBar
                {
                    Height = 2.5,
                    Minimum = 0,
                    Maximum = 100,
                    Value = a.Progress.Value,
                    Foreground = K.AccentGradient,
                    Background = K.Track,
                    BorderThickness = new Thickness(0),
                    Margin = new Thickness(0, 4, 0, 0)
                };
                s.Children.Add(bar);
            }
            if (a.Note.Length > 0) { var n = K.T(a.Note, 9, K.Faint); n.ToolTip = a.Note; s.Children.Add(n); }
            g.Children.Add(s.At(col: 1));

            var rings = new StackPanel { Orientation = Orientation.Horizontal };
            if (a.UsageSession != null || a.UsageWeekly != null)
            {
                rings.Children.Add(Ring("sessão", a.UsageSession));
                rings.Children.Add(Ring("semana", a.UsageWeekly));
            }
            else rings.Children.Add(K.T("limites: sem telemetria", 10, K.Faint).Vc());
            g.Children.Add(rings.At(col: 2));

            var card = K.CardBox(g, 14, new Thickness(12));
            card.Margin = new Thickness(0, 0, 0, 6);
            _list.Children.Add(card);
        }
    }

    static UIElement Ring(string cap, double? v)
    {
        var s = new StackPanel { Margin = new Thickness(6, 0, 0, 0) };
        s.Children.Add(new RingGauge { Value = v, Width = 46, Height = 46 });
        var c = K.T(cap, 9, K.Faint); c.HorizontalAlignment = HorizontalAlignment.Center; s.Children.Add(c);
        return s;
    }
}

/// <summary>
/// Camera Mirror: Quick private video check with low latency, hardware feed cycling
/// and automatic sensor liberation upon dismissal.
/// </summary>
public sealed class MirrorPage : PageBase
{
    bool _renderOnly;
    // A MOLDURA tem a proporção do quadro da câmera (ver Fit): preencher a célula do painel cortava a cena nas
    // laterais e ajustar pela imagem deixava faixa. Com a moldura na proporção certa, a imagem preenche sem sobra.
    readonly Image _view = new() { Stretch = Stretch.UniformToFill, RenderTransformOrigin = new Point(0.5, 0.5) };
    readonly Grid _stage = new();                                   // área disponível para a moldura
    readonly Border _frame;
    double _ar = 16.0 / 9;                                          // proporção do quadro, até a câmera dizer a dela
    readonly TextBlock _status = K.T("Câmera inativa", 12, K.Dim), _cam = K.T("", 12, K.Fg, true), _err = K.T("", 11, K.Red);
    readonly Button _toggle;
    readonly Dropdown _res = new("Resolução da câmera")
    {
        // Os formatos só existem com o dispositivo aberto: sem a câmera ligada a lista teria só "Automática".
        DisabledHint = "Ligue a câmera para ver as resoluções que ela oferece.",
        Margin = new Thickness(0, 6, 0, 0)
    };
    // Taxa de quadros separada da resolução: só aparece quando o formato atual oferece mais de 30 fps (ver SyncQuality).
    readonly Dropdown _fps = new("Taxa de quadros");
    readonly StackPanel _fpsBox = new();
    List<(string Id, string Name)> _cams = new();
    Window? _fullscreen;
    int _idx, _generation;
    bool _active, _busy, _fmtBusy;

    public MirrorPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.Children.Add(K.PageHead("camera", "Espelho"));     // mesmo cabeçalho das demais páginas
        var g = K.Cols("*", "230");
        ApplyFlip();
        System.Windows.Automation.AutomationProperties.SetName(_view, "Imagem da câmera");
        System.Windows.Automation.AutomationProperties.SetName(_stage, "Prévia da câmera");
        System.Windows.Automation.AutomationProperties.SetName(_cam, "Câmera selecionada");
        System.Windows.Automation.AutomationProperties.SetLiveSetting(_status, System.Windows.Automation.AutomationLiveSetting.Polite);
        _view.Cursor = Cursors.Hand; _view.ToolTip = "Clique para ver em tela cheia (Esc fecha)";
        // Tela cheia com um clique: a prévia minúscula não serve para conferir enquadramento.
        _view.MouseLeftButtonDown += (_, e) => { e.Handled = true; OpenFullscreen(); };
        var mirrorInner = K.RoundClip(new Grid { Children = { _view, _status } }, 15);
        _frame = new Border
        {
            CornerRadius = new CornerRadius(16), Background = K.Surface, BorderBrush = K.CardStroke,
            BorderThickness = new Thickness(1), Child = mirrorInner,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        _status.HorizontalAlignment = HorizontalAlignment.Center; _status.VerticalAlignment = VerticalAlignment.Center;
        _stage.Children.Add(_frame);
        _stage.Margin = new Thickness(0, 0, 12, 0);
        _stage.SizeChanged += (_, _) => Fit();
        g.Children.Add(_stage);

        var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var nav = K.Cols("auto", "*", "auto", "auto"); nav.Margin = new Thickness(0, 0, 0, 8);
        nav.Children.Add(K.IconBtn("\uE76B", "Câmera anterior", () => Cycle(-1), 12, 28, 28));
        _cam.TextAlignment = TextAlignment.Center; nav.Children.Add(_cam.At(col: 1).Vc());
        nav.Children.Add(K.IconBtn("\uE76C", "Próxima câmera", () => Cycle(1), 12, 28, 28).At(col: 2));
        nav.Children.Add(K.IconBtn("\uE8AB", "Espelhar imagem", () => { Settings.Current.MirrorFlip = !Settings.Current.MirrorFlip; Settings.Apply(); ApplyFlip(); }, 12, 28, 28).At(col: 3));
        s.Children.Add(nav);
        _toggle = K.TextBtn("Ativar câmera", () => _ = ToggleAsync(), true);
        s.Children.Add(_toggle);
        _res.Picked += i => _ = PickResolutionAsync(i);
        s.Children.Add(_res);
        _fpsBox.Visibility = Visibility.Collapsed;
        _fpsBox.Children.Add(K.Cap("Taxa de quadros").M(0, 8, 0, 4));
        _fps.Margin = new Thickness(0, 0, 0, 0);
        _fps.Picked += i => _ = PickFpsAsync(i);
        _fpsBox.Children.Add(_fps);
        s.Children.Add(_fpsBox);
        _err.TextWrapping = TextWrapping.Wrap; s.Children.Add(_err.M(0, 8, 0, 0));
        var priv = K.T("A câmera é liberada imediatamente ao sair desta tela. Nenhum dado é salvo.", 10, K.Faint);
        priv.TextWrapping = TextWrapping.Wrap; s.Children.Add(priv.M(0, 10, 0, 0));
        g.Children.Add(K.Scroll(s).At(col: 1));
        Root.Children.Add(g.At(row: 1));
    }

    public override bool KeepOpen => Svc.Camera.Requested;

    public override async void Shown()
    {
        if (_active) return;
        _active = true;
        int generation = ++_generation;
        _renderOnly = (Window.GetWindow(View) as IslandWindow ?? IslandWindow.Instance) is { RenderOnly: true };
        if (_renderOnly)
        {
            SyncCam(); OnState();
            return;
        }
        Svc.Camera.FrameUpdated += OnFrame; Svc.Camera.StateChanged += OnState;
        _cams.Clear(); _idx = 0;
        _cam.ToolTip = null;
        _cam.Text = "Consultando câmeras…";
        OnState();
        var cameras = await Svc.Camera.ListAsync();
        if (!Current(generation)) return;
        _cams = cameras;
        _idx = Math.Max(0, _cams.FindIndex(c => c.Id == Settings.Current.LastCameraId));
        SyncCam(); OnState();
    }

    public override async void Hidden()
    {
        DisconnectView();
        if (_renderOnly) return;
        await Svc.Camera.StopAsync();
    }

    void DisconnectView()
    {
        _active = false;
        ++_generation;
        _busy = _fmtBusy = false;
        Svc.Camera.FrameUpdated -= OnFrame; Svc.Camera.StateChanged -= OnState;
        _res.Close(); _fps.Close();   // popup é uma janela separada: sair da página com ele aberto o deixaria solto na tela
        _view.Source = null;
    }

    bool Current(int generation) => _active && _generation == generation && Settings.Current.IsOn("mirror");

    // Desativar o módulo/encerrar o app também fecha a janela de tela cheia.
    // O serviço é parado por quem desativou o módulo ou pelo Svc no encerramento.
    internal void DisconnectAndCloseFullscreen()
    {
        DisconnectView();
        _fullscreen?.Close();
    }

    void OnFrame()
    {
        if (!_active || _busy || _fmtBusy) return;
        _view.Source = Svc.Camera.Frame;
        if (Svc.Camera.Frame is { PixelHeight: > 0 } f)
        {
            double ar = MediaFit.Aspect(f.PixelWidth, f.PixelHeight);
            if (Math.Abs(ar - _ar) > 0.01) { _ar = ar; Fit(); }
        }
    }

    void ApplyFlip() => _view.RenderTransform = new ScaleTransform(Settings.Current.MirrorFlip ? -1 : 1, 1);

    /// <summary>Maior retângulo com a proporção do quadro que cabe na área do painel: sem corte e sem faixa.</summary>
    void Fit()
    {
        var (w, h) = MediaFit.FrameIn(_stage.ActualWidth, _stage.ActualHeight, _ar);
        if (w <= 1 || h <= 1) return;
        _frame.Width = w; _frame.Height = h;      // sem arredondar: a proporção fica exata e a imagem não sofre nem 1 px de corte
    }

    /// <summary>Resoluções distintas que o dispositivo informa, na ordem em que ele as devolve (da maior para a menor).</summary>
    static List<(uint W, uint H)> Resolutions(IReadOnlyList<CameraService.CameraFormat> formats)
    {
        var seen = new List<(uint W, uint H)>();
        foreach (var f in formats)
            if (!seen.Contains((f.Width, f.Height))) seen.Add((f.Width, f.Height));
        return seen;
    }

    /// <summary>Taxas que uma resolução oferece, da maior para a menor (pode haver uma só).</summary>
    static List<double> Rates(IReadOnlyList<CameraService.CameraFormat> formats, uint w, uint h) => formats
        .Where(f => f.Width == w && f.Height == h).Select(f => f.Fps).Distinct().OrderByDescending(r => r).ToList();

    static string RateLabel(double fps) => fps > 0 ? $"{fps:0} fps" : "Automática";

    /// <summary>
    /// Resoluções e taxas vêm do que o próprio dispositivo informa — "Automática" primeiro, que deixa o Windows
    /// escolher. O seletor de FPS só aparece quando a resolução atual oferece mais de 30 fps: abaixo disso não há
    /// o que aumentar, e com a resolução automática quem escolhe a taxa é o Windows.
    /// </summary>
    void SyncQuality()
    {
        bool on = Svc.Camera.Requested && Svc.Camera.IsOn && !_busy && !_fmtBusy;
        var formats = Svc.Camera.Formats;
        var res = Resolutions(formats);
        var items = new List<string>(res.Count + 1) { "Automática" };
        items.AddRange(res.Select(r => $"{r.W}×{r.H}"));
        int at = 0;
        if (Svc.Camera.Format is { } cur)
        {
            int i = items.IndexOf($"{cur.Width}×{cur.Height}");
            if (i > 0) at = i;
        }
        _res.SetItems(items, at, on);

        var rates = Svc.Camera.Format is { } f2 ? Rates(formats, f2.Width, f2.Height) : new List<double>();
        bool show = on && rates.Count > 1 && rates[0] > 30;
        _fpsBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) { _fps.Close(); return; }   // popup é janela própria: esconder o campo não o fecha sozinho
        double curFps = Svc.Camera.Format?.Fps ?? 0;
        int fat = Math.Max(0, rates.FindIndex(r => Math.Abs(r - curFps) < 0.51));
        _fps.SetItems(rates.Select(RateLabel).ToList(), fat, true);
    }

    /// <summary>Resolução escolhida (índice 0 = automático). Mantém a taxa atual quando ela existe ali.</summary>
    async Task PickResolutionAsync(int i)
    {
        if (!_active || _busy || _fmtBusy || !Svc.Camera.IsOn) return;
        var formats = Svc.Camera.Formats;
        var res = Resolutions(formats);
        if (i < 0 || i > res.Count) return;
        if (i == 0) { await ApplyFormatAsync(null); return; }
        var (w, h) = res[i - 1];
        var rates = Rates(formats, w, h);
        if (rates.Count == 0) return;
        double cur = Svc.Camera.Format?.Fps ?? 0;
        // Preferir a taxa atual evita subir o FPS (e o consumo) sem o usuário pedir; sem ela, a maior até 30 fps.
        double fps = rates.Any(r => Math.Abs(r - cur) < 0.51) ? cur : rates.Where(r => r <= 30).DefaultIfEmpty(rates[0]).First();
        await ApplyFormatAsync(formats.First(f => f.Width == w && f.Height == h && Math.Abs(f.Fps - fps) < 0.51));
    }

    /// <summary>Taxa escolhida para a resolução atual.</summary>
    async Task PickFpsAsync(int i)
    {
        if (!_active || _busy || _fmtBusy || !Svc.Camera.IsOn) return;
        if (Svc.Camera.Format is not { } cur) return;
        var formats = Svc.Camera.Formats;
        var rates = Rates(formats, cur.Width, cur.Height);
        if (i < 0 || i >= rates.Count) return;
        await ApplyFormatAsync(formats.First(f =>
            f.Width == cur.Width && f.Height == cur.Height && Math.Abs(f.Fps - rates[i]) < 0.51));
    }

    /// <summary>Reabre a câmera no formato pedido (null = automático) e reflete o resultado nos dois seletores.</summary>
    async Task ApplyFormatAsync(CameraService.CameraFormat? want)
    {
        if (!Current(_generation) || _busy || _fmtBusy || !Svc.Camera.IsOn || !Svc.Camera.Requested) return;
        if (want == Svc.Camera.Format) { SyncQuality(); return; }
        int generation = _generation;
        _fmtBusy = true;
        try
        {
            _err.Text = "";
            _status.Text = "Trocando formato…";
            SyncQuality();
            var err = await Svc.Camera.SetFormatAsync(want);
            if (Current(generation) && err != null) _err.Text = err;
        }
        finally
        {
            if (Current(generation)) { _fmtBusy = false; OnState(); }
        }
    }

    void OpenFullscreen()
    {
        if (!Current(_generation) || !Svc.Camera.Requested || !Svc.Camera.IsOn || _fullscreen != null) return;
        var img = new Image { Source = Svc.Camera.Frame, Stretch = Stretch.Uniform, RenderTransformOrigin = new Point(0.5, 0.5) };
        void Update()
        {
            img.Source = null;   // WriteableBitmap é o mesmo objeto: força o repaint
            if (Svc.Camera.Requested && Svc.Camera.IsOn && !_busy && !_fmtBusy) img.Source = Svc.Camera.Frame;
            img.RenderTransform = new ScaleTransform(Settings.Current.MirrorFlip ? -1 : 1, 1);
        }
        Update();
        var w = new Window
        {
            WindowStyle = WindowStyle.None, WindowState = WindowState.Maximized, ResizeMode = ResizeMode.NoResize,
            Background = Brushes.Black, Content = img, Topmost = true, ShowInTaskbar = false
        };
        _fullscreen = w;
        Svc.Camera.FrameUpdated += Update;
        Svc.Camera.StateChanged += Update;
        w.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) w.Close(); };
        w.Closed += (_, _) => { Svc.Camera.FrameUpdated -= Update; Svc.Camera.StateChanged -= Update; _fullscreen = null; };
        w.Show(); w.Activate();
        System.Windows.Automation.AutomationProperties.SetName(w, "Espelho em tela cheia");
    }

    void OnState()
    {
        if (!_active) return;
        bool requested = Svc.Camera.Requested;
        bool on = Svc.Camera.IsOn;
        bool ready = requested && on && !_busy && !_fmtBusy;
        string action = requested ? "Desativar câmera" : "Ativar câmera";
        _toggle.Content = K.T(action, 12, requested ? K.Fg : K.Ink, true);
        System.Windows.Automation.AutomationProperties.SetName(_toggle, action);
        _toggle.Background = requested ? K.Red : K.White;
        SyncQuality();
        _status.Text = requested ? (_fmtBusy ? "Trocando formato…" : "Iniciando feed…")
            : on ? "Encerrando câmera…" : "Câmera inativa";
        _status.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        if (ready) OnFrame();
        else _view.Source = null;
        IslandWindow.Instance?.RefreshMini();
    }

    void SyncCam()
    {
        _cam.Text = _cams.Count == 0 ? "Sem câmera" : _cams[_idx].Name;
        _cam.ToolTip = _cams.Count == 0 ? null : _cam.Text;
        SyncQuality();
    }

    async void Cycle(int d)
    {
        if (!Current(_generation) || _busy || _fmtBusy || _cams.Count < 2) return;
        _idx = (_idx + d + _cams.Count) % _cams.Count;
        SyncCam();
        if (Svc.Camera.Requested) await StartSelectedAsync();
    }

    async Task ToggleAsync()
    {
        int generation = _generation;
        if (!Current(generation)) return;
        if (Svc.Camera.Requested)
        {
            _fullscreen?.Close();
            await Svc.Camera.StopAsync();
            if (Current(generation)) OnState();
            return;
        }
        if (_busy || _fmtBusy) return;
        await StartSelectedAsync();
    }

    async Task StartSelectedAsync()
    {
        int generation = _generation;
        if (!Current(generation) || _busy || _fmtBusy) return;
        _busy = true;
        try
        {
            _err.Text = "";
            if (_cams.Count == 0) { _err.Text = "Nenhuma câmera detectada."; return; }
            string id = _cams[_idx].Id;
            Settings.Current.LastCameraId = id; Settings.Apply();
            if (!Current(generation)) return;
            _status.Text = "Iniciando feed…";
            SyncQuality();
            var err = await Svc.Camera.StartAsync(id);
            if (Current(generation) && err != null) _err.Text = err;
        }
        finally { if (Current(generation)) { _busy = false; OnState(); } }
    }
}

/// <summary>
/// Voice Dictation Page: Hands-free enterprise speech recognition with live hypotheses,
/// pulsing audio indicators, and active window injection.
/// </summary>
public sealed class DictationPage : PageBase
{
    readonly TextBox _text = K.Box("O áudio reconhecido aparecerá aqui em tempo real…", true);
    readonly TextBlock _status = K.T("", 12, K.Dim), _err = K.T("", 11, K.Red);
    readonly Shapes.Ellipse _rec = new() { Width = 10, Height = 10, Fill = K.Red, Opacity = 0, VerticalAlignment = VerticalAlignment.Center };
    readonly Button _mic;
    bool _active;

    public DictationPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        Root.Children.Add(K.PageHead("mic", "Ditado"));     // mesmo cabeçalho das demais páginas
        var top = K.Cols("auto", "auto", "*");
        _mic = K.IconBtn("\uE720", "Iniciar/parar ditado por voz", () =>
        {
            if (_active && Settings.Current.IsOn("dictation")) _ = Svc.Dictation.ToggleAsync();
        }, 20, 48, 40);
        top.Children.Add(_mic);
        top.Children.Add(_rec.At(col: 1).M(8, 0, 6, 0));
        var st = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        st.Children.Add(_status);
        top.Children.Add(st.At(col: 2));
        top.Margin = new Thickness(0, 0, 0, 8);
        Root.Children.Add(top.At(row: 1));

        _text.IsReadOnly = true;
        Root.Children.Add(_text.At(row: 2));

        var foot = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        foot.Children.Add(K.TextBtn("Copiar", () => { if (Svc.Dictation.Text.Length > 0) Clipboard.SetText(Svc.Dictation.Text); }));
        foot.Children.Add(K.TextBtn("Colar na janela ativa", () => Svc.Dictation.PasteToActiveWindow(), true).M(6, 0, 0, 0));
        foot.Children.Add(K.TextBtn("Limpar", () => Svc.Dictation.Clear()).M(6, 0, 0, 0));
        _err.TextWrapping = TextWrapping.Wrap;
        var errors = K.Scroll(_err, edgeFade: false);
        errors.MaxHeight = 44;
        var footer = new StackPanel();
        footer.Children.Add(foot);
        footer.Children.Add(errors);
        Root.Children.Add(footer.At(row: 3));
    }

    public override bool KeepOpen => Svc.Dictation.Requested;
    public override void Shown()
    {
        if (_active) return;
        _active = true;
        Settings.ChangedKind += OnSettingsChanged;
        Svc.Dictation.Changed += Sync; Sync();
    }

    public override void Hidden()
    {
        if (!_active) return;
        _active = false;
        Settings.ChangedKind -= OnSettingsChanged;
        Svc.Dictation.Changed -= Sync;
        MotionEngine.Jump(_rec, UIElement.OpacityProperty, 0);
    }

    void OnSettingsChanged(SettingsChange kind)
    {
        if ((kind & (SettingsChange.Motion | SettingsChange.Behavior)) != 0) Sync();
    }

    void Sync()
    {
        if (!_active) return;
        var d = Svc.Dictation;
        _text.Text = d.Text + (d.Hypothesis.Length > 0 ? (d.Text.Length > 0 ? " " : "") + d.Hypothesis : "");
        _text.ScrollToEnd();
        _status.Text = d.Requested
            ? (d.Listening ? $"Ouvindo… ({Settings.Current.DictationLanguage})" : "Iniciando ditado…")
            : (d.Listening ? "Encerrando ditado…" : $"Pronto · Atalho global {Settings.Current.DictationHotkey}");
        _mic.Content = K.Glyph(d.Requested ? "\uE71A" : "\uE720", 20, d.Requested ? K.Red : K.Fg);
        System.Windows.Automation.AutomationProperties.SetName(_mic, d.Requested ? "Parar ditado por voz" : "Iniciar ditado por voz");
        _err.Text = d.Error ?? "";
        _err.Visibility = _err.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Indicador "gravando" no relógio único (pausável) em vez de storyboard infinito.
        if (d.Listening)
        {
            if (!Settings.Current.Animate) MotionEngine.Jump(_rec, UIElement.OpacityProperty, 1);
            else if (!MotionEngine.IsAnimating(_rec, UIElement.OpacityProperty))
                MotionEngine.Wave(_rec, UIElement.OpacityProperty, t => 0.575 + 0.425 * Math.Sin(Math.PI * t / 0.7));
        }
        else MotionEngine.Jump(_rec, UIElement.OpacityProperty, 0);
        IslandWindow.Instance?.RefreshMini();
    }
}
