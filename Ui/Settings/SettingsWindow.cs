using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Shell;

namespace TzOrbity;

/// <summary>Janela de Ajustes: moldura própria, barra lateral com busca e a página escolhida.</summary>
public sealed class SettingsWindow : Window
{
    static SettingsWindow? _inst;
    public static SettingsWindow ShowSingle(string? page = null)
    {
        if (_inst == null) { _inst = new SettingsWindow(); _inst.Closed += (_, _) => _inst = null; }
        if (page != null) _inst.OpenPage(page);
        _inst.Show();
        if (_inst.WindowState == WindowState.Minimized)
            _inst.WindowState = _inst._fullScreen ? WindowState.Maximized : WindowState.Normal;
        return _inst;
    }

    /// <summary>A tela cheia dos Ajustes não pode contar como app em tela cheia para a ilha.</summary>
    internal static bool IsWindow(IntPtr hwnd) => _inst is { } open && open._hwnd == hwnd;

    static AppSettings S => Settings.Current;

    const string Island = "ILHA", Content_ = "CONTEÚDO", App_ = "APLICATIVO";

    // A tabela vem antes de PageIds: os campos estáticos são iniciados na ordem do texto.
    static readonly PageDef[] Defs =
    {
        new("aparencia", Island, "Aparência", "O visual da ilha.", "\uE706", p => p.Appearance()),
        new("movimento", Island, "Movimento", "Como a ilha se mexe.", "\uE945", p => p.MotionPage()),
        new("comportamento", Island, "Comportamento", "Quando a ilha abre e recolhe.", "\uE713", p => p.Behavior()),
        new("recolhida", Island, "Ilha recolhida", "O que aparece e o que o mouse faz com ela fechada.", "\uE73F", p => p.Collapsed()),
        new("modulos", Content_, "Módulos", "O que entra na barra da ilha e em que ordem.", "\uE772", p => p.ModulesPage()),
        new("foco", Content_, "Foco e timers", "Pomodoro, pausas e silêncio durante o foco.", "\uE916", p => p.FocusPage()),
        new("midia", Content_, "Mídia e som", "Capas, letras e os sons da ilha.", "\uE8D6", p => p.MediaAndSound()),
        new("notificacoes", Content_, "Notificações", "O que a ilha avisa e quando fica quieta.", "\uE715", p => p.Notifications()),
        new("integracoes", Content_, "Integrações", "Serviços e pastas que alimentam a ilha.", "\uE71B", p => p.Integrations()),
        new("orb", Content_, "E aí, Orb", "O assistente da ilha: o que ele faz e como falar com ele.", "\uE720", p => p.Orb()),
        new("geral", App_, "Geral", "Inicialização, atualizações e versão.", "\uE80F", p => p.General()),
        new("novidades", App_, "Novidades", "O que mudou em cada versão.", "\uE789", p => p.News()),
        new("atalhos", App_, "Atalhos e rotinas", "Teclas que chamam a ilha de qualquer lugar.", "\uE765", p => p.Shortcuts()),
        new("jogos", App_, "Jogos e energia", "O que a ilha corta quando o computador precisa de fôlego.", "\uE7FC", p => p.Games()),
        new("privacidade", App_, "Privacidade e dados", "O que fica guardado e o que sai do computador.", "\uE72E", p => p.Privacy()),
        new("diagnostico", App_, "Diagnóstico", "Saúde do app e o que fazer se algo falhar.", "\uE9D9", p => p.DiagnosticsPage()),
    };

    /// <summary>Ids na ordem da barra lateral.</summary>
    public static readonly string[] PageIds = Defs.Select(d => d.Id).ToArray();

    // Régua da moldura.
    const double WindowRadius = 8, TitleBarH = 46, SidebarW = 247, SidebarRadius = 24;
    const double NavRowH = 32, NavRadius = 10, NavIcon = 16, NavHeadH = 22, NavGroupGap = 10, NavMaxGap = 4;
    const double FramePad = 16, ContentGap = 24, ContentMaxW = 920;

    readonly Grid _pageHost = new(), _pageView = new();
    readonly NavDrop _navDrop = new() { BlobHeight = NavRowH, Radius = NavRadius, Inset = 14, Margin = new Thickness(10, 0, 10, 0) };
    readonly RailLight _navLight = new() { Radius = SidebarRadius };
    readonly StackPanel _navList = new() { Margin = new Thickness(10, 4, 10, 0) };
    readonly List<NavItem> _nav = new();
    ScrollViewer _navScroll = null!;
    FrameworkElement _navBox = null!;
    int _tab = -1;
    internal string PageShown => _tab < 0 ? "" : Defs[_tab].Id;

    SettingsPage? _page;
    ScrollViewer? _scroll;
    Border? _veil;
    bool _veilHidden, _gone;

    // busca
    TextBox _search = null!;
    ScrollViewer _results = null!;
    readonly StackPanel _resultList = new() { MaxWidth = ContentMaxW, Margin = new Thickness(0, 4, 12, 18) };
    readonly List<(Button Button, SettingEntry Entry)> _found = new();
    List<SettingEntry>? _index;
    int _selected, _indexing = -1;

    // aplicação
    readonly DispatcherTimer _apply = new() { Interval = TimeSpan.FromMilliseconds(70) };
    SettingsChange _pending;
    bool _preview, _syncQueued;
    int _applying;

    Button? _closeBtn;
    IntPtr _hwnd;

    sealed record NavItem(RadioButton Button, Action<bool, bool> Paint);

    internal bool Gone => _gone;

    public SettingsWindow()
    {
        Title = "TzOrbity — Configurações";
        ScreenCapture.Watch(this);
        Icon = AppIcon.Window();
        MinWidth = 940; MinHeight = 560;
        // Cabe na área de trabalho de verdade (a 125% em 1080p sobram ~830 DIP).
        var wa = SystemParameters.WorkArea;
        Width = Math.Min(1194, Math.Max(MinWidth, wa.Width - 32));
        Height = Math.Min(720, Math.Max(MinHeight, wa.Height - 16));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        // Moldura desenhada por nós; o WindowChrome devolve o arrastar e o redimensionar que o None tira.
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        AllowsTransparency = false;   // janela opaca: com camada em alpha o Windows desliga o ClearType
        Background = K.Bg;
        Foreground = K.Fg;
        FontFamily = K.Font;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
        TextOptions.SetTextHintingMode(this, TextHintingMode.Fixed);
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = TitleBarH,
            ResizeBorderThickness = new Thickness(6),
            // Raio zero: o canto é do DWM. Com raio aqui E lá apareciam dois contornos no mesmo canto.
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
            catch (Exception e) { Log.Write(e); }
        };
        SizeChanged += (_, _) => ApplyCorners();
        ContentRendered += (_, _) => ApplyCorners();   // último ajuste depois de o DWM compor a janela
        StateChanged += (_, _) =>
        {
            ApplyCorners();
            if (WindowState == WindowState.Minimized) _page?.Hide();
            else if (IsVisible) _page?.Show();
        };
        Loaded += (_, _) => _page?.Show();
        Activated += (_, _) => QueueSync();
        Deactivated += (_, _) => _page?.CancelCapture();

        var body = K.Cols($"{(int)(SidebarW + FramePad)}", "*");
        body.Children.Add(Sidebar());
        _pageHost.Margin = new Thickness(ContentGap, 6, FramePad, 0);
        _results = K.Scroll(_resultList, edgeFade: false);
        _results.Visibility = Visibility.Collapsed;
        _pageHost.Children.Add(_pageView);
        _pageHost.Children.Add(_results);
        body.Children.Add(_pageHost.At(col: 1));

        var shell = K.Rows("46", "*");
        shell.Children.Add(TitleBar());
        shell.Children.Add(body.At(row: 1));
        shell.Margin = new Thickness(1);   // o conteúdo fica 1 DIP adentro do rim
        var root = new Grid { Background = K.Bg };
        root.Children.Add(shell);
        root.Children.Add(_frame);
        Content = root;

        _apply.Tick += (_, _) => Flush();
        Settings.ChangedKind += OnExternalChange;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SelectPage(0, false);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _page?.Commit();
        Flush();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _gone = true;
        Settings.ChangedKind -= OnExternalChange;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        _apply.Stop();
        Retire();
        Hotkeys.Record(false);
        _navDrop.Stop();
        base.OnClosed(e);
    }

    // ---------------- aplicação dos ajustes ----------------

    /// <summary>Junta as mudanças dos próximos 70 ms; a prévia na ilha sai no máximo uma vez por aplicação.</summary>
    internal void Queue(SettingsChange kind, bool preview = false)
    {
        _pending |= kind;
        _preview |= preview;
        _index = null;
        _apply.Stop();
        _apply.Start();
    }

    internal void Flush()
    {
        _apply.Stop();
        if (_pending == 0) return;
        var kind = _pending;
        bool preview = _preview;
        _pending = 0;
        _preview = false;
        ApplyNow(kind);
        if (preview) Settings.RequestPreview();
    }

    internal void ApplyNow(SettingsChange kind)
    {
        _applying++;
        try { Settings.Apply(kind); }
        finally { _applying--; }
    }

    // Mudança vinda de fora (fixar pela ilha, módulo pela paleta...): a página relê os valores.
    void OnExternalChange(SettingsChange kind)
    {
        if (_applying > 0 || _gone) return;
        _index = null;
        QueueSync();
    }

    void QueueSync()
    {
        if (_syncQueued || _gone) return;
        _syncQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            _syncQueued = false;
            if (!_gone) _page?.Sync();
        });
    }

    void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (!_gone && _tab == 0) Rebuild();
    });

    /// <summary>Redefinição: nada pendente pode regravar o que acabou de voltar ao padrão.</summary>
    internal void ResetAll()
    {
        _apply.Stop();
        _pending = 0;
        _preview = false;
        _index = null;
        if (_page != null) _page.Retired = true;
        Settings.Reset();
        Rebuild();
    }

    // ---------------- moldura ----------------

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
        // Gravando um atalho, toda tecla é do campo (inclusive F11 e Esc).
        if (Keyboard.FocusedElement is HotkeyButton { Capturing: true }) { base.OnPreviewKeyDown(e); return; }
        if (e.Key == Key.F11 || (_fullScreen && e.Key == Key.Escape && !(_search.IsKeyboardFocusWithin && _search.Text.Length > 0)))
        {
            e.Handled = true;
            if (!e.IsRepeat) ToggleFullScreen();
            return;
        }
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            _search.Focus();
            _search.SelectAll();
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(ApplyCorners, DispatcherPriority.Loaded);
    }

    /// <summary>Traço da moldura em 1 px físico: a 125% uma linha de 1 DIP se espalha em duas colunas e picota.</summary>
    sealed class FrameLine : FrameworkElement
    {
        public Brush? Stroke { get; init; }
        double _radius = WindowRadius;
        public double Radius
        {
            get => _radius;
            set { if (_radius != value) { _radius = value; InvalidateVisual(); } }
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (Stroke == null || w <= 2 || h <= 2) return;
            double t = 1 / VisualTreeHelper.GetDpi(this).DpiScaleX;
            double half = t / 2;
            var r = Math.Max(0, Radius - half);   // raio do eixo: a borda externa cai na forma da janela
            dc.DrawRoundedRectangle(null, new Pen(Stroke, t), new Rect(half, half, w - t, h - t), r, r);
        }
    }

    // O raio é o do DWM (8 DIP). Maior que ele, a moldura deixava uma ponta escura do lado de fora em cada canto.
    readonly FrameLine _frame = new() { Stroke = RimEdge(), IsHitTestVisible = false };

    // Canto pelo DWM (atributo 33), não por região: SetWindowRgn recorta em degraus de 1 px.
    void ApplyCorners()
    {
        if (_hwnd == IntPtr.Zero) return;
        // Maximizada o Windows não arredonda: o arco cortaria a barra de título encostada na borda da tela.
        int pref = WindowState == WindowState.Maximized ? 1 : 2;   // 1 = DONOTROUND, 2 = ROUND
        try
        {
            bool round = Native.DwmSetWindowAttribute(_hwnd, 33, ref pref, 4) == 0 && pref == 2;
            _frame.Radius = round ? WindowRadius : 0;   // o Windows 10 recusa o atributo e deixa a janela reta
        }
        catch (Exception e) { Log.Write(e); }
    }

    static Brush RimEdge() => new LinearGradientBrush(new GradientStopCollection
    {
        K.AccentStop(0x8C, 0),
        K.AccentStop(0x2E, 0.28),
        new GradientStop(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF), 0.62),
        new GradientStop(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF), 1)
    }, new Point(0, 0), new Point(1, 0.35));

    static readonly BitmapImage LogoSource = LoadLogo();

    static BitmapImage LoadLogo()
    {
        var b = new BitmapImage();
        b.BeginInit();
        // URI qualificada pelo assembly: resolve também fora do exe do app (testes).
        b.UriSource = new Uri("pack://application:,,,/TzOrbity;component/Assets/icon-mini.png");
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
        brand.Children.Add(K.T("TzOrbity — Configurações", 12.8, K.Dim, true).M(12, 0, 0, 0).Vc());
        g.Children.Add(brand);
        var max = WinBtn("\uE922", "Maximizar", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        var min = WinBtn("\uE921", "Minimizar", () => WindowState = WindowState.Minimized);
        _closeBtn = WinBtn("\uE8BB", "Fechar", Close);
        var full = WinBtn("\uE740", "Tela cheia (F11)", ToggleFullScreen);
        g.Children.Add(full.At(col: 2));
        g.Children.Add(min.At(col: 3));
        g.Children.Add(max.At(col: 4));
        g.Children.Add(_closeBtn.At(col: 5));
        StateChanged += (_, _) =>
        {
            max.Visibility = _fullScreen ? Visibility.Collapsed : Visibility.Visible;
            max.Content = K.Glyph(WindowState == WindowState.Maximized ? "\uE923" : "\uE922", 10, K.Dim);
            full.Content = K.Glyph(_fullScreen ? "\uE73F" : "\uE740", 10, K.Dim);
            string tip = _fullScreen ? "Sair da tela cheia (Esc)" : "Tela cheia (F11)";
            full.ToolTip = tip;
            FK.Accessible(full, tip);
        };
        return g;
    }

    static Button WinBtn(string glyph, string tip, Action click)
    {
        var b = new Button
        {
            Style = K.Ghost, Width = 40, Height = 32, Tag = new CornerRadius(9), ToolTip = tip,
            Margin = new Thickness(0, 0, 6, 0), Content = K.Glyph(glyph, 10, K.Dim)
        };
        FK.Accessible(b, tip);
        Interaction.Press(b);
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        b.Click += (_, _) => click();
        return b;
    }

    // ---------------- barra lateral ----------------

    FrameworkElement Sidebar()
    {
        // O material opaco da ilha em camadas sob o conteúdo (o texto não entra em transformação nem máscara).
        var corner = new CornerRadius(SidebarRadius);
        var side = new Grid { Margin = new Thickness(FramePad, 6, 0, FramePad) };
        side.Children.Add(new Border { Background = IslandWindow.SolidTint, CornerRadius = corner });
        side.Children.Add(new Border { Background = IslandWindow.GrainBrush, CornerRadius = corner });
        side.Children.Add(_navLight);
        var grid = K.Rows("auto", "*");
        grid.Margin = new Thickness(1);
        side.Children.Add(grid);
        side.Children.Add(new Border
        {
            BorderBrush = IslandWindow.Rim(26), BorderThickness = new Thickness(1), CornerRadius = corner, IsHitTestVisible = false
        });
        _navBox = grid;
        grid.Children.Add(SearchField());

        var track = new Grid();
        track.Children.Add(_navDrop);       // atrás das linhas, rolando junto com elas
        track.Children.Add(_navList);
        _navScroll = K.Scroll(track, edgeFade: false);
        _navScroll.Margin = new Thickness(0, 0, 0, 8);
        grid.Children.Add(_navScroll.At(row: 1));
        _navDrop.Moved += _navLight.InvalidateVisual;
        _navLight.Span = NavSpan;
        _navScroll.ScrollChanged += (_, _) => _navLight.InvalidateVisual();
        _navList.SizeChanged += (_, _) => SyncNavDrop(false);
        _navList.PreviewKeyDown += OnNavKey;

        string group = "";
        int heads = 0;
        for (int i = 0; i < Defs.Length; i++)
        {
            if (Defs[i].Group != group)
            {
                group = Defs[i].Group;
                var head = K.Lbl(group, 12, K.Label, true);
                head.HorizontalAlignment = HorizontalAlignment.Left;
                head.VerticalAlignment = VerticalAlignment.Center;
                AutomationProperties.SetHeadingLevel(head, AutomationHeadingLevel.Level2);
                _navList.Children.Add(new Border
                {
                    Height = NavHeadH, Margin = new Thickness(13, heads == 0 ? 0 : NavGroupGap, 0, 0), Child = head
                });
                heads++;
            }
            AddNav(i);
        }

        // Comprime os vãos; se nem assim couber, a lista rola.
        _navScroll.SizeChanged += (_, _) =>
        {
            double dpi = VisualTreeHelper.GetDpi(_navScroll).DpiScaleY;
            double fixedH = _navList.Margin.Top + _nav.Count * NavRowH + heads * NavHeadH + (heads - 1) * NavGroupGap;
            double free = _navScroll.ActualHeight - fixedH;
            double gap = Math.Clamp(Math.Floor(free * dpi / _nav.Count) / dpi, 0, NavMaxGap);
            foreach (var item in _nav) item.Button.Margin = new Thickness(0, 0, 0, gap);
            if (_tab >= 0) _nav[_tab].Button.BringIntoView();
        };
        return side;
    }

    FrameworkElement SearchField()
    {
        var host = new Grid { Margin = new Thickness(12, 14, 12, 10), Height = 36 };
        _search = K.Box("Buscar ajuste");
        _search.FontSize = K.Snap(13);
        _search.Height = 36;
        _search.Padding = new Thickness(34, 0, 32, 0);
        AutomationProperties.SetName(_search, "Buscar ajuste");
        _search.ToolTip = "Buscar ajuste (Ctrl+F)";
        host.Children.Add(_search);

        var glass = K.Glyph("\uE721", 13, K.Label);
        glass.HorizontalAlignment = HorizontalAlignment.Left;
        glass.VerticalAlignment = VerticalAlignment.Center;
        glass.Margin = new Thickness(12, 0, 0, 0);
        glass.IsHitTestVisible = false;
        host.Children.Add(glass);

        var clear = new Button
        {
            Style = K.Ghost, Width = 26, Height = 26, Tag = new CornerRadius(13), HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 5, 0), Content = K.Glyph("\uE711", 10, K.Dim), Visibility = Visibility.Collapsed, ToolTip = "Limpar busca"
        };
        FK.Accessible(clear, "Limpar busca");
        clear.Click += (_, _) => { _search.Clear(); _search.Focus(); };
        host.Children.Add(clear);

        _search.TextChanged += (_, _) =>
        {
            clear.Visibility = _search.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowResults();
        };
        _search.PreviewKeyDown += OnSearchKey;
        return host;
    }

    void AddNav(int idx)
    {
        var def = Defs[idx];
        var icon = K.Glyph(def.Glyph, NavIcon, K.Label);
        icon.Width = 22; icon.HorizontalAlignment = HorizontalAlignment.Left;
        var text = K.Lbl(def.Title, 12.8, K.Dim, true);
        text.HorizontalAlignment = HorizontalAlignment.Left;
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(icon);
        row.Children.Add(text.M(10, 0, 0, 0.8));
        var pill = new Border
        {
            Height = NavRowH, CornerRadius = new CornerRadius(NavRadius), Padding = new Thickness(12, 0, 10, 0),
            Background = K.Clear, Child = row
        };
        var button = new RadioButton
        {
            Template = SettingsUi.RadioTemplate, Content = pill, FocusVisualStyle = K.Ring,
            Cursor = Cursors.Hand, GroupName = "ajustes-nav"
        };
        AutomationProperties.SetName(button, def.Title);
        if (def.Id == "novidades")
        {
            var both = new Grid();
            pill.Child = both;
            both.Children.Add(row);
            both.Children.Add(new NewsDot(button) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center });
        }

        void Paint(bool on, bool hover)
        {
            // O ativo não pinta a linha: quem marca é a gota, atrás dela.
            pill.Background = !on && hover ? K.RowHover : K.Clear;
            icon.Foreground = on ? K.Accent : hover ? K.Fg : K.Label;
            text.Foreground = on || hover ? K.Fg : K.Dim;
        }

        Interaction.Press(button, 0.97);
        button.MouseEnter += (_, _) => Paint(_tab == idx, true);
        button.MouseLeave += (_, _) => Paint(_tab == idx, false);
        button.Checked += (_, _) => SelectPage(idx);
        button.Click += (_, _) => _search.Clear();
        _navList.Children.Add(button);
        _nav.Add(new NavItem(button, Paint));
        Paint(false, false);
    }

    void OnNavKey(object sender, KeyEventArgs e)
    {
        int to = e.Key switch
        {
            Key.Up => _tab - 1,
            Key.Down => _tab + 1,
            Key.Home => 0,
            Key.End => Defs.Length - 1,
            _ => int.MinValue
        };
        if (to == int.MinValue) return;
        e.Handled = true;
        _search.Clear();
        SelectPage(Math.Clamp(to, 0, Defs.Length - 1));
        _nav[_tab].Button.Focus();
    }

    void SyncNavDrop(bool animate)
    {
        if (_tab < 0) return;
        var row = _nav[_tab].Button;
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

    // ---------------- páginas ----------------

    static int IndexOf(string idOrIndex)
    {
        if (int.TryParse(idOrIndex, out int n)) return Math.Clamp(n, 0, Defs.Length - 1);
        return Array.FindIndex(PageIds, id => string.Equals(id, idOrIndex, StringComparison.OrdinalIgnoreCase));
    }

    /// <param name="row">Título do ajuste a mostrar na página; vazio = o começo dela.</param>
    internal void OpenPage(string idOrIndex, string row = "")
    {
        int i = IndexOf(idOrIndex);
        if (i < 0) return;
        _search.Clear();
        SelectPage(i);
        if (row.Length > 0) Reveal(r => r.Entry.Title == row);
    }

    void SelectPage(int i, bool animate = true)
    {
        if (i == _tab) return;
        _page?.Commit();
        Retire();
        _tab = i;
        for (int k = 0; k < _nav.Count; k++)
        {
            bool on = k == i;
            var button = _nav[k].Button;
            if (on) button.IsChecked = true;
            KeyboardNavigation.SetIsTabStop(button, on);
            AutomationProperties.SetItemStatus(button, on ? "Selecionado" : "");
            _nav[k].Paint(on, false);
        }
        _nav[i].Button.BringIntoView();
        SyncNavDrop(animate && IsLoaded && SettingsUi.Animate);
        Mount(animate);
        if (Defs[i].Id == "novidades") News.Read();
    }

    void Retire()
    {
        if (_page == null) return;
        _page.Retired = true;
        _page.Hide();
        _page = null;
    }

    /// <summary>Monta a página atual de novo (redefinição, troca de monitores), mantendo a rolagem.</summary>
    internal void Rebuild()
    {
        if (_gone || _tab < 0) return;
        _page?.Commit();
        double offset = _scroll?.VerticalOffset ?? 0;
        Retire();
        Mount(false);
        _scroll?.ScrollToVerticalOffset(offset);
    }

    SettingsPage BuildPage(PageDef def)
    {
        var page = new SettingsPage(this, def);
        def.Build(page);
        page.Sync();
        return page;
    }

    void Mount(bool animate)
    {
        var def = Defs[_tab];
        var page = _page = BuildPage(def);

        var header = new StackPanel { Margin = new Thickness(4, 4, 0, 16) };
        var title = K.T(def.Title, 25.6, K.Fg, true);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        header.Children.Add(title);
        header.Children.Add(SettingsUi.Wrapped(def.Subtitle, 12.8, K.Dim).M(0, 6, 0, 0));

        var body = new StackPanel { MaxWidth = ContentMaxW, Margin = new Thickness(0, 0, 12, 0) };
        body.Children.Add(header);
        body.Children.Add(page.Root);

        var scroll = _scroll = K.Scroll(body, edgeFade: false);   // sem máscara de borda: ela desliga o ClearType
        var veil = _veil = new Border
        {
            Height = 26, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false, Visibility = Visibility.Collapsed,
            Background = new LinearGradientBrush(Color.FromArgb(0, K.BgColor.R, K.BgColor.G, K.BgColor.B), K.BgColor, 90)
        };
        scroll.ScrollChanged += (_, _) => veil.Visibility =
            !_veilHidden && scroll.ScrollableHeight - scroll.VerticalOffset > 1 ? Visibility.Visible : Visibility.Collapsed;

        _pageView.Children.Clear();
        _pageView.Children.Add(scroll);
        _pageView.Children.Add(veil);

        if (IsLoaded && IsVisible && WindowState != WindowState.Minimized) page.Show();
        if (animate && IsLoaded && SettingsUi.Animate)
        {
            Enter(header, 0);
            int i = 1;
            foreach (FrameworkElement section in page.Root.Children) Enter(section, i++);
        }
    }

    // Cascata curta: sobe 8 DIP com fade. No fim some tudo, para o texto parado não ficar sob transformação.
    static void Enter(FrameworkElement el, int order)
    {
        double delay = Math.Min(order, 4) * 0.012;
        var (_, tt) = Motion.Channels(el);
        MotionEngine.Jump(el, OpacityProperty, 0);
        MotionEngine.Jump(tt, TranslateTransform.YProperty, 8);
        MotionEngine.To(el, OpacityProperty, 1, Tz.Springs.Exit, delay, () => el.ClearValue(OpacityProperty));
        MotionEngine.To(tt, TranslateTransform.YProperty, 0, Tz.Springs.Exit, delay, () => el.ClearValue(RenderTransformProperty));
    }

    // ---------------- busca ----------------

    IReadOnlyList<SettingEntry> EntriesOf(PageDef def)
    {
        var page = BuildPage(def);
        page.Retired = true;
        return page.Rows.Where(r => r.Visibility == Visibility.Visible).Select(r => r.Entry).ToList();
    }

    internal IReadOnlyList<SettingEntry> IndexForTest() => _index = Defs.SelectMany(d => EntriesOf(d)).ToList();

    // Monta uma página por vez, fora do caminho da digitação.
    void BuildIndexSlices()
    {
        if (_indexing >= 0) return;
        _indexing = 0;
        var all = new List<SettingEntry>();
        void Step()
        {
            if (_gone) return;
            try { all.AddRange(EntriesOf(Defs[_indexing])); }
            catch (Exception e) { Log.Write(e); }
            if (++_indexing < Defs.Length) { Dispatcher.BeginInvoke(Step, DispatcherPriority.Background); return; }
            _indexing = -1;
            _index = all;
            if (_search.Text.Trim().Length > 0) ShowResults();
        }
        Dispatcher.BeginInvoke(Step, DispatcherPriority.Background);
    }

    void ShowResults()
    {
        string query = _search.Text.Trim();
        if (query.Length == 0)
        {
            _results.Visibility = Visibility.Collapsed;
            _pageView.Visibility = Visibility.Visible;
            _resultList.Children.Clear();
            _found.Clear();
            return;
        }
        if (_pageView.Visibility == Visibility.Visible)
        {
            _page?.Commit();
            _pageView.Visibility = Visibility.Collapsed;
            _results.Visibility = Visibility.Visible;
        }
        _resultList.Children.Clear();
        _found.Clear();
        _selected = 0;
        if (_index == null)
        {
            _resultList.Children.Add(Note("Procurando…"));
            BuildIndexSlices();
            return;
        }
        var hits = SettingsSearch.Find(query, _index);
        if (hits.Count == 0)
        {
            _resultList.Children.Add(Note("Nada encontrado. Tente outra palavra, como \"som\" ou \"atalho\"."));
            return;
        }
        var header = new StackPanel { Margin = new Thickness(4, 0, 0, 16) };
        header.Children.Add(K.T("Resultados", 25.6, K.Fg, true));
        header.Children.Add(K.T($"{hits.Count} {(hits.Count == 1 ? "ajuste" : "ajustes")} para \"{query}\"", 12.8, K.Dim).M(0, 6, 0, 0));
        _resultList.Children.Add(header);
        foreach (var entry in hits) _resultList.Children.Add(Result(entry));
        Select(0);
        _results.ScrollToVerticalOffset(0);
    }

    static TextBlock Note(string text)
    {
        var t = SettingsUi.Wrapped(text, 12.8, K.Dim);
        t.Margin = new Thickness(4, 8, 0, 0);
        AutomationProperties.SetLiveSetting(t, AutomationLiveSetting.Polite);
        return t;
    }

    Button Result(SettingEntry entry)
    {
        var col = new StackPanel();
        string where = entry.Section.Length > 0 ? $"{entry.PageTitle} › {entry.Section}" : entry.PageTitle;
        col.Children.Add(K.T(where, 12, K.Label));
        col.Children.Add(SettingsUi.Wrapped(entry.Title, K.LabelSize, K.Fg, true).M(0, 3, 0, 0));
        if (entry.Help.Length > 0) col.Children.Add(SettingsUi.Wrapped(entry.Help, 12, K.Dim).M(0, 2, 0, 0));
        var b = new Button
        {
            Style = SettingsUi.ButtonStyle, Tag = new CornerRadius(12), Padding = new Thickness(16, 10, 16, 10),
            Margin = new Thickness(0, 0, 0, 8), Background = K.Card, BorderBrush = K.CardStroke, BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = col
        };
        FK.Accessible(b, $"{entry.Title}, em {where}");
        b.Click += (_, _) => Jump(entry);
        _found.Add((b, entry));
        return b;
    }

    void Select(int i)
    {
        if (_found.Count == 0) return;
        _selected = Math.Clamp(i, 0, _found.Count - 1);
        for (int k = 0; k < _found.Count; k++)
        {
            _found[k].Button.BorderBrush = k == _selected ? K.Accent : K.CardStroke;
            AutomationProperties.SetItemStatus(_found[k].Button, k == _selected ? "Selecionado" : "");
        }
        _found[_selected].Button.BringIntoView();
    }

    void OnSearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down) Select(_selected + 1);
        else if (e.Key == Key.Up) Select(_selected - 1);
        else if (e.Key == Key.Enter && _found.Count > 0) Jump(_found[_selected].Entry);
        else if (e.Key == Key.Escape && _search.Text.Length > 0) _search.Clear();
        else return;
        e.Handled = true;
    }

    void Jump(SettingEntry entry)
    {
        _search.Clear();
        int i = IndexOf(entry.Page);
        if (i < 0) return;
        SelectPage(i, false);
        SyncNavDrop(false);
        Reveal(r => r.Entry.Section == entry.Section && r.Entry.Title == entry.Title);
    }

    void Reveal(Func<SettingsRow, bool> which) =>
        Dispatcher.BeginInvoke(() =>
        {
            if (_gone || _page == null || _scroll?.Content is not FrameworkElement content) return;
            var row = _page.Rows.FirstOrDefault(which);
            if (row == null) return;
            content.UpdateLayout();
            if (content.IsAncestorOf(row))
                _scroll.ScrollToVerticalOffset(Math.Max(0, row.TransformToAncestor(content).Transform(new Point()).Y - 80));
            row.Flash(SettingsUi.Animate);
            row.FocusControl();
        }, DispatcherPriority.Loaded);

    // ---------------- harness (--shot) ----------------

    /// <param name="idOrIndex">id da página ou número a partir de 0.</param>
    public void SelectPageForShot(string idOrIndex)
    {
        int i = IndexOf(idOrIndex);
        if (i < 0) return;
        _search.Clear();
        SelectPage(i, false);
        SyncNavDrop(false);       // a mesma página já escolhida: garante a gota assentada no PNG
    }

    public void SearchForShot(string query)
    {
        IndexForTest();
        _search.Text = query;
    }

    public void ScrollForShot(double offset) => _scroll?.ScrollToVerticalOffset(offset);

    /// <summary>--measure: o véu de fim de rolagem escurece os últimos 26 DIP e falsearia a medida da tinta.</summary>
    public void HideVeilForShot()
    {
        _veilHidden = true;
        if (_veil != null) _veil.Visibility = Visibility.Collapsed;
    }

    /// <summary>--hover: pinta o realce que o mouse pintaria.</summary>
    public void HoverForShot(string what)
    {
        if (what == "nav") { if (_nav.Count > 1) _nav[1].Paint(false, true); }
        else if (what == "close") { if (_closeBtn != null) _closeBtn.Background = K.Hex("#1AFFFFFF"); }
        else _page?.HoverForShot();
    }
}
