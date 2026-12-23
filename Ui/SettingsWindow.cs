using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Markup;
using System.Windows.Media.Effects;
using System.Windows.Shell;
using Shapes = System.Windows.Shapes;

namespace TzIsland;

/// <summary>
/// Central de Configurações no mesmo estilo da ilha: barra lateral, cartões índigo, switches e sliders coral.
/// </summary>
public sealed class SettingsWindow : Window
{
    static SettingsWindow? _inst;
    public static SettingsWindow ShowSingle()
    {
        if (_inst == null) { _inst = new SettingsWindow(); _inst.Closed += (_, _) => _inst = null; }
        _inst.Show();
        if (_inst.WindowState == WindowState.Minimized)
            _inst.WindowState = _inst._fullScreen ? WindowState.Maximized : WindowState.Normal;
        return _inst;
    }

    static AppSettings S => Settings.Current;

    // ---- Régua da moldura, medida na referência (print de 1492 px de largura → janela de 1080 DIP, k = 0,724).
    const double WindowRadius = 16;      // ref 20 px
    const double TitleBarH = 46;         // ref 57 px
    const double SidebarW = 247;         // ref 309 px = 247 DIP
    const double SidebarRadius = 24;     // ref 30 px
    const double NavRowH = 32;           // ref 40 px
    const double NavStep = 52;           // ref: 65 px de passo entre itens
    const double NavRadius = 10;         // ref 14 px
    const double NavIcon = 16;           // ref 24 px
    const double FramePad = 16;          // respiro entre a borda da janela e a sidebar (ref 20 px)
    const double ContentGap = 24;        // vão entre a sidebar e a coluna de conteúdo (ref 30 px)
    const double CardGap = 16;           // ref 20 px entre cartões

    static readonly Brush NavOnFill = K.AccentTint(0x1F), NavOnStroke = K.AccentTint(0x8C),
        SegOnFill = NavOnFill, SegOnStroke = NavOnStroke,
        SegOffFill = K.Hex("#FF131417"), SegOffStroke = K.Hex("#1FFFFFFF");

    readonly Grid _pageHost = new();
    // Mesma linguagem da barra da ilha: a gota atrás das linhas e a luz na borda da caixa.
    readonly NavDrop _navDrop = new() { BlobHeight = NavRowH, Radius = NavRadius, Inset = 14, Margin = new Thickness(10, 0, 10, 0) };
    readonly RailLight _navLight = new() { Radius = SidebarRadius };
    readonly StackPanel _navList = new() { Margin = new Thickness(10, 4, 10, 0) };
    ScrollViewer _navScroll = null!;
    FrameworkElement _navBox = null!;
    readonly List<NavItem> _nav = new();
    IntPtr _hwnd;     // região da janela (canto arredondado): o DWM não arredonda, quem recorta é o app
    int _tab = -1;

    sealed record NavItem(Border Pill, TextBlock Icon, TextBlock Label, Func<StackPanel> Build, Action<bool, bool> Paint);

    public SettingsWindow()
    {
        Title = "TzIsland — Configurações";
        Icon = AppIcon.Window();
        MinWidth = 940; MinHeight = 560;
        // Cabe na área de trabalho de verdade: a 125% numa tela de 1080p o Windows entrega ~691 DIP de altura, e uma
        // janela fixa de 720 abria com o pé fora da tela (o cartão "Dimensões" saía cortado no print).
        // A altura usa o espaço que a área de trabalho tem (até 820): a 125% numa tela de 1080p são ~832 DIP, então
        // o cartão "Dimensões" termina inteiro acima da dobra — era ele que aparecia cortado no meio do toggle.
        var wa = SystemParameters.WorkArea;
        // Referência congelada: janela de 1493×827 px a 125% = 1194×662 DIP.
        Width = Math.Min(1194, Math.Max(MinWidth, wa.Width - 32));
        Height = Math.Min(662, Math.Max(MinHeight, wa.Height - 16));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        // Moldura desenhada por nós: título, logo e botões de janela da referência. O WindowChrome devolve o arrastar
        // e o redimensionar que o WindowStyle.None tira.
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        AllowsTransparency = false;   // janela opaca: com camada em alpha o Windows desliga o ClearType
        Background = K.Bg;
        Foreground = K.Fg;
        FontFamily = K.Font;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        // Mesma nitidez de texto da ilha: Ideal + ClearType + hinting fixo. Nada de Display em 11,5–28.
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
        TextOptions.SetTextHintingMode(this, TextHintingMode.Fixed);
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = TitleBarH,
            ResizeBorderThickness = new Thickness(6),
            // Raio zero: o canto é recortado pela região do HWND. Com raio aqui E no DWM, o print mostrava dois
            // contornos de raios diferentes no mesmo canto.
            CornerRadius = new CornerRadius(0),
            GlassFrameThickness = new Thickness(0),
            UseAeroCaptionButtons = false
        });
        SourceInitialized += (_, _) =>
        {
            try
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(_hwnd)?.AddHook(WindowMessage);
                int on = 1, none = unchecked((int)0xFFFFFFFE);
                Native.DwmSetWindowAttribute(_hwnd, 20, ref on, 4);        // barra de título escura
                Native.DwmSetWindowAttribute(_hwnd, 34, ref none, 4);      // sem a borda de 1 px do sistema
                ApplyCorners();
            }
            catch { }
        };
        SizeChanged += (_, _) => ApplyCorners();
        StateChanged += (_, _) => ApplyCorners();
        ContentRendered += (_, _) => ApplyCorners();   // último ajuste depois de o DWM compor a janela

        // Sidebar + o respiro da moldura: sem a soma o Border encolhia para 204 dentro da própria coluna.
        var body = K.Cols($"{(int)(SidebarW + FramePad)}", "*");
        body.Children.Add(Sidebar());
        _pageHost.Margin = new Thickness(ContentGap, 6, FramePad, 0);
        body.Children.Add(_pageHost.At(col: 1));

        var shell = K.Rows("46", "*");
        shell.Children.Add(TitleBar());
        shell.Children.Add(body.At(row: 1));

        // Base opaca da janela + o único rim da moldura (lime no canto de cima, hairline no resto). O rim NÃO é
        // mais BorderThickness: 1 DIP a 125% mede 1,25 px e caía em coluna fracionária — era essa a linha picotada.
        // FrameLine desenha o traço com 1 px FÍSICO, já centrado na coluna de pixel inteira.
        shell.Margin = new Thickness(1);   // o conteúdo continua 1 DIP adentro, como quando o rim era a borda
        var root = new Grid { Background = K.Bg };
        root.Children.Add(shell);
        // Raio do traço = raio da janela: o eixo do pincel fica em 16 - 0,5 px dentro da forma do DWM, então a
        // borda externa do traço cai EXATAMENTE no arco recortado (com raio menor ela furava o arco no meio do canto).
        root.Children.Add(new FrameLine { Stroke = RimEdge(), Radius = WindowRadius, IsHitTestVisible = false });
        Content = root;
        Closed += (_, _) => _navDrop.Stop();
        SelectTab(0);
    }

    bool _fullScreen;
    WindowState _beforeFullScreen;
    WindowChrome? _savedChrome;

    // O Windows espera pixels físicos e a posição relativa à origem do monitor.
    IntPtr WindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != Native.WM_GETMINMAXINFO || lParam == IntPtr.Zero) return IntPtr.Zero;
        var screen = System.Windows.Forms.Screen.FromHandle(hwnd);
        var bounds = screen.Bounds;
        var area = _fullScreen ? bounds : screen.WorkingArea;
        var info = Marshal.PtrToStructure<Native.MINMAXINFO>(lParam);
        info.MaxPosition = new Native.POINT { X = area.Left - bounds.Left, Y = area.Top - bounds.Top };
        info.MaxSize = new Native.POINT { X = area.Width, Y = area.Height };
        Marshal.StructureToPtr(info, lParam, false);
        // Deixa o WPF aplicar os limites de redimensionamento normal.
        return IntPtr.Zero;
    }

    void ToggleFullScreen()
    {
        if (!_fullScreen)
        {
            _beforeFullScreen = WindowState;
            _savedChrome = WindowChrome.GetWindowChrome(this);
            WindowState = WindowState.Normal;
            _fullScreen = true;
            // WindowChrome recorta a janela maximizada na área útil, mesmo com o HWND na tela toda.
            WindowChrome.SetWindowChrome(this, null);
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
        }
        else
        {
            _fullScreen = false;
            WindowState = WindowState.Normal;
            ResizeMode = ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this, _savedChrome);
            WindowState = _beforeFullScreen;
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F11 || (_fullScreen && e.Key == Key.Escape))
        {
            e.Handled = true;
            if (!e.IsRepeat) ToggleFullScreen();
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(ApplyCorners, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Canto redondo pelo DWM (DWMWCP_ROUND), não por região. <c>SetWindowRgn</c> recorta em degraus de 1 pixel e
    /// era ele que serrilhava o contorno no print; o DWM compõe o arco com antialias na GPU. Também é ele que clipa
    /// a janela, então a moldura desenhada (Border, raio 16 DIP) deixa de depender do recorte para existir.
    /// </summary>
    /// <summary>Traço da moldura em pixel físico. A 125% uma linha de 1 DIP mede 1,25 px e o rasterizador a distribui
    /// por duas colunas com alfa parcial — é esse picote que o print mostra. Aqui a espessura é 1/DPI e a geometria
    /// fica no MEIO da primeira coluna de pixel: o traço cobre exatamente uma coluna inteira, reta e alinhada.</summary>
    sealed class FrameLine : FrameworkElement
    {
        public Brush? Stroke { get; init; }
        public double Radius { get; init; } = 15.5;

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (Stroke == null || w <= 2 || h <= 2) return;
            double t = 1 / VisualTreeHelper.GetDpi(this).DpiScaleX;   // 1 px físico em DIP
            double half = t / 2;
            // O raio pedido é o do traço; o desenho precisa do raio do EIXO (raio - meia espessura) para a borda
            // externa cair na forma da janela.
            var r = Math.Max(0, Radius - half);
            dc.DrawRoundedRectangle(null, new Pen(Stroke, t), new Rect(half, half, w - t, h - t), r, r);
        }
    }

    void ApplyCorners()
    {
        if (_hwnd == IntPtr.Zero) return;
        // Maximizada o Windows não arredonda: o arco cortaria a barra de título encostada na borda da tela.
        int pref = WindowState == WindowState.Maximized ? 1 : 2;   // 1 = DONOTROUND, 2 = ROUND
        try { Native.DwmSetWindowAttribute(_hwnd, 33, ref pref, 4); } catch { }
    }

    /// <summary>Rim da janela: lime suave no canto de cima à esquerda, virando hairline neutra à direita (ref).</summary>
    static Brush RimEdge()
    {
        var g = new LinearGradientBrush(new GradientStopCollection
        {
            K.AccentStop(0x8C, 0),
            K.AccentStop(0x2E, 0.28),
            new GradientStop(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF), 0.62),
            new GradientStop(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF), 1)
        }, new Point(0, 0), new Point(1, 0.35));
        return g;
    }

    /// <summary>Logo real do app (Assets/icon-256.png, a mesma arte do executável), no recorte arredondado da referência.</summary>
    static readonly BitmapImage LogoSource = LoadLogo();

    static BitmapImage LoadLogo()
    {
        var b = new BitmapImage();
        b.BeginInit();
        // URI qualificada pelo assembly: resolve também quando a página é instanciada fora do exe do app (testes).
        b.UriSource = new Uri("pack://application:,,,/TzIsland;component/Assets/icon-256.png");
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.EndInit();
        b.Freeze();
        return b;
    }

    internal static FrameworkElement LogoMark(double size, double radius)
    {
        var img = new Image { Source = LogoSource, Width = size, Height = size, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        var tile = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(radius),
            VerticalAlignment = VerticalAlignment.Center, Child = img
        };
        return K.RoundClip(tile, radius);
    }

    FrameworkElement TitleBar()
    {
        var g = K.Cols("auto", "*", "auto", "auto", "auto", "auto");
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(FramePad, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        brand.Children.Add(LogoMark(26, 7));
        brand.Children.Add(K.T("TzIsland — Configurações", 12.8, K.Dim, true).M(12, 0, 0, 0).Vc());
        g.Children.Add(brand);
        var max = WinBtn("\uE922", "Maximizar", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        _maxBtn = max;
        _minBtn = WinBtn("\uE921", "Minimizar", () => WindowState = WindowState.Minimized);
        _closeBtn = WinBtn("\uE8BB", "Fechar", Close);
        var full = WinBtn("\uE740", "Tela cheia (F11)", ToggleFullScreen);
        g.Children.Add(full.At(col: 2));
        g.Children.Add(_minBtn.At(col: 3));
        g.Children.Add(max.At(col: 4));
        g.Children.Add(_closeBtn.At(col: 5));
        StateChanged += (_, _) =>
        {
            max.Visibility = _fullScreen ? Visibility.Collapsed : Visibility.Visible;
            full.Content = K.Glyph(_fullScreen ? "\uE73F" : "\uE740", 10, K.Dim);
            string tip = _fullScreen ? "Sair da tela cheia (Esc)" : "Tela cheia (F11)";
            full.ToolTip = tip;
            FK.Accessible(full, tip);
        };
        StateChanged += (_, _) => max.Content = K.Glyph(WindowState == WindowState.Maximized ? "\uE923" : "\uE922", 10, K.Dim);
        return g;
    }

    Button? _minBtn, _maxBtn, _closeBtn;

    /// <summary>Botão da barra de título. A caixa é a MESMA do realce (o template do K.Ghost pinta o fundo do
    /// próprio Border), com canto arredondado e 6 DIP de respiro da moldura — sem isso o realce quadrado encostava
    /// na borda da janela e passava por cima do arco de 16 DIP do DWM.</summary>
    static Button WinBtn(string glyph, string tip, Action click)
    {
        var b = new Button
        {
            Style = K.Ghost, Width = 40, Height = 32, Tag = new CornerRadius(9), ToolTip = tip,
            Margin = new Thickness(0, 0, 6, 0),
            Content = K.Glyph(glyph, 10, K.Dim)
        };
        FK.Accessible(b, tip);
        Interaction.Press(b);
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        b.Click += (_, _) => click();
        return b;
    }

    FrameworkElement Sidebar()
    {
        // O material opaco da ilha: tint, grão e a borda em degradê, em camadas sob o conteúdo (o texto não entra em
        // nenhuma transformação ou máscara, senão perde o ClearType).
        var corner = new CornerRadius(SidebarRadius);
        var side = new Grid { Margin = new Thickness(FramePad, 6, 0, FramePad) };
        side.Children.Add(new Border { Background = IslandWindow.SolidTint, CornerRadius = corner });
        side.Children.Add(new Border { Background = IslandWindow.GrainBrush, CornerRadius = corner });
        side.Children.Add(_navLight);
        var grid = K.Rows("auto", "*", "auto");
        grid.Margin = new Thickness(1);
        side.Children.Add(grid);
        side.Children.Add(new Border
        {
            BorderBrush = IslandWindow.Rim(26), BorderThickness = new Thickness(1), CornerRadius = corner, IsHitTestVisible = false
        });
        _navBox = grid;

        // Marca: tile lime com a engrenagem + nome e subtítulo (ref: tile de 51 DIP, nome de 19 px de caixa)
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 18, 14, 16) };
        var mark = new Border
        {
            Width = 51, Height = 51, CornerRadius = new CornerRadius(14),
            Background = K.AccentTint(0x16), BorderBrush = K.AccentTint(0x3D), BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center, Child = K.Glyph("\uE713", 26, K.Accent)
        };
        brand.Children.Add(mark);
        var names = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var brandName = K.T("TzIsland", 15.2, K.Fg, true);
        brandName.FontSize = 17.6;   // ref: 22 px de caixa (o Snap pararia em 16)
        names.Children.Add(brandName);
        names.Children.Add(K.T($"Configurações · {UpdateService.CurrentText}", 12.8, K.Label).M(0, 2, 0, 0));   // 6,3:1 (K.Muted dava 3,4:1)
        brand.Children.Add(names);
        grid.Children.Add(brand);

        var list = _navList;
        var track = new Grid();
        track.Children.Add(_navDrop);       // atrás das linhas, rolando junto com elas
        track.Children.Add(list);
        var navScroll = _navScroll = K.Scroll(track, edgeFade: false);
        grid.Children.Add(navScroll.At(row: 1));
        _navDrop.Moved += _navLight.InvalidateVisual;
        _navLight.Span = NavSpan;
        navScroll.ScrollChanged += (_, _) => _navLight.InvalidateVisual();
        // Os vãos mudaram (ou o primeiro layout chegou): a gota vai junto, sem animar.
        list.SizeChanged += (_, _) => SyncNavDrop(false);

        AddTab(list, "\uE706", "Aparência", Appearance);
        AddTab(list, "\uE713", "Comportamento", Behavior);
        AddTab(list, "\uE7C9", "Gestos", Gestures);
        AddTab(list, "\uE772", "Módulos", ModulesTab);
        AddTab(list, "\uE715", "Notificações", Notifs);
        AddTab(list, "\uE71B", "Integrações", Integrations);
        AddTab(list, "\uE765", "Atalhos", Hotkeys);
        AddTab(list, "\uE72E", "Privacidade", Privacy);
        AddTab(list, "\uE9D9", "Diagnóstico", DiagnosticsTab);

        // Comprima só os intervalos. Se nem as nove linhas couberem, a lista ainda aceita rolagem.
        navScroll.SizeChanged += (_, _) =>
        {
            double dpi = VisualTreeHelper.GetDpi(navScroll).DpiScaleY;
            double free = navScroll.ActualHeight - list.Margin.Top - _nav.Count * NavRowH;
            double gap = Math.Clamp(Math.Floor(free * dpi / (_nav.Count - 1)) / dpi, 0, NavStep - NavRowH);
            foreach (var tab in _nav)
                tab.Pill.Margin = new Thickness(0, 0, 0, tab == _nav[^1] ? 0 : gap);
            if (_tab >= 0) _nav[_tab].Pill.BringIntoView();
        };

        // Rodapé: redefinir tudo, separado da lista e dentro da própria caixa com borda (ref).
        var rg = K.Glyph("\uE777", 14, K.Red).M(0, 0, 10, 0).Vc();
        var rrow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) };
        rrow.Children.Add(rg);
        rrow.Children.Add(K.T("Redefinir configurações", 13.6, K.Red, true).Vc());
        var resetBtn = new Button
        {
            Style = K.Ghost, Content = rrow, Height = 56, Margin = new Thickness(12, 16, 12, 18),
            Tag = new CornerRadius(11), Padding = new Thickness(10, 0, 10, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Background = K.Hex("#14FF5A4E"), BorderBrush = K.Hex("#38FF5A4E"), BorderThickness = new Thickness(1),
            ToolTip = "Volta todas as opções ao padrão de fábrica"
        };
        FK.Accessible(resetBtn, "Redefinir configurações");
        Interaction.Press(resetBtn);
        resetBtn.Click += (_, _) => ResetAll();
        grid.Children.Add(resetBtn.At(row: 2));
        return side;
    }

    void SyncNavDrop(bool animate)
    {
        if (_tab < 0) return;
        var row = _nav[_tab].Pill;
        if (row.ActualHeight <= 0) return;       // antes do layout: o SizeChanged da lista traz de volta
        _navDrop.To(VisualTreeHelper.GetOffset(_navList).Y + VisualTreeHelper.GetOffset(row).Y, animate);
    }

    // A luz fica na borda da caixa: soma onde a lista começa e desconta a rolagem.
    (double Top, double Bottom, double Min, double Max) NavSpan()
    {
        if (!_navDrop.Placed) return default;
        double min = VisualTreeHelper.GetOffset(_navBox).Y + VisualTreeHelper.GetOffset(_navScroll).Y;
        double off = min - _navScroll.VerticalOffset;
        return (Math.Min(_navDrop.Head, _navDrop.Tail) + off - Tz.Edge.RailPad,
                Math.Max(_navDrop.Head, _navDrop.Tail) + off + NavRowH + Tz.Edge.RailPad,
                min, min + _navScroll.ActualHeight);
    }

    void ResetAll()
    {
        if (MessageBox.Show("Deseja redefinir todas as configurações para o padrão de fábrica?", "TzIsland", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        Settings.Reset();
        Close(); ShowSingle();
    }

    void AddTab(StackPanel host, string glyph, string title, Func<StackPanel> build)
    {
        int idx = _nav.Count;
        var icon = K.Glyph(glyph, NavIcon, K.Label);
        icon.Width = 22; icon.HorizontalAlignment = HorizontalAlignment.Left;
        var text = K.Lbl(title, 12.8, K.Dim, true);
        text.HorizontalAlignment = HorizontalAlignment.Left;
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(icon);
        row.Children.Add(text.M(10, 0, 0, 0.8));

        var pill = new Border
        {
            Height = NavRowH, CornerRadius = new CornerRadius(NavRadius), Padding = new Thickness(12, 0, 10, 0),
            Margin = new Thickness(0, 0, 0, NavStep - NavRowH), BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
            Background = K.Clear, BorderBrush = K.Clear, Child = row
        };

        // Um só caminho de pintura para o estado ativo, o hover e o repouso — o hover é o mesmo K.RowHover
        // que acabou de ser unificado em Controles.
        void Paint(bool on, bool hover)
        {
            // O ativo não pinta a linha: quem marca é a gota, atrás dela.
            pill.Background = !on && hover ? K.RowHover : K.Clear;
            icon.Foreground = on ? K.Accent : hover ? K.Fg : K.Label;
            text.Foreground = on ? K.Fg : hover ? K.Fg : K.Dim;
        }

        Interaction.Press(pill, 0.97);
        pill.MouseEnter += (_, _) => Paint(_tab == idx, true);
        pill.MouseLeave += (_, _) => Paint(_tab == idx, false);
        pill.MouseLeftButtonUp += (_, e) => { e.Handled = true; SelectTab(idx); };
        pill.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { e.Handled = true; SelectTab(idx); } };
        FK.Focusable(pill, title);
        host.Children.Add(pill);
        _nav.Add(new NavItem(pill, icon, text, build, Paint));
        Paint(false, false);
    }

    /// <summary>Seleciona uma aba fora do fluxo de clique (modo --shot), sem fade de entrada.</summary>
    public void SelectTabForShot(int i)
    {
        if (i >= 0 && i < _nav.Count) SelectTab(i, false);
        SyncNavDrop(false);       // a mesma aba já selecionada: garante a gota assentada no PNG
    }

    /// <summary>Rola a aba atual até uma seção fora do fluxo de clique (modo --shot).</summary>
    public void ScrollForShot(double offset)
    {
        var sv = _pageHost.Children.Count > 0 && _pageHost.Children[0] is Grid g
            ? g.Children.OfType<ScrollViewer>().FirstOrDefault() : null;
        sv?.ScrollToVerticalOffset(offset);
    }

    /// <summary>--measure: esconde o véu de fim de rolagem. Ele escurece os últimos 26 DIP da aba e falsearia a
    /// tinta de um controle que caia ali (o botão "Abrir pasta de dados" aparecia com 4 px de diferença).</summary>
    public void HideVeilForShot()
    {
        if (_pageHost.Children.Count > 0 && _pageHost.Children[0] is Grid g)
            foreach (var b in g.Children.OfType<Border>()) b.Visibility = Visibility.Collapsed;
    }

    /// <summary>--hover no harness: pinta o realce que o mouse pintaria, pela mesma função dos eventos.</summary>
    public void HoverForShot(string what)
    {
        if (what == "nav") { if (_nav.Count > 1) _nav[1].Paint(false, true); }
        // titlebar: pinta o MESMO fundo do gatilho IsMouseOver do template, no botão de fechar.
        else if (what == "close" && _closeBtn != null) _closeBtn.Background = K.Hex("#1AFFFFFF");
        else PaintSegmentHover();
    }

    void SelectTab(int i, bool animate = true)
    {
        if (i == _tab) return;
        _tab = i;
        _nav[i].Pill.BringIntoView();
        for (int k = 0; k < _nav.Count; k++)
        {
            _nav[k].Paint(k == i, false);
            System.Windows.Automation.AutomationProperties.SetItemStatus(_nav[k].Pill, k == i ? "Selecionado" : "");
        }
        // Antes de a janela carregar (primeira aba) e no harness, a gota salta.
        SyncNavDrop(animate && IsLoaded && S.Animate);
        ClearCards();
        var body = _nav[i].Build();
        FlushCard();
        body.Children.Insert(0, Head(i));
        body.Margin = new Thickness(0, 0, 6, 18);
        // edgeFade:false e sem FadeIn: os dois criam camada/transform sobre o texto, e em 1,25x o ClearType morre
        // (era o texto com AA cinza e serrilhado do print). A rolagem continua a mesma, com o mesmo teclado/roda.
        var sv = K.Scroll(body, edgeFade: false);
        sv.Opacity = 1;
        // O degradê de fim de rolagem agora é um véu POR CIMA, fora da subárvore do texto: esconde a próxima linha
        // sem forçar camada (OpacityMask/RenderTransform no conteúdo = ClearType desligado).
        var host = new Grid();
        host.Children.Add(sv);
        var veil = new Border
        {
            Height = 26, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false,
            Background = new LinearGradientBrush(Color.FromArgb(0, 8, 9, 11), Color.FromArgb(255, 8, 9, 11), 90),
            Visibility = Visibility.Collapsed
        };
        host.Children.Add(veil);
        void SyncVeil() => veil.Visibility = sv.ScrollableHeight - sv.VerticalOffset > 1 ? Visibility.Visible : Visibility.Collapsed;
        sv.ScrollChanged += (_, _) => SyncVeil();
        sv.SizeChanged += (_, _) => SyncVeil();
        _pageHost.Children.Clear();
        _pageHost.Children.Add(host);
        SyncVeil();
    }

    // ---------------- Cartões ----------------

    /// <summary>Corpo do cartão em construção: é onde Section/Check/Slide escrevem e onde dois sliders seguidos
    /// se emparelham em duas colunas antes de o cartão ser fechado.</summary>
    sealed class CardRef
    {
        public StackPanel Body = new();
        public readonly List<Grid> Pairs = new();
        public Grid? Open;
        public bool OpenFull;
    }

    static readonly Dictionary<StackPanel, CardRef> Cards = new();
    static CardRef? _cur;

    /// <summary>Segmentos desenhados na aba atual: é o alvo do --hover de um controle.</summary>
    static readonly List<Border> _segments = new();

    static StackPanel Panel() => new();
    static CardRef? Ref(StackPanel p) => Cards.TryGetValue(p, out var c) ? c : null;
    static StackPanel Host(StackPanel p) => Ref(p)?.Body ?? p;

    static void ClearCards() { Cards.Clear(); _cur = null; _segments.Clear(); }

    /// <summary>Fecha o cartão atual: um slider sozinho ocupa a largura toda, sem a divisória (como na referência).</summary>
    static void FlushCard()
    {
        if (_cur != null)
            foreach (var g in _cur.Pairs)
            {
                if (g.Children.Count != 2) continue;          // divisória + uma célula = slider único
                UIElement? div = null, cell = null;
                foreach (UIElement c in g.Children)
                {
                    if (Grid.GetColumn(c) == 1) div = c; else if (Grid.GetColumn(c) == 0) cell = c;
                }
                if (div == null || cell is not FrameworkElement f) continue;
                g.Children.Remove(div);                        // sem vizinho, a divisória não tem o que dividir
                Grid.SetColumnSpan(f, 3);
                f.Margin = new Thickness(0);
            }
        _cur = null;
    }

    /// <summary>Coloca um slider no cartão: à direita do anterior, ou numa linha nova com divisória.</summary>
    static void Place(StackPanel p, FrameworkElement cell)
    {
        var info = Ref(p);
        if (info == null) { Host(p).Children.Add(cell); return; }
        if (info.Open != null && !info.OpenFull)
        {
            Grid.SetColumn(cell, 2);
            cell.Margin = new Thickness(18, 0, 0, 0);
            info.Open.Children.Add(cell);
            info.OpenFull = true;
            return;
        }
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var div = new Border { Width = 1, Background = K.Stroke, Margin = new Thickness(0, 6, 0, 4) };
        Grid.SetColumn(div, 1);
        g.Children.Add(div);
        Grid.SetColumn(cell, 0);
        cell.Margin = new Thickness(0, 0, 18, 0);
        g.Children.Add(cell);
        info.Open = g;
        info.OpenFull = false;
        info.Pairs.Add(g);
        info.Body.Children.Add(g);
    }

    /// <summary>Cartão de Configurações: o vidro da ilha (raio 24, CardPad, hairline) com cabeçalho de ícone lime
    /// e título 11,5/SemiBold — um pouco menor que o rótulo de campo, como na referência.</summary>
    static Border Card(string title, out StackPanel body)
    {
        // Título do cartão → conteúdo: 14 px a 125% (medido na referência).
        body = new StackPanel { Margin = new Thickness(0, 11.2, 0, 0) };
        var head = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        head.Children.Add(K.Glyph(IconFor(title), 14, K.Accent).M(0, 0, 8, 0).Vc());
        head.Children.Add(K.Lbl(title, K.TitleSize, K.Fg, true));
        var inner = new StackPanel();
        inner.Children.Add(head);
        inner.Children.Add(body);
        return new Border
        {
            Background = K.Surface, BorderBrush = K.CardStroke, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(K.Radius), Padding = K.CardPad,
            Margin = new Thickness(0, 0, 0, CardGap), Child = inner, SnapsToDevicePixels = true
        };
    }

    /// <summary>Ícone do cabeçalho, por seção. O glifo é novo; o título é sempre o texto real da seção.</summary>
    static string IconFor(string section) => section switch
    {
        "Estilo da Ilha" => "\uE790",
        "Opacidade e Intensidade" => "\uE7F4",
        "Dimensões" => "\uE740",
        "Posicionamento" => "\uE707",
        "Efeitos e Fluidez" => "\uE790",
        "Sons" => "\uE767",
        "Gestos na ilha recolhida" => "\uE7C9",
        "Interatividade" => "\uE7C9",
        "O que a ilha mostra recolhida" => "\uE7F4",
        "Atualizações" => "\uE777",
        "Recolher" => "\uE70D",
        "Janelas e Tela Cheia" => "\uE740",
        "Modo Jogo" => "\uE7FC",
        "Perfis de Jogo" => "\uE7FC",
        "Energia" => "\uE945",
        "Integração com o Sistema" => "\uE765",
        "Módulos Corporativos" => "\uE772",
        "Cartões da página Início" => "\uE772",
        "Notificações & Alertas" => "\uE715",
        "Serviço de Clima" => "\uE707",
        "Calendários Externos" => "\uE787",
        "Endpoints de IA Personalizados" => "\uE71B",
        "Monitoramento de Diretórios" => "\uE8B7",
        "Atalhos Globais do Sistema" => "\uE765",
        "Sensores de Privacidade" => "\uE72E",
        "Armazenamento Local" => "\uE8B7",
        _ => "\uE713"
    };

    /// <summary>Vidro em uma linha: deixa claro o que a opacidade faz e o que o desfoque faz.</summary>
    static string LookSummary()
    {
        var s = Settings.Current;
        string look = s.Look switch
        {
            IslandLook.LiquidGlass => "Liquid Glass (vidro claro)",
            IslandLook.DarkGlass => "Dark Glass (vidro fumê)",
            _ => "Solid Black (opaco)"
        };
        string blur = s.BlurAmount <= 0 ? "desfoque desligado (vidro transparente)" : $"desfoque {s.BlurAmount:0} px";
        return $"Agora: {look} · {Math.Round(s.Opacity * 100)}% de opacidade · {blur}. A opacidade cobre o fundo; o desfoque borra o fundo — um não mexe no outro.";
    }

    /// <summary>Tamanho atual em px, para o número ao lado do campo não ser a única referência.</summary>
    static string SizeSummary()
    {
        var s = Settings.Current;
        return $"Expandida: {s.ExpandedWidth:0}×{s.ExpandedHeight:0} px · recolhida: {s.CollapsedWidth:0}×{s.CollapsedHeight:0} px";
    }

    static void SetExpandSize(double pct)
    {
        Settings.Current.ExpandedWidth = Math.Clamp(AppSettings.DefaultExpandedWidth * pct / 100, Placement.ManualMinWidth, Placement.ManualMaxWidth);
        Settings.Current.ExpandedHeight = Math.Clamp(AppSettings.DefaultExpandedHeight * pct / 100, Placement.ManualMinHeight, Placement.ManualMaxHeight);
    }

    static void SetCollapsedSize(double pct)
    {
        Settings.Current.CollapsedWidth = Math.Clamp(150 * pct / 100, Placement.ManualMinCollapsedWidth, Placement.ManualMaxCollapsedWidth);
        Settings.Current.CollapsedHeight = Math.Clamp(36 * pct / 100, Placement.ManualMinCollapsedHeight, Placement.ManualMaxCollapsedHeight);
    }

    const string ProportionalSizeHint = "Largura e altura mudam juntas, na proporção padrão, para o conteúdo continuar encaixado. O mínimo é 86%: abaixo disso os cartões maiores não cabem.";
    const string ManualSizeHint = "Largura e altura livres, em pixels. Abaixo de ~85% da largura padrão a maioria das páginas não cabe inteira e o conteúdo é cortado pelas bordas.";

    /// <summary>
    /// Linha compacta "largura × altura" em px. Grava só ao sair do campo ou no Enter: redimensionar a ilha a cada
    /// tecla faria a janela tremer enquanto o número está pela metade. Devolve o refresh dos campos — quando o
    /// tamanho muda por fora (troca de monitor), o número na tela precisa acompanhar.
    /// </summary>
    static Action SizePair(StackPanel host, string label, Func<double> w, Func<double> h, Action<double, double> set,
        double wMin, double wMax, double hMin, double hMax, Action changed)
    {
        // Rótulo na esquerda, valores na borda DIREITA do conteúdo: a linha fica cheia de ponta a ponta. Antes os
        // campos ficavam presos numa coluna de 78 no canto esquerdo e o resto da linha era vazio.
        var g = K.Cols("auto", "*", "auto");
        g.Margin = new Thickness(0, K.GapRow, 0, 0); g.MinHeight = 32;
        var l = K.T(label, K.LabelSize, K.Dim); l.VerticalAlignment = VerticalAlignment.Center; l.Margin = new Thickness(0, 0, 16, 0);
        var fw = K.NumBox(); var fh = K.NumBox();
        fw.Width = 58; fh.Width = 58; fw.Height = 28; fh.Height = 28; fw.FontSize = 12; fh.FontSize = 12;
        var x = K.T("×", 11.5, K.Faint); x.Margin = new Thickness(7, 0, 7, 0); x.VerticalAlignment = VerticalAlignment.Center;
        var unit = K.T("px", 11, K.Faint); unit.Margin = new Thickness(9, 0, 0, 0); unit.VerticalAlignment = VerticalAlignment.Center;
        void Show()
        {
            fw.Text = w().ToString("0", CultureInfo.InvariantCulture);
            fh.Text = h().ToString("0", CultureInfo.InvariantCulture);
        }
        void Commit()
        {
            var tw = fw.Text.Replace(',', '.').Trim(); var th = fh.Text.Replace(',', '.').Trim();
            if (double.TryParse(tw, NumberStyles.Float, CultureInfo.InvariantCulture, out var vw)
                && double.TryParse(th, NumberStyles.Float, CultureInfo.InvariantCulture, out var vh))
            {
                set(Math.Round(Math.Clamp(vw, wMin, wMax)), Math.Round(Math.Clamp(vh, hMin, hMax)));
                changed();
                Settings.Apply(SettingsChange.Layout);
            }
            Show();
        }
        foreach (var f in new[] { fw, fh })
        {
            f.LostFocus += (_, _) => Commit();
            f.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Commit(); e.Handled = true; } };
            f.GotKeyboardFocus += (_, _) => f.SelectAll();
        }
        Show();
        var vals = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        vals.Children.Add(fw); vals.Children.Add(x); vals.Children.Add(fh); vals.Children.Add(unit);
        g.Children.Add(l);
        g.Children.Add(vals.At(col: 2));
        host.Children.Add(g);
        return Show;
    }

    /// <summary>Monitor cujo tamanho vale para os avisos: o escolhido no combo, ou o da posição livre.</summary>
    static System.Windows.Forms.Screen ActiveScreen()
    {
        var s = Settings.Current;
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (s.Anchor == IslandAnchor.Custom)
            return System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)s.CustomX, (int)s.CustomY));
        return screens[Math.Clamp(s.Monitor, 0, screens.Length - 1)];
    }

    /// <summary>
    /// Aviso do modo livre: a largura/altura digitada não cabe na área de trabalho do monitor ativo. Vazio
    /// quando cabe ou no modo proporcional (que tem piso próprio e não é afetado por este controle).
    /// O limite sai em DIPs, como os campos, e já conta o DPI do monitor.
    /// </summary>
    static string FitWarning()
    {
        var s = Settings.Current;
        if (!s.ManualSize) return "";
        var sc = ActiveScreen();
        double dpi = Native.ScaleFor(sc.Bounds) ?? 1;
        var area = new System.Windows.Int32Rect(sc.Bounds.X, sc.Bounds.Y, sc.Bounds.Width, sc.Bounds.Height);
        var parts = new List<string>();
        void Check(string label, double w, double h, double minW, double minH)
        {
            var (fw, fh) = Placement.FitSize(w, h, area, dpi, minW, minH);
            if (fw >= w && fh >= h) return;
            var fits = new List<string>();
            if (fw < w) fits.Add($"{fw:0} de largura");
            if (fh < h) fits.Add($"{fh:0} de altura");
            parts.Add($"{label} cabe até {string.Join(" e ", fits)}");
        }
        Check("expandida", s.ExpandedWidth, s.ExpandedHeight, Placement.ManualMinWidth, Placement.ManualMinHeight);
        Check("recolhida", s.CollapsedWidth, s.CollapsedHeight, Placement.ManualMinCollapsedWidth, Placement.ManualMinCollapsedHeight);
        if (parts.Count == 0) return "";
        string zoom = Math.Abs(dpi - 1) < 0.01 ? "" : $" a {Math.Round(dpi * 100)}%";
        return $"Não cabe na tela de {sc.Bounds.Width}×{sc.Bounds.Height}{zoom}: {string.Join("; ", parts)}.";
    }

    static void AddRow(StackPanel p, UIElement row)
    {
        // Uma linha que não é slider fecha o par aberto: um slider depois dela não pode subir para a linha anterior.
        var info = Ref(p);
        if (info != null) { info.Open = null; info.OpenFull = false; }
        Host(p).Children.Add(row);
    }

    static void Section(StackPanel p, string t) => Section(p, t, out _);

    /// <summary>Abre uma seção e devolve o corpo dela, para quem monta as próprias colunas de controles.</summary>
    static void Section(StackPanel p, string t, out StackPanel body)
    {
        FlushCard();
        var card = Card(t, out body);
        p.Children.Add(card);
        var info = new CardRef { Body = body };
        Cards[p] = info;
        _cur = info;
    }

    static TextBlock Note(StackPanel p, string t)
    {
        var info = Ref(p);
        if (info != null) { info.Open = null; info.OpenFull = false; }
        var n = K.T(t, 11.5, K.Faint);
        n.TextWrapping = TextWrapping.Wrap; n.TextTrimming = TextTrimming.None; n.Margin = new Thickness(0, K.GapLabel, 0, 0);
        Host(p).Children.Add(n);
        return n;
    }

    static void Check(StackPanel p, string label, Func<bool> get, Action<bool> set)
    {
        var g = K.Cols("*", "auto");
        // Respiro próprio da linha com chave: acima GapToggle, abaixo GapLabel (o vão até a próxima linha soma os dois).
        g.Margin = new Thickness(0, K.GapToggle, 0, K.GapLabel); g.MinHeight = 32;
        var l = K.T(label, K.LabelSize, K.Fg); l.TextWrapping = TextWrapping.Wrap; l.TextTrimming = TextTrimming.None; l.Margin = new Thickness(0, 0, 16, 0);
        g.Children.Add(l.Vc());
        var sw = new SwitchToggle().Named(label); sw.SnapTo(get());
        sw.Toggled += on => { set(on); Settings.Apply(); };
        g.Children.Add(sw.At(col: 1));
        AddRow(p, g);
    }

    // Campo numérico do slider: pílula escura, sem cromo do Windows dentro dela (ref: 70×30 px → 54×24 DIP).
    static readonly Style PillBoxStyle = (Style)XamlReader.Parse("""
<Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="TextBox">
  <Setter Property="Background" Value="Transparent"/>
  <Setter Property="Foreground" Value="White"/>
  <Setter Property="CaretBrush" Value="White"/>
  <Setter Property="SelectionBrush" Value="#55FFFFFF"/>
  <Setter Property="BorderThickness" Value="0"/>
  <Setter Property="Padding" Value="0"/>
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="TextBox">
        <ScrollViewer x:Name="PART_ContentHost" VerticalAlignment="Center" Focusable="False" VerticalScrollBarVisibility="Hidden" HorizontalScrollBarVisibility="Hidden"/>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
""");

    static TextBox PillValue(string text) => new()
    {
        Style = PillBoxStyle, Text = text, FontSize = 12, FontFamily = K.FontSemi, FontWeight = FontWeights.SemiBold,
        TextAlignment = TextAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 8
    };

    static Border PillBox(TextBox t) => new()
    {
        Height = 27.2, MinWidth = 48, CornerRadius = new CornerRadius(13.6),
        Background = K.Hex("#FF141518"), BorderBrush = K.Hex("#1FFFFFFF"), BorderThickness = new Thickness(1),
        Padding = new Thickness(10, 0, 10, 0), Child = t
    };

    /// <summary>Devolve o refresh (barra + campo a partir do valor gravado) para quem precisa reexibir o valor
    /// atual, como ao voltar do modo de tamanho livre.</summary>
    static Action Slide(StackPanel p, string label, double min, double max, Func<double> get, Action<double> set, string fmt = "0", SettingsChange kind = SettingsChange.Layout)
    {
        var box = new StackPanel { Margin = new Thickness(0, K.GapRow, 0, 0) };
        var top = K.Cols("*", "auto");
        var l = K.T(label, K.LabelSize, K.Fg); l.TextTrimming = TextTrimming.None; l.TextWrapping = TextWrapping.Wrap; l.Margin = new Thickness(0, 0, 12, 0);
        // Campo numérico: permite digitar o valor exato em vez de arrastar a barra milimetricamente.
        var v = PillValue(get().ToString(fmt, CultureInfo.InvariantCulture));
        top.Children.Add(l.Vc()); top.Children.Add(PillBox(v).At(col: 1).Vc());
        box.Children.Add(top);
        // Trilho fino e thumb branco maior, sem halo: é o slider da referência. Os padrões do PillSlider
        // (usados pela ilha) continuam os mesmos.
        var s = new PillSlider { Value = max > min ? (get() - min) / (max - min) : 0, Height = 20, TrackHeight = 4, ThumbRadius = 7, Halo = false, ShowThumb = true, Margin = new Thickness(0, 16, 0, 0) }.Named(label);
        var apply = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
        // Kind tipado: arrastar o slider não reconstrói a barra nem assenta as animações da ilha.
        apply.Tick += (_, _) => { apply.Stop(); Settings.Apply(kind); };
        s.Changed += x =>
        {
            double val = min + x * (max - min);
            if (fmt == "0") val = Math.Round(val);
            set(val);
            v.Text = val.ToString(fmt, CultureInfo.InvariantCulture);
            apply.Stop(); apply.Start();
        };
        void Commit()
        {
            var txt = v.Text.Replace(',', '.').Replace("%", "").Trim();
            if (!double.TryParse(txt, NumberStyles.Float, CultureInfo.InvariantCulture, out var val))
            { v.Text = get().ToString(fmt, CultureInfo.InvariantCulture); return; }
            val = Math.Clamp(val, min, max);
            if (fmt == "0") val = Math.Round(val);
            set(val);
            s.Value = max > min ? (val - min) / (max - min) : 0;
            v.Text = val.ToString(fmt, CultureInfo.InvariantCulture);
            apply.Stop(); apply.Start();
        }
        v.LostFocus += (_, _) => Commit();
        v.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Commit(); e.Handled = true; } };
        v.GotKeyboardFocus += (_, _) => v.SelectAll();
        box.Children.Add(s);
        Place(p, box);   // dois sliders seguidos dividem a linha; um sozinho ocupa a largura toda
        return () =>
        {
            double val = get();
            v.Text = val.ToString(fmt, CultureInfo.InvariantCulture);
            s.Value = max > min ? (val - min) / (max - min) : 0;
        };
    }

    /// <summary>
    /// Controle segmentado (uma linha de opções): fundo escuro e hairline no repouso, pílula lime com borda lime no
    /// item escolhido. Devolve o painel já pintado.
    /// </summary>
    static StackPanel Segments<T>(string label, (string, T)[] items, Func<T> get, Action<T> set, Action after) where T : notnull
    {
        var box = new StackPanel();
        box.Children.Add(K.T(label, K.LabelSize, K.Fg));
        var wrap = Chips(items, get, set, after);
        wrap.Margin = new Thickness(0, 14, 0, 0);
        box.Children.Add(wrap);
        return box;
    }

    /// <summary>As pílulas de opção, sem rótulo: é o miolo de <see cref="Segments"/> e serve à linha larga do
    /// <see cref="Combo"/> (rótulo na esquerda, opções na borda direita do conteúdo).</summary>
    static WrapPanel Chips<T>((string, T)[] items, Func<T> get, Action<T> set, Action after) where T : notnull
    {
        var wrap = new WrapPanel();
        var opts = new List<(Border b, TextBlock t, T v)>();

        void PaintOne(int i, bool hover)
        {
            var (b, t, v) = opts[i];
            bool on = EqualityComparer<T>.Default.Equals(v, get());
            b.Background = on ? SegOnFill : hover ? K.RowHover : SegOffFill;
            b.BorderBrush = on ? SegOnStroke : SegOffStroke;
            t.Foreground = on ? K.Accent : hover ? K.Fg : K.Dim;
        }
        void Paint() { for (int i = 0; i < opts.Count; i++) PaintOne(i, false); }

        foreach (var (text, value) in items)
        {
            // 12/SemiBold: o mesmo corpo dos cabeçalhos, em tamanho que cai em pixel inteiro a 125%.
            // O rótulo vem de K.Label (caixa de linha fixa, centrada): nenhum padding vertical por chip.
            var tb = K.Lbl(text, 12, K.Dim, true);
            var b = new Border
            {
                Height = 30, CornerRadius = new CornerRadius(12), Padding = new Thickness(17, 0, 17, 0),
                Margin = new Thickness(0, 0, 4, 0), BorderThickness = new Thickness(1),
                Background = SegOffFill, BorderBrush = SegOffStroke, Cursor = Cursors.Hand, Child = tb
            };
            int i = opts.Count;
            var val = value;
            void Pick() { set(val); Paint(); after(); }
            Interaction.Press(b, 0.96);
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Pick(); };
            b.MouseEnter += (_, _) => PaintOne(i, true);
            b.MouseLeave += (_, _) => PaintOne(i, false);
            b.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { e.Handled = true; Pick(); } };
            FK.Focusable(b, text);
            opts.Add((b, tb, value));
            wrap.Children.Add(b);
            _segments.Add(b);
        }
        Paint();
        return wrap;
    }

    /// <summary>--hover num controle: realça o primeiro segmento que não está escolhido (o que o mouse faria).</summary>
    static void PaintSegmentHover()
    {
        foreach (var b in _segments)
            if (!ReferenceEquals(b.Background, SegOnFill)) { b.Background = K.RowHover; break; }
    }

    /// <summary>
    /// Opções numa linha de largura útil: rótulo na esquerda, pílulas encostadas na borda direita do conteúdo.
    /// Antes o rótulo ficava numa linha e as pílulas em outra, e metade da linha sobrava vazia à direita
    /// (o print mostrava "Monitor ativo" com o chip no canto esquerdo de uma faixa inteira).
    /// </summary>
    static void Combo<T>(StackPanel p, string label, (string, T)[] items, Func<T> get, Action<T> set) where T : notnull
    {
        var g = K.Cols("*", "auto");
        // Linha de segmentos: mesmo respiro da linha com chave (ver K.GapToggle).
        g.Margin = new Thickness(0, K.GapToggle, 0, K.GapLabel); g.MinHeight = 32;
        var l = K.T(label, K.LabelSize, K.Fg); l.VerticalAlignment = VerticalAlignment.Center;
        l.TextTrimming = TextTrimming.None; l.Margin = new Thickness(0, 0, 16, 0);
        g.Children.Add(l);
        var wrap = Chips(items, get, set, () => Settings.Apply());
        wrap.HorizontalAlignment = HorizontalAlignment.Right; wrap.VerticalAlignment = VerticalAlignment.Center;
        wrap.Margin = new Thickness(0, 0, 0, -4);   // os chips já trazem 4 DIP de margem embaixo
        g.Children.Add(wrap.At(col: 1));
        AddRow(p, g);
    }

    static TextBox Text(StackPanel p, string label, Func<string> get, Action<string> set, bool multiline = false)
    {
        var box = new StackPanel { Margin = new Thickness(0, K.GapRow, 0, 0) };
        var l = K.T(label, K.LabelSize, K.Dim); l.TextTrimming = TextTrimming.None; l.TextWrapping = TextWrapping.Wrap;
        box.Children.Add(l);
        var t = K.Box("", multiline);
        t.Text = get(); t.Margin = new Thickness(0, K.GapLabel, 0, 0); t.Padding = new Thickness(12, 9, 12, 9); t.FontSize = K.Snap(13);
        if (multiline) t.MinHeight = 76;
        t.LostFocus += (_, _) => { set(t.Text); Settings.Apply(); };
        box.Children.Add(t);
        AddRow(p, box);
        return t;
    }

    /// <summary>Abre a página "Efeitos visuais" do Windows, onde fica "Efeitos de animação".</summary>
    static void OpenWindowsAnimations()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:easeofaccess-visualeffects") { UseShellExecute = true }); }
        catch (Exception e) { Log.Write(e); }
    }

    static Button Btn(StackPanel p, string text, Action click, bool danger = false)
    {
        var b = BtnLook(text, click, danger);
        b.Margin = new Thickness(0, K.GapGroup, 8, 0);
        Host(p).Children.Add(b);
        return b;
    }

    /// <summary>Mesmo visual do <see cref="Btn"}, mas a ação entra numa linha de botões em vez de uma pilha.</summary>
    static Button BtnIn(Panel row, string text, Action click, bool danger = false)
    {
        var b = BtnLook(text, click, danger);
        b.Margin = new Thickness(0, 0, 8, 0);
        row.Children.Add(b);
        return b;
    }

    /// <summary>Troca o rótulo de um botão já criado — confirmação visual de uma ação que terminou ("Retomar atualizações").</summary>
    static void Retext(Button b, string text)
    {
        var lbl = K.Lbl(text, 13.6, K.Fg, true);
        lbl.Margin = new Thickness(0, 3.2, 0, 0);
        b.Content = lbl;
    }

    static Button BtnLook(string text, Action click, bool danger)
    {
        // Altura 32 DIP: 40 px a 125% (30 DIP dava 37,5 px e o rótulo caía em meio pixel).
        var b = K.TextBtn(text, click, false, 12);
        b.Height = 32; b.Padding = new Thickness(14, 0, 14, 0); b.Tag = new CornerRadius(16);
        b.HorizontalAlignment = HorizontalAlignment.Left;
        b.Background = danger ? K.Hex("#33FF453A") : K.Raised;
        // Um só rótulo de linha única para TODO botão de ação: a tinta da Inter cai 2 px acima do centro da
        // caixa de 32 DIP; a margem de 3,2 DIP (metade em cada lado do centro) a devolve ao meio.
        var lbl = K.Lbl(text, 13.6, danger ? K.Red : K.Fg, true);
        lbl.Margin = new Thickness(0, 3.2, 0, 0);
        b.Content = lbl;
        return b;
    }

    /// <summary>
    /// Linha de leitura ("rótulo → valor") com o separador de 1 px das linhas de opção: é o que faz uma seção de
    /// diagnóstico parecer parte das Configurações em vez de um relatório colado dentro delas.
    /// </summary>
    static void InfoRow(StackPanel p, string label, string value, System.Windows.Media.Brush tone)
    {
        var g = K.Cols("auto", "*");
        g.Margin = new Thickness(0); g.MinHeight = 36;
        var l = K.T(label, K.LabelSize, K.Dim);
        l.VerticalAlignment = VerticalAlignment.Center; l.Margin = new Thickness(0, 0, 18, 0);
        g.Children.Add(l);
        var v = K.T(value, 12, tone);
        v.VerticalAlignment = VerticalAlignment.Center; v.TextTrimming = TextTrimming.CharacterEllipsis;
        g.Children.Add(v.At(col: 1));
        AddRow(p, g);
    }

    /// <summary>Linha de ações de uma seção: lado a lado, quebrando quando não cabe.</summary>
    static WrapPanel BtnRow(StackPanel p)
    {
        var w = new WrapPanel { Margin = new Thickness(0, K.GapGroup, 0, 0) };
        Host(p).Children.Add(w);
        return w;
    }

    /// <summary>
    /// Mensagem curta da própria seção. É criada antes dos botões (para os cliques escreverem nela) e adicionada
    /// ao cartão depois deles: antes uma única linha no fim respondia por três seções e a mensagem aparecia longe
    /// do botão que a gerou.
    /// </summary>
    static TextBlock StatusText()
    {
        var t = K.T("", 11.5, K.Label);
        t.TextWrapping = TextWrapping.Wrap;
        t.Margin = new Thickness(0, K.GapLabel, 0, 0);
        return t;
    }

    // ---- Tabela da referência: título da página, subtítulo e cabeçalho de cada cartão ----------------

    static readonly string[] TabTitles =
        { "Aparência", "Comportamento", "Gestos", "Módulos", "Notificações", "Integrações", "Atalhos", "Privacidade", "Diagnóstico" };

    /// <summary>Subtítulos de uma linha. Não existiam no app: foram escritos neste tom (listados no relato da entrega).</summary>
    static readonly string[] TabSubs =
    {
        "Personalize o visual da sua ilha.",
        "Como a ilha abre, recolhe e se atualiza.",
        "O que o mouse e o teclado fazem na ilha recolhida.",
        "Quais módulos aparecem na ilha e em que ordem.",
        "O que a ilha avisa e por quanto tempo.",
        "Serviços externos que alimentam a ilha.",
        "Teclas que controlam a ilha de qualquer lugar.",
        "O que o app guarda e o que nunca sai do computador.",
        "Saúde do app, dados locais e backups."
    };

    static FrameworkElement Head(int tab)
    {
        int i = Math.Clamp(tab, 0, TabTitles.Length - 1);
        var sp = new StackPanel { Margin = new Thickness(0, 4, 0, 12) };
        sp.Children.Add(K.T(TabTitles[i], 25.6, K.Fg, true));
        sp.Children.Add(K.T(TabSubs[i], 12.8, K.Dim).M(0, 6, 0, 0));
        return sp;
    }

    /// <summary>Explicação dos três temas: é o texto real que já estava na aba, só mudou de cartão.</summary>
    const string ThemeHelp = "Liquid Glass: vidro claro, com reflexo no topo e desfoque amplo. Dark Glass: vidro fumê, mais denso e mate, com desfoque curto. Solid Black: preto opaco, sem captura nem desfoque.";

    /// <summary>
    /// Cartão 1 da referência: formato e tema em duas colunas segmentadas, divisória fina e a prévia viva da ilha à
    /// direita. Os rótulos e a ajuda são os textos que já existiam; nada foi inventado aqui.
    /// </summary>
    void LookCard(StackPanel p)
    {
        Section(p, "Estilo da Ilha", out var body);

        var preview = new IslandPreview { Width = 256, Height = 120, VerticalAlignment = VerticalAlignment.Top };

        // Duas colunas iguais (Formato | Tema); a prévia fica FORA desta grade, na coluna própria do contêiner:
        // com a prévia dentro de uma coluna de 256 e margem de 20, a célula ficava 20 DIP menor que o conteúdo e o
        // WPF recortava a borda esquerda (CLIP 236x120 num elemento de 256).
        // Coluna do formato pelo CONTEÚDO (era 224 fixos): os 12 DIP do vão direito da divisória saem da folga que
        // sobrava à esquerda, e não da coluna do tema, que com 12 a menos jogava "Solid Black" para a 2ª linha.
        var g = K.Cols("auto", "auto", "*");
        g.Margin = new Thickness(0, 2, 0, 2);

        var fmt = Segments("Formato da ilha",
            new[] { ("Clássico", IslandStyle.Classic), ("Flutuante", IslandStyle.Floating) },
            () => S.Style, v => S.Style = v, () => { Sync(); Settings.Apply(); });
        // Sem margem própria à direita: o vão entre a pílula e a divisória é só o da divisória (12 DIP), igual ao
        // do outro lado. Com 20 aqui, o vão da esquerda ficava 21 DIP maior que o da direita.
        fmt.Margin = new Thickness(0, 2, 0, 0);
        g.Children.Add(fmt);

        // Divisória vertical da referência: hairline visível sobre o vidro escuro (K.Stroke, 7% de branco, sumia).
        // Um degrau da escala de cada lado, DENTRO da coluna da divisória: como margem do tema o vão direito comia
        // a largura das pílulas e "Solid Black" caía para a linha de baixo; sem ele, "Tema da ilha" encostava na linha.
        // 8 à esquerda porque a última pílula já traz 4 de margem própria: 4 + 8 = 12 DIP de tinta até a linha, igual
        // ao vão da direita (medido 12 DIP dos dois lados, diferença 0 px a 125%).
        g.Children.Add(new Border { Width = 1, Background = K.Hex("#2BFFFFFF"), Margin = new Thickness(8, 2, 12, 2) }.At(col: 1));

        var thm = Segments("Tema da ilha",
            new[] { ("Liquid Glass", IslandLook.LiquidGlass), ("Dark Glass", IslandLook.DarkGlass), ("Solid Black", IslandLook.SolidBlack) },
            () => S.Look, v => S.Look = v, () => { Sync(); Settings.Apply(); });
        thm.Margin = new Thickness(0, 2, 0, 0);
        g.Children.Add(thm.At(col: 2));

        // Coluna da prévia com largura própria (`auto` = 256 + a margem de 20), então nada é recortado.
        var outer = K.Cols("*", "auto");
        var left = new StackPanel();
        left.Children.Add(g);

        // Ajuda logo abaixo das duas colunas, com o mesmo vão do cabeçalho do cartão para as colunas (14,4 DIP):
        // antes ela caía depois da prévia, 68 DIP abaixo da fileira de pílulas, e o cartão fechava 40 DIP tarde.
        var help = K.T(ThemeHelp, 12, K.Faint);
        help.TextWrapping = TextWrapping.Wrap; help.TextTrimming = TextTrimming.None;
        help.Margin = new Thickness(0, 14.4, 0, 0);
        left.Children.Add(help);
        outer.Children.Add(left);

        preview.HorizontalAlignment = HorizontalAlignment.Right;
        preview.Margin = new Thickness(20, 2, 0, 0);
        outer.Children.Add(preview.At(col: 1));
        body.Children.Add(outer);
        body.Children.Add(AccentPicker(Sync));

        void Sync() => preview.Sync(S.Style, S.Look);
        Sync();
    }

    static StackPanel AccentPicker(Action sync)
    {
        var box = new StackPanel { Margin = new Thickness(0, K.Gap, 0, 0) };
        box.Children.Add(K.T("Cor de destaque", K.LabelSize, K.Fg));
        var row = new WrapPanel();
        box.Children.Add(row);
        var template = (ControlTemplate)XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="RadioButton">
                <ContentPresenter VerticalAlignment="Center" HorizontalAlignment="Center"/>
            </ControlTemplate>
            """);
        foreach (var (id, name, color) in K.Accents)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(new Shapes.Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(color) });
            content.Children.Add(K.Lbl(name, 12, K.Fg, true).M(8, 0, 0, 0).Vc());
            var pill = new Border
            {
                Height = 30, CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 0, 12, 0),
                BorderThickness = new Thickness(1), Child = content
            };
            var option = new RadioButton
            {
                Content = pill, Template = template, FocusVisualStyle = K.Ring,
                Margin = new Thickness(0, K.GapLabel, 4, 0), Cursor = Cursors.Hand, IsChecked = id == S.AccentId
            };
            System.Windows.Automation.AutomationProperties.SetName(option, name);
            void Paint()
            {
                pill.Background = option.IsChecked == true ? SegOnFill : option.IsMouseOver ? K.RowHover : SegOffFill;
                pill.BorderBrush = option.IsChecked == true ? K.Accent : SegOffStroke;
            }
            option.Checked += (_, _) =>
            {
                S.AccentId = id;
                K.SetAccent(id);
                Paint();
                sync();
                Settings.Apply(SettingsChange.Look);
            };
            option.Unchecked += (_, _) => Paint();
            Interaction.Press(option, 0.96);
            option.MouseEnter += (_, _) => Paint();
            option.MouseLeave += (_, _) => Paint();
            option.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; option.IsChecked = true; } };
            Paint();
            row.Children.Add(option);
        }
        return box;
    }

    // ---- Tabs ----
    StackPanel Appearance()
    {
        var p = Panel();
        LookCard(p);

        // Opacidade e desfoque: dois sliders no mesmo cartão, separados pela divisória fina (ref).
        Section(p, "Opacidade e Intensidade");
        TextBlock? lookNote = null;
        // Cada tema é um material próprio (ver IslandWindow.ApplyLook): em 100% eles NÃO convergem para o mesmo visual.
        void UpdateLook() { if (lookNote != null) lookNote.Text = LookSummary(); Settings.RequestPreview(); }
        // A opacidade muda só o quanto o vidro cobre o fundo; o desfoque muda só o borrão. Ao arrastar, a ilha
        // abre para o efeito ficar visível.
        Slide(p, "Opacidade do vidro (%)", 1, 100, () => Math.Round(S.Opacity * 100), v => { S.Opacity = v / 100; UpdateLook(); }, "0", SettingsChange.Look);
        Slide(p, "Intensidade do desfoque", 0, 60, () => S.BlurAmount, v => { S.BlurAmount = v; UpdateLook(); }, "0", SettingsChange.Look);
        // A referência congelada mostra só as duas colunas de slider neste cartão: as duas notas saíram daqui.
        lookNote = null;

        Section(p, "Dimensões");
        // Um controle por estado: a ilha cresce em largura e altura na mesma proporção, então o conteúdo nunca
        // fica esticado. A porcentagem é sobre o tamanho padrão (620x290 expandida, 150x36 recolhida).
        TextBlock? sizeNote = null;
        TextBlock? fitNote = null;
        void UpdateSize()
        {
            if (sizeNote != null) sizeNote.Text = SizeSummary();
            if (fitNote == null) return;
            string warn = FitWarning();
            fitNote.Text = warn;
            fitNote.Foreground = warn.Length > 0 ? K.Orange : K.Faint;
            // Sem aviso a linha não existe: um TextBlock vazio ainda reserva uma linha e era ele que abria o
            // buraco entre os campos de tamanho e o interruptor no cartão Dimensões.
            fitNote.Visibility = warn.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // Dois modos, um visível por vez: proporcional (padrão, dois sliders) ou livre (dois campos por estado).
        // O livre é uma linha por estado, sem mais quatro sliders ocupando a aba.
        var pct = new StackPanel();
        var free = new StackPanel { Visibility = Visibility.Collapsed };
        Host(p).Children.Add(pct);
        Host(p).Children.Add(free);
        var syncExpanded = Slide(pct, "Tamanho ao expandir (%)", 86, 118, () => Math.Clamp(S.ExpandedWidth / AppSettings.DefaultExpandedWidth * 100, 86, 118), v => { SetExpandSize(v); UpdateSize(); });
        var syncCollapsed = Slide(pct, "Tamanho recolhida (%)", 95, 240, () => Math.Clamp(S.CollapsedWidth / 150 * 100, 95, 240), v => { SetCollapsedSize(v); UpdateSize(); });
        sizeNote = Note(pct, SizeSummary());

        var modeRow = K.Cols("*", "auto");
        modeRow.Margin = new Thickness(0, K.GapToggle, 0, K.GapLabel); modeRow.MinHeight = 32;
        var modeLabel = K.T("Ajustar largura e altura separadamente", K.LabelSize, K.Fg);
        modeLabel.TextWrapping = TextWrapping.Wrap; modeLabel.TextTrimming = TextTrimming.None; modeLabel.Margin = new Thickness(0, 0, 16, 0);
        modeRow.Children.Add(modeLabel.Vc());
        var modeSw = new SwitchToggle().Named("Ajustar largura e altura separadamente"); modeSw.SnapTo(S.ManualSize);
        modeRow.Children.Add(modeSw.At(col: 1));
        Host(p).Children.Add(modeRow);

        var refreshExpanded = SizePair(free, "Expandida", () => S.ExpandedWidth, () => S.ExpandedHeight,
            (w, h) => { S.ExpandedWidth = w; S.ExpandedHeight = h; }, Placement.ManualMinWidth, Placement.ManualMaxWidth, Placement.ManualMinHeight, Placement.ManualMaxHeight, UpdateSize);
        var refreshCollapsed = SizePair(free, "Recolhida", () => S.CollapsedWidth, () => S.CollapsedHeight,
            (w, h) => { S.CollapsedWidth = w; S.CollapsedHeight = h; }, Placement.ManualMinCollapsedWidth, Placement.ManualMaxCollapsedWidth, Placement.ManualMinCollapsedHeight, Placement.ManualMaxCollapsedHeight, UpdateSize);
        fitNote = Note(free, "");

        var sizeHint = Note(p, "");
        void SyncMode()
        {
            pct.Visibility = S.ManualSize ? Visibility.Collapsed : Visibility.Visible;
            free.Visibility = S.ManualSize ? Visibility.Visible : Visibility.Collapsed;
            sizeHint.Text = S.ManualSize ? ManualSizeHint : ProportionalSizeHint;
            UpdateSize();
            if (S.ManualSize)
            {
                // O tamanho pode ter mudado por fora (troca de monitor): o campo e o aviso acompanham.
                refreshExpanded(); refreshCollapsed();
                return;
            }
            // Voltou ao proporcional: a barra e o campo refletem o tamanho gravado agora. Sem isto ficavam na
            // posição de quando a aba abriu, enquanto a nota embaixo já mostrava os pixels do modo livre.
            syncExpanded(); syncCollapsed();
        }
        modeSw.Toggled += on => { S.ManualSize = on; SyncMode(); Settings.Apply(SettingsChange.Layout); };
        SyncMode();

        // Volta só o que este cartão mostra: tamanho proporcional ou livre. O reset da sidebar volta tudo;
        // este não repete alinhamento, monitor nem aparência.
        Btn(p, "Restaurar layout padrão", () =>
        {
            if (MessageBox.Show("Voltar o tamanho da ilha ao padrão (620×290 expandida, 150×36 recolhida)?",
                    "TzIsland", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var d = new AppSettings();
            S.ExpandedWidth = d.ExpandedWidth; S.ExpandedHeight = d.ExpandedHeight;
            S.CollapsedWidth = d.CollapsedWidth; S.CollapsedHeight = d.CollapsedHeight;
            S.ManualSize = d.ManualSize;
            modeSw.SnapTo(S.ManualSize);
            SyncMode();
            Settings.Apply(SettingsChange.Layout);
        });

        Section(p, "Posicionamento");
        Combo(p, "Alinhamento na tela", new[] { ("Centro", IslandAnchor.TopCenter), ("Esquerda", IslandAnchor.TopLeft), ("Direita", IslandAnchor.TopRight), ("Livre (arrastar)", IslandAnchor.Custom) }, () => S.Anchor, v => S.Anchor = v);
        var screens = System.Windows.Forms.Screen.AllScreens.Select((s, i) => ($"Monitor {i + 1}{(s.Primary ? " (principal)" : "")}", i)).ToArray();
        int primaryIdx = Math.Max(0, Array.FindIndex(System.Windows.Forms.Screen.AllScreens, s => s.Primary));
        Combo(p, "Monitor ativo", screens, () => S.Monitor < 0 ? primaryIdx : Math.Min(S.Monitor, screens.Length - 1), v =>
        {
            S.Monitor = v;
            // Posição livre: escolher o monitor move a ilha para o topo centrado nele. Antes a coordenada salva
            // continuava mandando e a escolha do monitor não fazia nada (a ilha podia até ficar em outra tela).
            if (S.Anchor == IslandAnchor.Custom && v >= 0 && v < System.Windows.Forms.Screen.AllScreens.Length)
            {
                var b = System.Windows.Forms.Screen.AllScreens[v].Bounds;
                S.CustomX = b.Left + b.Width / 2.0;
                S.CustomY = b.Top;
            }
            // Modo livre: o tamanho vale para todos os monitores, então ao escolher um menor a ilha reduz ao que
            // cabe em vez de abrir com metade fora da tela. O aviso abaixo dos campos mostra o limite.
            if (v >= 0 && v < System.Windows.Forms.Screen.AllScreens.Length)
            {
                var b = System.Windows.Forms.Screen.AllScreens[v].Bounds;
                double dpi = Native.ScaleFor(b) ?? 1;
                Placement.FitManualSizes(S, new System.Windows.Int32Rect(b.X, b.Y, b.Width, b.Height), dpi);
                SyncMode();
            }
        });
        Check(p, "Permitir arrastar para reposicionar", () => S.AllowDrag, v => S.AllowDrag = v);

        Section(p, "Efeitos e Fluidez");
        Check(p, "Animações físicas baseadas em molas", () => S.Animations, v => S.Animations = v);
        Check(p, "Cometa ao abrir", () => S.CometIntro, v => S.CometIntro = v);
        Btn(p, "Pré-visualizar cometa", () => Settings.RequestCometPreview());
        Note(p, "Na abertura do app, um cometa dá uma volta de 360° em órbita e bate na ilha, que surge enquanto a luz corre pelo contorno. O botão acima toca na hora. Não toca com \"Reduzir movimento\" ou animações desligadas.");
        Note(p, "Com o \"reduzir movimento\" (efeitos de animação) desligado no Windows, as animações do TzIsland também ficam desligadas. O botão abaixo abre a tela do Windows onde ela fica.");
        Btn(p, "Abrir efeitos de animação do Windows", OpenWindowsAnimations);
        Combo(p, "Estilo da animação ao abrir e fechar", AnimProfiles.All, () => S.IslandAnim, v => S.IslandAnim = v);
        Note(p, "Fluida: padrão, em morph.  Elástica: passa do ponto e volta, estilo Alcove.  Cristal: lenta e sem quicar.  Precisa: rápida e seca.  Bolha: cresce do centro, cartão por cartão. Ao trocar, a ilha faz uma prévia sozinha.");
        Combo(p, "Intensidade do movimento", AnimProfiles.AllIntensity, () => S.MotionIntensity, v => { S.MotionIntensity = v; Settings.Apply(SettingsChange.Motion); });
        Btn(p, "Pré-visualizar animação", () => Settings.RequestPreview());
        Check(p, "Olhos na ilha recolhida e expandida", () => S.EyesEnabled, v => S.EyesEnabled = v);
        Combo(p, "Frequência das expressões dos olhos", EyeModes.All, () => S.EyesFrequency, v => S.EyesFrequency = v);
        Note(p, "Os olhos são malvados, sem pupilas e com um brilho na cor de destaque. Com a ilha aberta, seguem o cursor como um rosto redondo; quando o cometa bate, acordam. Na madrugada (00h–06h) se movem mais devagar; durante o foco do Pomodoro e em tela cheia as expressões ficam mais raras.");
        Check(p, "Sombra externa (halo em volta da ilha)", () => S.WindowShadow, v => S.WindowShadow = v);
        Check(p, "Desfoque de fundo com a arte do álbum", () => S.MediaBlurBackground, v => S.MediaBlurBackground = v);
        Check(p, "Capa inteira na tela de Mídia (sem corte; retrato/ultrawide ficam com faixa)", () => S.CoverContain, v => S.CoverContain = v);
        Check(p, "Cor dinâmica da capa (espectro e barra de progresso)", () => S.DynamicCoverColor, v => S.DynamicCoverColor = v);

        Section(p, "Sons");
        Check(p, "Sons das notificações", () => S.SoundsEnabled, v => S.SoundsEnabled = v);
        Slide(p, "Volume dos sons (%)", 5, 100, () => Math.Round(S.SoundVolume * 100), v => S.SoundVolume = v / 100);
        Btn(p, "Testar som", () => SoundFx.Alarm());
        return p;
    }


    // ---------------- Diagnóstico e dados ----------------

    /// <summary>
    /// Saúde do app: erros agrupados por assinatura (antes iam só para o log.txt que ninguém abre),
    /// relatório que abre uma issue já preenchida (ou vai pela área de transferência) e backup dos dados locais.
    /// </summary>
    StackPanel DiagnosticsTab()
    {
        var p = Panel();

        Section(p, "Saúde do app");
        var box = new StackPanel { Margin = new Thickness(0, 2, 0, 4) };
        void Refresh()
        {
            box.Children.Clear();
            // Rótulo à esquerda, valor à direita, separador de 1 px: o mesmo desenho das linhas de opção. Antes
            // era uma sequência de frases soltas — nada alinhado com o resto das Configurações.
            void Row(string label, string value, System.Windows.Media.Brush tone)
            {
                if (box.Children.Count > 0) box.Children.Add(new Border { Height = 1, Background = K.Stroke });
                var g = K.Cols("*", "auto");
                g.Margin = new Thickness(0, 9, 0, 9);
                var l = K.T(label, 12.5, K.Label);
                l.VerticalAlignment = VerticalAlignment.Center; l.TextTrimming = TextTrimming.CharacterEllipsis;
                l.Margin = new Thickness(0, 0, 18, 0);
                g.Children.Add(l);
                var v = K.T(value, 12, tone);
                v.VerticalAlignment = VerticalAlignment.Center; v.TextAlignment = TextAlignment.Right;
                v.TextTrimming = TextTrimming.CharacterEllipsis; v.MaxWidth = 360;
                g.Children.Add(v.At(col: 1));
                box.Children.Add(g);
            }

            Row("Sessão", $"{Diagnostics.Uptime:h\\:mm\\:ss} · {Diagnostics.Errors} erro(s) · {MotionStats.LongFrames}/{MotionStats.Frames} quadros longos", K.Fg);
            Row("Desempenho", Perf.Line() + (Eco.Active ? $" · economia: {Eco.Reason}" : ""), K.Fg);
            Row("Modo jogo", Game.Line(), K.Fg);
            // Serviços: um serviço pode parar sem lançar exceção — aqui aparece o último sinal de vida.
            foreach (var w in Health.All)
            {
                var summary = w.Summary(DateTime.Now);
                var detail = summary.StartsWith(w.Title) ? summary[w.Title.Length..].TrimStart(' ', '·') : summary;
                Row(w.Title, detail, w.Broken ? K.Red : K.Dim);
            }
            var top = Diagnostics.Top(6);
            if (top.Count == 0) Row("Erros", "nenhum nesta sessão", K.Dim);
            foreach (var (sig, n) in top) Row(sig, $"{n}×", K.Dim);
            var last = Diagnostics.Recent(1).FirstOrDefault();
            if (last != null) Row("Último erro", last.At.ToString("HH:mm:ss"), K.Label);
        }
        Refresh();
        Host(p).Children.Add(box);
        // Ações lado a lado, como no resto das Configurações: cinco botões empilhados faziam esta aba parecer
        // outra tela. O status vem depois da linha, mas é criado antes para os cliques escreverem nele.
        var health = StatusText();
        var healthActs = BtnRow(p);
        BtnIn(healthActs, "Atualizar", Refresh);
        BtnIn(healthActs, "Copiar relatório", () =>
        {
            try { Clipboard.SetText(Diagnostics.Report()); health.Text = "Relatório copiado — cole numa issue ou mande para quem te atende."; }
            catch (Exception e) { Log.Write(e); health.Text = "Não foi possível copiar o relatório."; }
        });
        BtnIn(healthActs, "Abrir issue com o relatório", () =>
        {
            try
            {
                // Nada é enviado sozinho: o navegador abre a issue já escrita e o usuário decide enviar.
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Diagnostics.OpenIssueUrl(Diagnostics.Report()))
                { UseShellExecute = true });
                health.Text = "Relatório montado sem caminhos do seu computador — confira e envie na aba que abriu.";
            }
            catch (Exception e) { Log.Write(e); health.Text = "Não foi possível abrir o navegador."; }
        });
        BtnIn(healthActs, "Abrir pasta de dados", OpenDataFolder);
        BtnIn(healthActs, "Limpar registro", () => { Diagnostics.Clear(); Refresh(); health.Text = "Registro limpo."; });
        Host(p).Children.Add(health);

        Section(p, "A ilha não aparece?");
        var island = IslandWindow.Instance;
        var iv = island?.Health();
        if (island == null) Note(p, "A ilha não está rodando nesta sessão.");
        else
        {
            InfoRow(p, "Estado", iv is { Visible: false } bad ? bad.Text : "visível — nada a corrigir",
                iv is { Visible: false } ? K.Red : K.Fg);
            InfoRow(p, "Posição", island.Describe(), K.Dim);
            var islStatus = StatusText();
            var islActs = BtnRow(p);
            BtnIn(islActs, "Trazer a ilha para cá", () =>
            {
                // Defeito detectado: conserta só o que está errado. Visível mas o usuário não acha: Recenter,
                // que é o mesmo resgate da bandeja e do Ctrl+Alt+Home.
                var now = island.Health();
                if (now.Visible) island.Recenter(); else island.Fix(now);
                islStatus.Text = "Ilha trazida ao topo do monitor principal.";
            });
            Host(p).Children.Add(islStatus);
        }

        Section(p, "Dados");
        Note(p, "O backup portátil transfere ajustes, notas, tarefas, agenda, foco, água e referências da bandeja para outro computador ou perfil do Windows, sem os itens fixados da área de transferência. O backup local inclui esses itens, protegidos pelo perfil de origem.");
        Note(p, "Importar sem fixados recupera os demais dados de um backup e mantém os fixados deste perfil. Reinicie para aplicar a restauração. Confira as pastas monitoradas e atalhos no destino, pois arquivos externos são guardados como referências.");
        Check(p, "Backup local automático diário (mantém os 7 últimos)", () => S.AutoBackup, v => S.AutoBackup = v);
        var dataStatus = StatusText();
        var dataActs = BtnRow(p);
        void Export(bool portable)
        {
            string file = Backup.Export(portable);
            dataStatus.Text = Backup.LastMessage ?? (file.Length > 0 ? $"Backup salvo ({Path.GetFileName(file)})." : "Exportação cancelada.");
        }
        void Import(bool withoutClipboard)
        {
            int count = Backup.Import(withoutClipboard);
            dataStatus.Text = Backup.LastMessage ?? (count > 0 ? $"Restauração agendada ({count} arquivos). Reinicie para aplicar." : "Importação cancelada.");
        }
        BtnIn(dataActs, "Exportar portátil…", () => Export(true));
        BtnIn(dataActs, "Exportar local…", () => Export(false));
        BtnIn(dataActs, "Importar dados…", () => Import(false));
        BtnIn(dataActs, "Importar sem fixados…", () => Import(true));
        Host(p).Children.Add(dataStatus);

        Section(p, "Sobre");
        InfoRow(p, "Versão", UpdateService.BuildDate is { } built
            ? $"{UpdateService.CurrentText} · build de {built:dd/MM 'às' HH:mm}"
            : UpdateService.CurrentText, K.Fg);
        InfoRow(p, "Aplicativo", "TzIsland — Dynamic Island para Windows", K.Dim);
        var aboutActs = BtnRow(p);
        BtnIn(aboutActs, "Abrir página do projeto", () =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(UpdateService.RepoUrl) { UseShellExecute = true }); }
            catch (Exception e) { Log.Write(e); }
        });
        return p;
    }

    static void OpenDataFolder()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{Settings.DataDir}\"") { UseShellExecute = true });
        }
        catch (Exception e) { Log.Write(e); }
    }

    // ---------------- Gestos da ilha recolhida ----------------
    StackPanel Gestures()
    {
        var p = Panel();
        Section(p, "Gestos na ilha recolhida");
        Check(p, "Ativar gestos", () => S.CollapsedGestures, v => S.CollapsedGestures = v);
        Note(p, "Funcionam com a ilha fechada, sem precisar abrir. Os gestos de mídia só valem enquanto algo estiver tocando.");
        AddRow(p, GestureRow("volume", "Rolar o mouse sobre a ilha", "Muda o volume do sistema, com um indicador na própria ilha."));
        AddRow(p, GestureRow("play", "Clique do meio", "Dá play ou pausa na mídia que estiver tocando."));
        AddRow(p, GestureRow("skip-forward", "Arrastar para a esquerda", "Pula para a próxima faixa."));
        AddRow(p, GestureRow("skip-back", "Arrastar para a direita", "Volta para a faixa anterior."));
        AddRow(p, GestureRow("move", "Ctrl + arrastar", "Move a ilha de lugar (com mídia tocando, o arrastar simples troca de faixa)."));

        Section(p, "O que a ilha mostra recolhida");
        Check(p, "Download em andamento (tamanho, velocidade e barra)", () => S.ShowDownloadProgress, v => S.ShowDownloadProgress = v);
        Slide(p, "Avisar compromisso da Agenda com antecedência (min, 0 = desligado)", 0, 60, () => S.AgendaAlertMinutes, v => S.AgendaAlertMinutes = (int)v);
        AddRow(p, GestureRow("download", "Downloads", "Uma linha animada aparece embaixo enquanto o arquivo baixa, e fica verde ao terminar."));
        AddRow(p, GestureRow("calendar", "Próximo compromisso", "Mostra o título e a contagem regressiva; nos últimos 5 minutos ela fica laranja."));
        AddRow(p, GestureRow("music", "Mídia e Timer", "Ícone e espectro da música, ou o tempo restante do foco, ficam sempre à vista."));
        return p;
    }

    /// <summary>Linha de "gesto → o que faz". Reutilizável (ex.: tela de boas-vindas).</summary>
    public static UIElement GestureRow(string icon, string title, string desc)
    {
        var g = K.Cols("auto", "*");
        g.Margin = new Thickness(0, K.GapRow, 0, 0);
        var ic = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = K.Raised, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center, Child = Ico.Make(icon, 16, K.Fg, 1.8) };
        ((FrameworkElement)ic.Child).HorizontalAlignment = HorizontalAlignment.Center; ((FrameworkElement)ic.Child).VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(ic);
        var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        t.Children.Add(K.T(title, K.LabelSize, K.Fg, true));
        var d = K.T(desc, 12, K.Label); d.TextWrapping = TextWrapping.Wrap; d.TextTrimming = TextTrimming.None; d.Margin = new Thickness(0, 2, 0, 0);
        t.Children.Add(d);
        g.Children.Add(t.At(col: 1));
        return g;
    }

    StackPanel Behavior()
    {
        var p = Panel();
        Section(p, "Interatividade");
        Combo(p, "Abrir a ilha ao", new[] { ("Clicar", 0), ("Passar o mouse", 1), ("Os dois", 2) },
            () => S.ExpandOnHover && S.ExpandOnClick ? 2 : S.ExpandOnHover ? 1 : 0,
            v => { S.ExpandOnHover = v != 0; S.ExpandOnClick = v != 1; });
        Slide(p, "Tempo de espera do hover (ms) — só vale em \"Passar o mouse\" e \"Os dois\"", 0, 600, () => S.HoverDelayMs, v => S.HoverDelayMs = (int)v);
        Note(p, "Com \"Clicar\" a ilha só abre quando você clica nela (recomendado: não abre sem querer e libera os gestos abaixo).");
        Check(p, "Ilha fixa (não recolhe sozinha)", () => S.PinIsland, v => S.PinIsland = v);
        Note(p, "Ligada, a ilha fica aberta mesmo com o mouse fora, com Esc ou por inatividade. O alfinete na barra superior das páginas e o menu da bandeja alternam a mesma opção.");

        Section(p, "Atualizações");
        Check(p, "Verificar atualizações automaticamente (Velopack + GitHub Releases)", () => S.UpdateCheckEnabled, v => { S.UpdateCheckEnabled = v; Svc.Updates.ApplyInterval(); });
        Slide(p, "Verificar a cada (horas)", 1, 24, () => S.UpdateHours, v => { S.UpdateHours = (int)v; Svc.Updates.ApplyInterval(); });
        var upNote = Note(p, "");
        void RefreshUp() => upNote.Text = UpdatePlan.DescribeLine(
            UpdateService.CurrentText, UpdateService.BuildDate, Svc.Updates.LastCheck, Svc.Updates.Status);
        RefreshUp();
        Btn(p, "Verificar agora", async () => { await Svc.Updates.CheckAsync(true); RefreshUp(); });
        Btn(p, "Atualizar agora (baixa e reinicia)", () => _ = Svc.Updates.InstallAsync());
        if (S.UpdateHoldVersion.Length > 0)
        {
            // O clique precisa deixar marca: antes a linha de estado e o rótulo do botão continuavam iguais e
            // parecia que nada tinha acontecido (a verificação seguinte é assíncrona).
            Button? resume = null;
            resume = Btn(p, $"Retomar atualizações (pausadas na {S.UpdateHoldVersion})", () =>
            {
                Svc.Updates.ResumeUpdates();
                RefreshUp();
                Retext(resume!, "Atualizações retomadas");
                resume!.IsEnabled = false;   // a pausa já caiu: o botão vira a confirmação
            });
        }
        if (!Svc.Updates.IsInstalled) Note(p, "Esta cópia não foi instalada pelo Velopack (build de desenvolvimento): verificação e atualização ficam desativadas.");

        // Voltar de versão fica FORA da pilha de ações normais, com aviso e confirmação própria: era um botão igual
        // aos outros, logo abaixo de "Atualizar agora", e os usuários apertavam sem querer (baixa ~70 MB e reinicia).
        if (Svc.Updates.RollbackVersion is { } prev)
        {
            Section(p, "Voltar de versão");
            Note(p, $"Volta para a {prev}: baixa o pacote do Release dela, reinicia o app e pausa as atualizações até aparecer uma versão mais nova. Use só se a versão atual estiver com problema — depois, \"Retomar atualizações\" libera a pausa.");
            Btn(p, $"Voltar para a versão {prev}", () =>
            {
                if (MessageBox.Show($"Voltar para a versão {prev}?\n\nO app baixa o pacote daquela versão, reinicia sozinho e pausa as atualizações até aparecer uma versão mais nova.",
                        "TzIsland", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                _ = Svc.Updates.RollbackAsync();
            }, danger: true);
        }

        Section(p, "Recolher");
        Combo(p, "Animação ao recolher", new[] { ("Instantânea", CollapseMode.Instant), ("Rápida", CollapseMode.Fast), ("Suave", CollapseMode.Smooth) }, () => S.CollapseSpeed, v => S.CollapseSpeed = v);
        Slide(p, "Atraso ao tirar o mouse (ms)", 0, 2000, () => S.CollapseDelayMs, v => S.CollapseDelayMs = (int)v);
        Slide(p, "Recolher por inatividade (s, 0 = nunca)", 0, 30, () => S.IdleCollapseSeconds, v => S.IdleCollapseSeconds = v);
        Note(p, "O atraso conta a partir do momento em que o mouse sai da ilha. Com 0 ms ela recolhe na hora.");

        Section(p, "Janelas e Tela Cheia");
        Combo(p, "Em aplicativos em tela inteira", new[] { ("Ocultar", FullscreenMode.Hide), ("Visível, sem expandir", FullscreenMode.NoExpand), ("Normal", FullscreenMode.Keep) }, () => S.Fullscreen, v => S.Fullscreen = v);

        Section(p, "Modo Jogo");
        Check(p, "Modo jogo automático em tela cheia ou janela sem bordas", () => S.GameMode, v => S.GameMode = v);
        Note(p, "Com um jogo (ou vídeo em tela cheia) em primeiro plano, a ilha aplica as ações abaixo e continua sem roubar o foco do jogo. Ao sair, tudo volta ao normal e os avisos segurados chegam num resumo.");
        void GameCheck(string label, GameActions flag) => Check(p, label,
            () => (S.GameDefaultActions & flag) != 0,
            v => S.GameDefaultActions = v ? S.GameDefaultActions | flag : S.GameDefaultActions & ~flag);
        GameCheck("Cortar animações decorativas (transições viram corte seco)", GameActions.QuietAnimations);
        GameCheck("Desligar os olhos durante a partida", GameActions.HideEyes);
        GameCheck("Segurar avisos no Inbox (resumo ao sair)", GameActions.HoldBanners);
        GameCheck("Pausar consultas de clima, calendário, agentes e atualizações", GameActions.PauseServices);

        Section(p, "Perfis de Jogo");
        Note(p, "Exceções por aplicativo: use o nome do processo, sem .exe (ex.: cs2, eldenring). Sem perfil, o app usa as ações padrão acima. Desmarcar todas as ações tira o app do modo jogo.");
        Border FlagChip(string label, string tip, Func<bool> get, Action toggle)
        {
            var tb = K.Lbl(label, 11.5, K.Dim, true);
            var b = new Border
            {
                Height = 28, CornerRadius = new CornerRadius(11), Padding = new Thickness(9, 0, 9, 0),
                Margin = new Thickness(4, 0, 0, 0), BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand, Child = tb, ToolTip = tip
            };
            void Paint()
            {
                bool on = get();
                b.Background = on ? SegOnFill : SegOffFill;
                b.BorderBrush = on ? SegOnStroke : SegOffStroke;
                tb.Foreground = on ? K.Accent : K.Dim;
            }
            Interaction.Press(b, 0.96);
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; toggle(); Paint(); };
            b.MouseEnter += (_, _) => { if (!get()) b.Background = K.RowHover; };
            b.MouseLeave += (_, _) => Paint();
            b.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { e.Handled = true; toggle(); Paint(); } };
            FK.Focusable(b, label);
            Paint();
            return b;
        }
        var profileRows = new StackPanel();
        var addRow = new Grid { Margin = new Thickness(0, K.GapToggle, 0, 0) };
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var appBox = K.Box("Processo (ex.: cs2)");
        appBox.Height = 34; appBox.FontSize = K.Snap(12.5); appBox.Margin = new Thickness(0, 0, 10, 0);
        addRow.Children.Add(appBox);
        var addHost = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var addBtn = BtnIn(addHost, "Adicionar perfil", AddProfile);
        addBtn.Margin = new Thickness(0);
        Grid.SetColumn(addHost, 1);
        addRow.Children.Add(addHost);
        void RefreshProfiles()
        {
            profileRows.Children.Clear();
            if (S.GameProfiles.Count == 0)
            {
                var empty = K.T("Nenhum perfil ainda: todos os apps em tela cheia usam as ações padrão.", 11.5, K.Faint);
                empty.TextWrapping = TextWrapping.Wrap; empty.Margin = new Thickness(0, 8, 0, 2);
                profileRows.Children.Add(empty);
                return;
            }
            foreach (var prof in S.GameProfiles.ToList())
            {
                var profRef = prof;
                var row = new Grid { Margin = new Thickness(0, 8, 0, 0), MinHeight = 30 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var name = K.T(profRef.App, 12.5, K.Fg);
                name.VerticalAlignment = VerticalAlignment.Center; name.TextTrimming = TextTrimming.CharacterEllipsis;
                name.Margin = new Thickness(0, 0, 12, 0);
                row.Children.Add(name);
                var chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                // Só comportamento: não reconstrói a barra de seções nem recaptura o vidro à toa.
                void Save() => Settings.Apply(SettingsChange.Behavior);
                void Flip(GameActions flag) { profRef.Actions ^= flag; Save(); }
                chips.Children.Add(FlagChip("Olhos", "Desligar os olhos neste app", () => (profRef.Actions & GameActions.HideEyes) != 0, () => Flip(GameActions.HideEyes)));
                chips.Children.Add(FlagChip("Anim.", "Cortar animações decorativas neste app", () => (profRef.Actions & GameActions.QuietAnimations) != 0, () => Flip(GameActions.QuietAnimations)));
                chips.Children.Add(FlagChip("Avisos", "Segurar avisos neste app", () => (profRef.Actions & GameActions.HoldBanners) != 0, () => Flip(GameActions.HoldBanners)));
                chips.Children.Add(FlagChip("Fundos", "Pausar consultas periódicas neste app", () => (profRef.Actions & GameActions.PauseServices) != 0, () => Flip(GameActions.PauseServices)));
                var remove = FlagChip("Remover", "Remover este perfil", () => false, () => { S.GameProfiles.Remove(profRef); Save(); RefreshProfiles(); });
                remove.Margin = new Thickness(10, 0, 0, 0);
                chips.Children.Add(remove);
                Grid.SetColumn(chips, 1);
                row.Children.Add(chips);
                profileRows.Children.Add(row);
            }
        }
        void AddProfile()
        {
            string raw = appBox.Text.Trim();
            if (raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) raw = raw[..^4];
            if (raw.Length == 0) return;
            if (!S.GameProfiles.Any(x => string.Equals(x.App, raw, StringComparison.OrdinalIgnoreCase)))
                S.GameProfiles.Add(new GameProfile { App = raw });
            appBox.Text = "";
            Settings.Apply(SettingsChange.Behavior);
            RefreshProfiles();
        }
        appBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { AddProfile(); e.Handled = true; } };
        AddRow(p, addRow);
        AddRow(p, profileRows);
        RefreshProfiles();

        Section(p, "Energia");
        Check(p, "Modo economia automático em bateria (abaixo de 20%)", () => S.AutoEco, v => { S.AutoEco = v; Eco.Evaluate(); });
        Note(p, "Espaça o tique, desliga espectro/HUD e suspende clima e calendário até voltar à tomada. Nenhuma animação muda — o ganho vem de não trabalhar à toa.");

        Section(p, "Integração com o Sistema");
        Check(p, "Iniciar automaticamente com o Windows", () => S.StartWithWindows, v => S.StartWithWindows = v);
        Check(p, "Exibir ícone na bandeja do sistema", () => S.ShowTrayIcon, v => S.ShowTrayIcon = v);

        Section(p, "Sessões de Foco & Pomodoro");
        Slide(p, "Duração do foco (min)", 5, 90, () => S.FocusMinutes, v => S.FocusMinutes = (int)v);
        Slide(p, "Pausa curta (min)", 1, 30, () => S.ShortBreakMinutes, v => S.ShortBreakMinutes = (int)v);
        Slide(p, "Pausa longa (min)", 5, 60, () => S.LongBreakMinutes, v => S.LongBreakMinutes = (int)v);
        Slide(p, "Ciclos até a pausa longa", 2, 8, () => S.SessionsBeforeLongBreak, v => S.SessionsBeforeLongBreak = (int)v);
        Check(p, "Avançar fase automaticamente", () => S.AutoStartNextPhase, v => S.AutoStartNextPhase = v);
        Check(p, "Não perturbar durante o foco (segura os banners e entrega um resumo no fim)", () => S.FocusDnd, v => S.FocusDnd = v);
        Note(p, "As notificações continuam chegando ao Inbox; só o banner na ilha fica retido. Alarmes do Timer e o aviso de fim do foco aparecem normalmente.");
        return p;
    }

    StackPanel ModulesTab()
    {
        var p = Panel();
        Section(p, "Módulos Corporativos");
        Note(p, "Módulos inativos não consomem recursos de CPU ou memória em segundo plano.");
        Note(p, "Arraste um cartão para qualquer ponto da lista — inclusive o vão entre dois e o espaço vazio no fim —: a barra da ilha acompanha na hora. O botão direito do mouse move sem arrastar, e as setas do teclado movem o cartão em foco.");

        // Prévia da barra: a ordem escolhida vira uma faixa de ícones + nomes, a mesma leitura de cima para baixo da
        // barra lateral da ilha. Antes a única pista da ordem era o texto da nota, e as setinhas não mostravam destino.
        var preview = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
        Host(p).Children.Add(PreviewBox("Prévia da barra", preview));

        // Os módulos são cartões arrastáveis: a ordem da lista é a ordem da barra (remontada a cada movimento).
        // Grade de duas colunas iguais que usa a largura útil do cartão (o WrapPanel de largura fixa deixava a
        // lista no meio do cartão, com ar à direita).
        var tiles = new Grid { Margin = new Thickness(-4, 0, -4, 0) };
        Host(p).Children.Add(tiles);
        var undoModules = UndoBar();
        Host(p).Children.Add(undoModules.Box);
        void FillModules()
        {
            var order = Modules.Order().ToList();
            preview.Children.Clear();
            var enabled = order.Where(Settings.Current.IsOn).ToList();
            if (enabled.Count == 0) preview.Children.Add(K.T("Nenhum módulo ligado — a barra da ilha fica só com a engrenagem.", 11.5, K.Label));
            foreach (var id in enabled) preview.Children.Add(ModuleChip(id));
            FillTwoColumns(tiles, order, id => ModuleTile(id, FillModules));
        }
        FillModules();
        DragList.Attach(tiles, ModuleDrag, false, DragList.Tint, FillModules,
            before => undoModules.Show("Ordem da barra alterada.", () => { ModuleDrag.Commit(before); FillModules(); }));
        Btn(p, "Restaurar ordem padrão da barra", () => { S.NavOrder = Modules.All.Select(m => m.Id).ToList(); Settings.Apply(SettingsChange.Modules); Close(); ShowSingle(); });

        return p;
    }

    /// <summary>Caixa de uma prévia: legenda curta e o desenho dentro de um cartão.</summary>
    static FrameworkElement PreviewBox(string caption, FrameworkElement content)
    {
        var box = new StackPanel();
        box.Children.Add(K.T(caption, 11, K.Label, true));
        box.Children.Add(content);
        return new Border
        {
            Background = K.Card, BorderBrush = K.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, K.GapRow, 0, K.GapGroup), Child = box
        };
    }

    static readonly DragGroup ModuleDrag = new("TzIsland.Module", Modules.Order, Modules.Commit, Modules.MoveTo, Modules.Move,
        "cima", "baixo", "o topo");
    /// <summary>Ícone do módulo: a faísca da marca para IA, o traço fino da barra para os demais.</summary>
    static FrameworkElement ModuleGlyph(string id, double size, Brush tone)
        => id == "ai" ? Brand.Sparkle(size, tone) : Ico.Module(id, size, tone, 1.7);

    /// <summary>Pílula da prévia da barra: mesmo ícone e nome que o módulo mostra na ilha.</summary>
    static Border ModuleChip(string id)
        => Chip(ModuleGlyph, id, 12, Modules.Title(id), new Thickness(9, 3, 10, 3), new Thickness(0, 0, 5, 5));

    /// <summary>Pílula de qualquer uma das prévias: ícone pequeno e nome, dentro de uma borda arredondada.</summary>
    static Border Chip(Func<string, double, Brush, FrameworkElement> glyph, string id, double size, string title,
        Thickness padding, Thickness margin)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(glyph(id, size, K.Label).Vc());
        var t = K.T(title, 10.5, K.Label, true); t.Margin = new Thickness(6, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(t);
        return new Border
        {
            Background = K.Raised, BorderBrush = K.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            Padding = padding, Margin = margin, Child = row
        };
    }

    /// <summary>
    /// Preenche uma grade de duas colunas iguais, na ordem da lista. Uma célula sozinha na última linha ocupa as
    /// duas colunas: assim a grade fecha sem buraco à direita (o print mostrava "Ditado" sozinho na coluna esquerda
    /// e um vão do tamanho de um cartão ao lado).
    /// </summary>
    static void FillTwoColumns(Grid g, IReadOnlyList<string> ids, Func<string, FrameworkElement> make)
    {
        g.Children.Clear();
        g.ColumnDefinitions.Clear();
        g.RowDefinitions.Clear();
        for (int c = 0; c < 2; c++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int r = 0; r < (ids.Count + 1) / 2; r++) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < ids.Count; i++)
        {
            var el = make(ids[i]);
            Grid.SetRow(el, i / 2);
            Grid.SetColumn(el, i % 2);
            if (i == ids.Count - 1 && ids.Count % 2 == 1) Grid.SetColumnSpan(el, 2);
            g.Children.Add(el);
        }
    }

    /// <summary>
    /// Cartão de um módulo da barra. A ordem se muda arrastando o cartão sobre outro (metade esquerda = antes, direita =
    /// depois); o menu do botão direito repete o movimento sem arrastar. O cartão desligado fica apagado e continua no
    /// lugar, para não pular de posição quando for religado.
    /// </summary>
    static Border ModuleTile(string id, Action refresh) =>
        DragCard(ModuleDrag, id, Modules.Title(id), ModuleGlyph(id, 15, K.Fg), Settings.Current.IsOn(id),
            on => { Settings.Current.Modules[id] = on; Settings.Apply(SettingsChange.Modules); }, refresh);

    /// <summary>
    /// Cartão arrastável de um módulo da barra da ilha: alça, ícone, nome e
    /// interruptor. Quem aceita o drop é a lista (<see cref="DragList"/>), não o cartão: sem AllowDrop no painel o
    /// WPF pede o destino ao painel de trás (que só aceita arquivos) e o cursor vira o sinal de bloqueio.
    /// </summary>
    static Border DragCard(DragGroup group, string id, string title, FrameworkElement glyph, bool on,
        Action<bool> onToggle, Action refresh)
    {
        var g = K.Cols("auto", "auto", "*", "auto");
        var grip = Ico.Make("grip", 14, K.Faint, 2).M(0, 0, 8, 0).Vc();
        grip.Cursor = Cursors.SizeAll;
        grip.ToolTip = "Arraste para mudar a ordem";
        var badge = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(8), Background = K.CardStrong, Margin = new Thickness(0, 0, 10, 0) };
        badge.Child = glyph;
        var name = K.T(title, 12.8, K.Fg, true);
        name.TextTrimming = TextTrimming.CharacterEllipsis; name.VerticalAlignment = VerticalAlignment.Center;
        // Tile de 45 px: a tinta cai 3 px abaixo do centro; a margem de 4,8 DIP sobe o texto 3 px.
        name.Margin = new Thickness(0);
        name.ToolTip = title;
        var sw = new SwitchToggle { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }.Named(title);
        sw.SnapTo(on);

        // Altura de uma linha de conteúdo (24 do selo + 2 de borda = 26), não 50 DIP para um rótulo de uma linha.
        var tile = new Border
        {
            Height = 36, CornerRadius = new CornerRadius(12), Background = K.Raised, BorderBrush = K.Stroke,
            BorderThickness = new Thickness(1), Padding = new Thickness(10, 0, 12, 0), Margin = new Thickness(4),
            Cursor = Cursors.Hand
        };
        g.Children.Add(grip); g.Children.Add(badge.At(col: 1)); g.Children.Add(name.At(col: 2)); g.Children.Add(sw.At(col: 3));
        tile.Child = g;

        void Paint()
        {
            tile.Background = sw.IsOn ? K.Raised : K.Card;
            g.Opacity = sw.IsOn ? 1 : 0.55;
        }
        Paint();
        sw.Toggled += v => { onToggle(v); Paint(); };

        // O mesmo gesto da barra da ilha: arrastar começa na alça ou no cartão; o interruptor continua sendo só
        // interruptor (é o que o predicado exclui).
        DragList.DragSource(tile, group, id, src => Inside<SwitchToggle>(src));
        // Alternativa sem arrastar: menu de contexto, setas do teclado com o cartão em foco e nome para o leitor de tela.
        tile.Focusable = true;
        System.Windows.Automation.AutomationProperties.SetName(tile, title);
        tile.IsKeyboardFocusedChanged += (_, _) => DragList.Tint(tile, tile.IsKeyboardFocused);
        tile.KeyDown += (_, e) =>
        {
            int step = e.Key is System.Windows.Input.Key.Up or System.Windows.Input.Key.Left ? -1
                     : e.Key is System.Windows.Input.Key.Down or System.Windows.Input.Key.Right ? +1 : 0;
            if (step == 0) return;
            e.Handled = true;
            group.Move(id, step);
            tile.Dispatcher.InvokeAsync(refresh);
        };

        var menu = new ContextMenu();
        menu.Items.Add(Item("Mover para " + group.Up, () => { group.Move(id, -1); refresh(); }));
        menu.Items.Add(Item("Mover para " + group.Down, () => { group.Move(id, +1); refresh(); }));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Mover para " + group.First, () => { group.MoveTo(id, 0); refresh(); }));
        tile.ContextMenu = menu;
        return tile;
    }

    /// <summary>
    /// "Desfazer" depois de mover um cartão. O modo de edição da ilha cancela com Esc porque o gesto ainda existe;
    /// aqui ele já terminou, então a volta precisa de um botão — sem ele, um drop errado por uma posição só se
    /// conserta repetindo o gesto ou apagando a ordem inteira no "Restaurar padrão".
    /// </summary>
    static (Border Box, Action<string, Action> Show) UndoBar()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var text = K.T("", 11.5, K.Label);
        text.VerticalAlignment = VerticalAlignment.Center;
        var link = new Button
        {
            Content = "Desfazer", Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Foreground = K.Accent, Cursor = Cursors.Hand, Padding = new Thickness(8, 0, 4, 0),
            FontSize = K.Snap(11.5), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(text);
        row.Children.Add(link);
        var box = new Border
        {
            Background = K.Card, BorderBrush = K.Stroke, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 3, 6, 3),
            Margin = new Thickness(0, K.GapRow, 0, 0), HorizontalAlignment = HorizontalAlignment.Left,
            Visibility = Visibility.Collapsed, Child = row
        };
        Action? undo = null;
        Interaction.Press(link, 0.96);
        link.Click += (_, _) => { undo?.Invoke(); box.Visibility = Visibility.Collapsed; };
        void Show(string message, Action back) { text.Text = message; undo = back; box.Visibility = Visibility.Visible; }
        return (box, Show);
    }

    static MenuItem Item(string text, Action click)
    {
        var m = new MenuItem { Header = text };
        m.Click += (_, _) => click();
        return m;
    }

    /// <summary>O clique começou dentro de um controle que tem o próprio comportamento (interruptor, botão)?</summary>
    static bool Inside<T>(object? source)
        where T : DependencyObject
    {
        for (var d = source as DependencyObject; d != null;
             d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is T) return true;
        return false;
    }

    StackPanel Notifs()
    {
        var p = Panel();
        Section(p, "Notificações & Alertas");
        Check(p, "Exibir banner dinâmico na ilha ao receber eventos", () => S.BannerEnabled, v => S.BannerEnabled = v);
        Slide(p, "Duração do banner (s)", 2, 12, () => S.BannerSeconds, v => S.BannerSeconds = v, "0.0");
        Check(p, "Integrar à central de notificações do Windows", () => S.ListenWindowsNotifications, v => S.ListenWindowsNotifications = v);
        Check(p, "Exibir pré-visualização do conteúdo", () => S.NotificationPreview, v => S.NotificationPreview = v);
        var status = Note(p, "");
        void UpdateStatus() => status.Text = "Status da API de notificações do Windows: " + Svc.WinNotifs.Status;
        status.Loaded += (_, _) => { Svc.WinNotifs.StatusChanged -= UpdateStatus; Svc.WinNotifs.StatusChanged += UpdateStatus; UpdateStatus(); };
        status.Unloaded += (_, _) => Svc.WinNotifs.StatusChanged -= UpdateStatus;
        UpdateStatus();
        return p;
    }

    StackPanel Integrations()
    {
        var p = Panel();
        Section(p, "Serviço de Clima");
        var city = Text(p, "Localidade", () => S.City, _ => { });
        Btn(p, "Localizar coordenadas", async () =>
        {
            var r = await WeatherService.GeocodeAsync(city.Text);
            if (r == null) { MessageBox.Show("Cidade não encontrada."); return; }
            S.City = r.Value.Name; S.Latitude = r.Value.Lat; S.Longitude = r.Value.Lon; city.Text = r.Value.Name; Settings.Apply();
        });

        Section(p, "Calendários Externos");
        Text(p, "URLs de calendários iCalendar (.ics) — um por linha", () => string.Join("\n", S.IcsUrls), v => { S.IcsUrls = v.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList(); _ = Svc.Calendar.RefreshIcsAsync(); }, true);

        Section(p, "Endpoints de IA Personalizados");
        Text(p, "Formato: Nome|URL (ex.: Ollama Local|http://localhost:11434/v1/models)",
            () => string.Join("\n", S.Endpoints.Select(e => e.Name + "|" + e.Url)),
            v => S.Endpoints = v.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('|', 2)).Select(a => new EndpointItem { Name = a[0], Url = a.Length > 1 ? a[1] : a[0] }).ToList(), true);

        Section(p, "Monitoramento de Diretórios");
        Check(p, "Monitorar pasta Downloads", () => S.WatchDownloads, v => S.WatchDownloads = v);
        Text(p, "Caminho de Downloads", () => S.DownloadsPath, v => S.DownloadsPath = v);
        Check(p, "Monitorar capturas de tela", () => S.WatchScreenshots, v => S.WatchScreenshots = v);
        Text(p, "Caminho de Capturas", () => S.ScreenshotsPath, v => S.ScreenshotsPath = v);

        Section(p, "Reconhecimento de Fala");
        Text(p, "Idioma do Ditado (código BCP-47, ex.: pt-BR, en-US)", () => S.DictationLanguage, v => S.DictationLanguage = v);
        return p;
    }

    StackPanel Hotkeys()
    {
        var p = Panel();
        Section(p, "Atalhos Globais do Sistema");
        Note(p, "Formatos aceitos: Ctrl+Alt+Space, Ctrl+Shift+D... Teclas modificadoras: Ctrl, Alt, Shift, Win.");
        Text(p, "Abrir a ilha / modo de edição dos cartões", () => S.ToggleHotkey, v => S.ToggleHotkey = v);
        Note(p, "Com a ilha fechada, este atalho abre a ilha. Com ela aberta, liga e desliga o modo de edição: os cartões tremem e você pode arrastá-los entre as seções (segure sobre um ícone da barra lateral para trocar de seção com o cartão na mão). Também dá para entrar pelo botão direito na ilha > Editar cartões.");
        Text(p, "Ativar / pausar ditado por voz", () => S.DictationHotkey, v => S.DictationHotkey = v);
        Text(p, "Captura rápida: nova nota de qualquer app", () => S.CaptureHotkey, v => S.CaptureHotkey = v);
        Note(p, "Abre a ilha em Produtividade, numa nota nova, com o cursor pronto. Deixe vazio para desligar. Como os outros atalhos, passa a valer ao reiniciar o app.");

        Section(p, "Rotinas: vários comandos numa ordem só");
        Note(p, "Uma rotina por linha, no formato Nome = passos. Os passos são os mesmos comandos da linha de comando, separados por \";\": dnd on, timer 25m start, page focus, volume 40, mute on, media play. Cada rotina aparece na paleta (Ctrl+K) como \"Rotina: Nome\".");
        Text(p, "Rotinas salvas", () => S.Routines, v => S.Routines = v, true);
        return p;
    }

    StackPanel Privacy()
    {
        var p = Panel();
        Section(p, "Sensores de Privacidade");
        Note(p, "Acesso à câmera e microfone é estritamente pontual. Nenhum fluxo é transmitido para a internet.");
        Check(p, "Monitorar uso do microfone por aplicativos", () => S.MonitorMicrophone, v => S.MonitorMicrophone = v);
        Check(p, "Não perturbar enquanto o microfone estiver em uso", () => S.MicDnd, v => S.MicDnd = v);
        Note(p, "Em chamadas e reuniões os banners ficam retidos, como no foco do Pomodoro. Quando o app solta o microfone, um resumo aparece com o que chegou. Depende do monitoramento acima.");
        Check(p, "Habilitar módulo de Câmera (Mirror)", () => S.IsOn("mirror"), v => S.Modules["mirror"] = v);
        Check(p, "Habilitar módulo de Ditado de Voz", () => S.IsOn("dictation"), v => S.Modules["dictation"] = v);

        Section(p, "Letras e Área de Transferência");
        Check(p, "Buscar letras sincronizadas na internet (LRCLIB) quando a página de Mídia estiver aberta", () => S.LyricsEnabled, v => S.LyricsEnabled = v);
        Note(p, "Só o título, o artista e a duração da faixa são enviados ao buscar a letra. Nada mais sai do seu PC.");
        Check(p, "Salvar histórico da área de transferência", () => S.ClipboardHistoryEnabled, v => S.ClipboardHistoryEnabled = v);
        Slide(p, "Itens no histórico (sem contar os fixados)", 10, 100, () => S.ClipboardMax, v => S.ClipboardMax = (int)v);
        Note(p, "O histórico comum fica só na memória e some ao sair do app; somente os itens que você fixa são salvos em disco. Conteúdo que gerenciadores de senha marcam como privado é ignorado.");
        Btn(p, "Limpar histórico da área de transferência (mantém os fixados)", () => Svc.Clipboard.ClearUnpinned());

        Section(p, "Armazenamento Local");
        Note(p, "Todos os dados de produtividade ficam salvos exclusivamente no seu computador, numa pasta do seu próprio perfil de usuário (pasta \"TzIsland\"). Nada é enviado para a internet. Use o botão abaixo para abrir essa pasta.");
        Btn(p, "Abrir pasta de dados no Explorador", () => Process.Start("explorer.exe", Settings.DataDir));
        Btn(p, "Limpar histórico do Inbox", Hub.ClearInbox);
        Btn(p, "Excluir dados locais e backups…", danger: true, click: () =>
        {
            if (MessageBox.Show("Apagar permanentemente notas, tarefas, agenda local, histórico de foco e água, bandeja, itens fixados, letras em cache, registros e backups automáticos? Os ajustes serão mantidos. O aplicativo será fechado.", "TzIsland", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes
                && Application.Current is App app)
            { app.DeleteDataOnExit = true; app.Shutdown(); }
        });
        return p;
    }
}

/// <summary>
/// Prévia viva da ilha dentro do cartão 1: o formato escolhe a largura da cápsula e o tema escolhe o material
/// (vidro claro, fumê ou preto opaco). É o mesmo desenho em miniatura — não uma captura de tela.
/// </summary>
sealed class IslandPreview : Border
{
    readonly Border _pill = new();
    readonly TextBlock _name;

    public IslandPreview()
    {
        CornerRadius = new CornerRadius(14);
        Background = K.Hex("#FF0B0C0D");
        BorderBrush = K.AccentTint(0x26);
        BorderThickness = new Thickness(1);

        var grid = new Grid();
        // Brilho lime de fundo: o painel escuro com luz verde da referência.
        grid.Children.Add(new Border
        {
            Background = new RadialGradientBrush(new GradientStopCollection { K.AccentStop(0x46, 0), K.AccentStop(0, 1) }),
            IsHitTestVisible = false
        });

        var logo = SettingsWindow.LogoMark(20, 6);

        _name = K.T("TzIsland", 10.5, K.Fg, true).M(6, 0, 0, 0).Vc();
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(logo);
        left.Children.Add(_name);

        var icons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        foreach (var gl in new[] { "\uE701", "\uE767", "\uE706" })
            icons.Children.Add(K.Glyph(gl, 9.5, K.Label).M(0, 0, 6, 0).Vc());

        var face = K.Cols("*", "auto");
        face.Children.Add(left);
        face.Children.Add(icons.At(col: 1));

        _pill.Height = 34; _pill.CornerRadius = new CornerRadius(17); _pill.BorderThickness = new Thickness(1);
        _pill.Padding = new Thickness(9, 0, 9, 0);
        _pill.HorizontalAlignment = HorizontalAlignment.Center; _pill.VerticalAlignment = VerticalAlignment.Center;
        _pill.Child = face;
        grid.Children.Add(_pill);
        Child = grid;
    }

    public void Sync(IslandStyle style, IslandLook look)
    {
        _pill.Width = style == IslandStyle.Floating ? 148 : 186;
        _pill.Background = look switch
        {
            IslandLook.LiquidGlass => K.Hex("#CCF2F4F7"),
            IslandLook.DarkGlass => K.Hex("#D91A1B1E"),
            _ => K.Hex("#FF000000")
        };
        _pill.BorderBrush = look == IslandLook.SolidBlack ? K.Hex("#28FFFFFF") : K.Hex("#40FFFFFF");
        _name.Foreground = look == IslandLook.LiquidGlass ? K.Ink : K.Fg;
        _pill.Effect = look == IslandLook.SolidBlack ? null : new DropShadowEffect
        {
            Color = K.Accent.Color, BlurRadius = 30, ShadowDepth = 0, Opacity = 0.32
        };
    }
}
