using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Shapes = System.Windows.Shapes;

namespace TzOrbity;

/// <summary>
/// Dynamic Island window: ultra-fluid Apple-inspired floating capsule with spring physics,
/// glassmorphism, responsive micro-animations, and enterprise-grade modular organization.
/// </summary>
public sealed partial class IslandWindow : Window, IFrameSink
{
    public static IslandWindow? Instance { get; private set; }

    enum St { Collapsed, Banner, Expanded }
    St _st = St.Collapsed;
    IntPtr _hwnd;
    HwndSource? _src;

    // Visual tree
    readonly Grid _root = new();
    readonly Border _island = new();
    readonly Grid _layers = new();
    // O MATERIAL da ilha (vidro, tint, brilho, grão e a faixa do cabeçalho) mora num palco próprio. O morph é a
    // ESCALA deste palco até o retângulo atual: a ilha não muda de Width/Height a cada quadro, então nenhum quadro de
    // transição passa por layout (era o piso de ~23 ms por quadro de abertura, medido no --bench).
    readonly Grid _shell = new();
    readonly ScaleTransform _shellScale = new(1, 1);
    // Cometa ao abrir (opção "Cometa ao abrir"): escala da ilha no impacto; fica em 1 no repouso.
    readonly ScaleTransform _introScale = new(1, 1);
    CometIntroWindow? _cometIntro;
    bool _introOn;
    double _introRoom;            // folga lateral da região durante o quique da batida (DIP); 0 no repouso
    static bool _cometPlayed;
    // Compensação da escala do palco nas camadas de MEDIDA FIXA (quem entra em qual: ver BuildTree). O que é
    // pintado esticado — tint, grão, a largura da faixa — acompanha o palco sozinho, e o salto de _shellScale ao
    // assentar não se vê. A camada com medida própria, não: ela era espremida durante o morph e voltava ao tamanho
    // no quadro em que o layout assenta (a pílula piscava preta). Desfazer a escala no eixo em que a camada é fixa
    // a mantém do mesmo tamanho o morph inteiro.
    readonly ScaleTransform _glassScale = new(1, 1), // foto: fixa nos dois eixos (janela 1:1 do que está atrás)
                           _frostScale = new(1, 1);  // faixa do cabeçalho e reflexo: só na altura
    readonly Image _backdrop = new() { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
    // Vidro desfocado: a captura crua (metade da resolução) vai direto para ApplyGlassBlur e não fica guardada;
    // o que fica é o bitmap já desfocado. _glassKey é o que já foi desfocado.
    byte[]? _glassStamp;
    (IslandLook look, double amount, double dpi, double width, double height)? _glassKey;
    // Faixa de vidro extra forte na linha de título (ver UpdateHeaderFrost): a mesma captura, desfocada muito mais,
    // recortada na altura do cabeçalho da página (expandida) ou da pílula inteira (recolhida).
    readonly Image _headerBlur = new() { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    readonly Grid _headerFrost = new() { IsHitTestVisible = false, ClipToBounds = true, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    /// <summary>Altura da captura guardada para a faixa do cabeçalho (só o topo, não a ilha inteira).</summary>
    const double HeaderBand = BannerCard.High + 26;
    readonly Shapes.Rectangle _tint = new(), _sheen = new() { IsHitTestVisible = false };
    readonly Shapes.Path _outline = new() { IsHitTestVisible = false, StrokeThickness = 0.8 };
    // Borda interna: mesmo contorno da externa, traço 2× e recortada pelo preenchimento → só a metade de dentro aparece,
    // dando espessura de vidro sem pintar por fora da silhueta.
    readonly Shapes.Path _innerRim = new() { IsHitTestVisible = false, StrokeThickness = 1.6 };
    // Grão: textura fixa de 96×96 repetida a 3% — quebra o banding do preto e dá sensação de material.
    internal static readonly Brush GrainBrush = MakeGrain();
    readonly Shapes.Rectangle _grain = new() { IsHitTestVisible = false, Fill = GrainBrush };
    readonly Grid _mini = new(), _exp = new();
    readonly BannerCard _banner = new();
    readonly Grid _pageHost = new();
    // Barra de seções vertical, na lateral direita (minimalista: só ícones, uma gota desliza atrás do ativo).
    const double LensW = 36, LensH = 32;
    // A barra é uma COLUNA FLUTUANTE separada do corpo: o vão (RailGap) é o que a desgruda da ilha, como na referência.
    // O raio é menor que metade da largura de propósito: canto arredondado de retângulo, não cápsula oval.
    const double RailW = 48, RailGap = 6, RailRadius = 20;
    // 18 de 24 é 3/4: as linhas dos ícones caem em pixel inteiro ou no meio dele, e 2 de traço viram 1,5 px. Em 16 com
    // traço 1,6 tudo ficava em terços de pixel, e a linha saía fraca e tremida num monitor em 100%.
    const double RailIcon = 18, RailInk = 2;
    static double RailFoot => RailW + RailGap;
    // A barra encolhe até o conteúdo: com poucos módulos, uma cápsula da altura inteira da ilha deixava um vão
    // vazio embaixo dos ícones. Com muitos módulos ela para na altura da ilha e a lista rola, como antes.
    public const double NavItemH = LensH + 4;    // botão de 32 + 2 de margem em cima e embaixo
    public const double NavFootH = LensH + 8;    // separador de 8 + engrenagem (só na barra sem nenhum módulo)
    public const double NavPadV = 20;            // margens do _navHost: 10 em cima, 10 embaixo

    /// <summary>Altura da barra de seções: os ícones, sem passar da altura da ilha. Sem módulo nenhum sobra a engrenagem.</summary>
    public static double RailHeightFor(int icons, double max)
        => Math.Min(Math.Max(0, max), NavPadV + (icons > 0 ? icons * NavItemH : NavFootH));

    /// <summary>Quanto a barra desce do topo da ilha: o que sobra da altura fica metade em cima, metade embaixo.</summary>
    public static double RailOffsetFor(int icons, double max)
        => Math.Max(0, max - RailHeightFor(icons, max)) / 2;

    // A barra não acompanha a altura que uma página pede a mais: os ícones não andam embaixo do mouse.
    double RailDip => RailHeightFor(_nav.Children.Count, BaseHeight);
    /// <summary>Topo da cápsula: centralizada na ilha enquanto é mais curta que ela; cheia, volta ao topo (posição de sempre).</summary>
    double RailTop => BodyTop + RailOffsetFor(_nav.Children.Count, BaseHeight);
    readonly Grid _railHost = new()
    {
        Width = RailW, Opacity = 0, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        IsHitTestVisible = false
    };
    readonly Grid _navHost = new();                 // coluna inteira: [lista rolável] + divisor + engrenagem
    readonly Grid _navTrack = new();                // conteúdo rolável: gota atrás dos ícones
    ScrollViewer _navScroll = null!;
    readonly StackPanel _nav = new() { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center };
    // Vidro da barra: o mesmo material da ilha num palco próprio, fora do recorte do corpo (ver _railHost). A foto é a
    // mesma do _backdrop, deslocada para casar com o que está de fato atrás da barra (ver SyncRailGlass).
    readonly Grid _railStage = new() { IsHitTestVisible = false };
    readonly Canvas _railPhoto = new();
    readonly Image _railBackdrop = new() { Stretch = Stretch.Fill };
    readonly TranslateTransform _railPhotoShift = new();
    readonly Shapes.Rectangle _railTint = new(), _railSheen = new() { VerticalAlignment = VerticalAlignment.Top },
                              _railGrain = new() { Fill = GrainBrush };
    readonly Shapes.Path _railOutline = new() { StrokeThickness = 1 }, _railInner = new() { StrokeThickness = 1.6 };
    // O fio da borda corre POR DENTRO do contorno. Centrado nele, o recorte da cápsula cortava o traço ao meio e as duas
    // suavizações se multiplicavam: a curva virava uma fileira de pontos.
    readonly RectangleGeometry _railRim = new();
    readonly RectangleGeometry _railClip = new() { RadiusX = RailRadius, RadiusY = RailRadius };
    readonly RailLight _railLight = new() { Radius = RailRadius };
    readonly StackPanel _navFoot = new() { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center };
    readonly NavDrop _drop = new() { BlobWidth = LensW, BlobHeight = LensH, Radius = 11 };
    // A barra nasce da lateral da ilha: só a largura, com o eixo na borda esquerda (a origem do grupo é o centro).
    readonly ScaleTransform _railBirth = new(1, 1) { CenterX = -RailW / 2 };
    readonly ScaleTransform _expScale = new(1, 1);
    readonly TranslateTransform _expShift = new();
    // A cápsula da barra acompanha o conteúdo aberto nas mesmas molas (fade + escala + subida).
    readonly ScaleTransform _railScale = new(1, 1);
    readonly TranslateTransform _railShift = new();
    // Geometria reaproveitada no modo Flutuante: sem alocar um StreamGeometry novo por quadro.
    RectangleGeometry? _roundClip;
    NotchPath? _notch;                       // silhueta do Clássico reaproveitada entre quadros (ver ApplyShape)
    double _layW, _layH;             // tamanho de layout da ilha (ver EnsureLayout)
    // Sombra externa: halo desenhado FORA da silhueta, numa janela própria e transparente ao mouse
    // (EnsureShadowWindow). Ele não pode morar na janela da ilha: a região que recorta a silhueta recorta o
    // desenho também, então o halo teria de entrar na região — e aquela faixa invisível em volta da pílula
    // voltava a engolir os cliques em abas e botões dos apps de baixo.
    const double ShadowBlur = 22, ShadowDepth = 5;
    const double BannerShadowBlur = 16, BannerShadowDepth = 3;   // banner é raso: halo mais curto e leve
    readonly Canvas _shadowStage = new() { IsHitTestVisible = false };
    // Halo PRÉ-RENDERIZADO (ApplyShadowBitmap): a janela em camadas só copia pixels prontos — o DropShadowEffect
    // vivo redesenhava a área inteira em software a cada tamanho novo da ilha (+22 ms por quadro na abertura).
    readonly Image _shadowImg = new() { IsHitTestVisible = false, Stretch = Stretch.None, SnapsToDevicePixels = true };
    (int w, int h, int r, int rail, int railH, int cw, int ch, int banner, int tray)? _shadowKey;   // geometria do bitmap em cache
    // Palco dos portadores do matched geometry (Etapa 4).
    readonly Canvas _carry = new() { IsHitTestVisible = false };

    // Mini (collapsed pill): horário ao centro e, nas bordas, a faixa ao vivo — mídia (capa + espectro) e/ou
    // timer em andamento (tempo pequeno à direita; o andamento é a borda laranja, ver _edge).
    internal enum Live { None, Media, Timer, Both, Download, Agenda }

    /// <summary>
    /// O que a pílula mostra. Música e timer ficam sempre à vista: um compromisso chegando só ocupa a faixa quando ela
    /// está livre (senão vira aviso, ver TellAgenda) e o download vira a linha fina embaixo.
    /// </summary>
    internal static Live PickLive(bool agenda, bool media, bool timer, bool download)
        => media && timer ? Live.Both : media ? Live.Media : timer ? Live.Timer
         : agenda ? Live.Agenda : download ? Live.Download : Live.None;
    readonly Grid _miniLive = new() { Opacity = 0, IsHitTestVisible = false };
    readonly StackPanel _liveL = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0) };
    readonly StackPanel _liveR = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
    readonly Border _mIcon = new() { VerticalAlignment = VerticalAlignment.Center };
    object? _liveArt;   // o que está no slot da mídia: a capa (referência) ou o id do ícone ("music"/"video")
    readonly EdgeTimer _edge = new();
    readonly EqBars _miniEq = new(5) { Fill = Brushes.White, BarWidth = 2.6, Gap = 2.2, Height = 15, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _tText = K.Num("", 11, K.Orange), _tExtra = K.T("", 9, K.Label);
    Live _live = Live.None;
    double _liveExtra;   // largura que a faixa ao vivo pede além de S.CollapsedWidth (ver MeasureLiveWidth)
    bool _liveReady;   // já houve uma primeira troca de faixa? (só ela "salta" sem animar)
    // Horário do computador na ilha recolhida, centralizado: fica no palco do mini, por cima da faixa ao vivo
    // (que se afasta para as bordas), e não tem a ver com a página Início (que continua com o relógio dela).
    readonly TextBlock _miniClock = K.Num("", 12.5, Brushes.White);
    const double EyeBand = K.Gap;
    // Folga dos olhos: há 4 DIP livres acima da faixa, e abaixo o centro do cabeçalho é vazio.
    readonly BlinkEyes _topEyes = new() { Overhang = 2.5, Height = K.Gap * .75, Margin = new Thickness(0, K.Gap / 4, 0, 0), VerticalAlignment = VerticalAlignment.Top };
    readonly Spring _lookX, _lookY;
    readonly MotionLoop _gazeLoop;
    readonly BlinkEyes _eyes = new() { Opacity = 0 };
    long _nextBlink = Environment.TickCount64 + Tz.Blink.IntervalSeconds * 1000L;
    double _blinkTime;
    bool _blinking;
    EyeMood _mood = EyeMood.Blink, _lastMood = EyeMood.Blink;
    double _moodSpeed = 1, _moodGaze = double.NaN;
    EyeMood? _pendingMood;             // reação que espera a pílula ficar visível e parada
    long _pendingUntil;
    bool _eyesSchedOn = true; EyesFrequency _eyesSchedFreq = EyesFrequency.Normal;
    readonly Random _rng = new();
    string _miniClockText = "";

    // Download ao vivo: linha fina no fundo da pílula (indeterminada, pois o navegador não informa o tamanho final)
    readonly Grid _dlBar = new() { Height = 3, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(24, 0, 24, 4), Opacity = 0, IsHitTestVisible = false };
    readonly Border _dlTrack = new() { CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)) };
    readonly Border _dlFill = new() { CornerRadius = new CornerRadius(1.5), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly TranslateTransform _dlShift = new();
    readonly ScaleTransform _dlScale = new(0, 1);          // barra cheia em ScaleX: animar largura de layout custava reorganizar o Grid por quadro
    bool _dlRunning, _dlFinishing;
    MotionHandle? _dlSweep;
    readonly TextBlock _aTitle = K.T("", 12.5, Brushes.White, true), _aTime = K.Num("", 12.5, K.Orange);
    readonly Border _aIcon = new() { VerticalAlignment = VerticalAlignment.Center };
    string _agendaKey = "", _agendaTold = ""; bool _agendaSoon;

    // HUD de gestos (volume / play / faixa) dentro da pílula recolhida
    readonly Grid _hud = new() { Opacity = 0, IsHitTestVisible = false, Background = new SolidColorBrush(Color.FromArgb(244, 15, 15, 17)) };
    readonly Grid _hudBar = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
    readonly TextBlock _hudLabel = K.T("", 12, Brushes.White, true);
    readonly Border _dIcon = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _dText = K.Num("", 12, Brushes.White);
    readonly SolidColorBrush _accent = new(Colors.White);
    Color _accentTarget = Colors.White;
    double _hudFrac;
    readonly Border _hudIcon = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 10, 0) };
    readonly Border _hudTrack = new() { Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center };
    readonly ScaleTransform _hudScale = new(1, 1);
    readonly Border _hudFill = new() { Height = 4, CornerRadius = new CornerRadius(2), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _hudText = K.Num("", 11.5, Brushes.White);
    readonly DispatcherTimer _hudT = new() { Interval = TimeSpan.FromMilliseconds(1100) };
    bool _swiped;
    readonly TranslateTransform _miniShift = new();

    // Motion & spring dynamics
    readonly MotionLoop _loop;
    readonly Spring _w, _h, _r, _miniO, _bannerO, _expO, _expS, _expY;

    readonly Dictionary<string, IPage> _pages = new();
    readonly HashSet<string> _failedPages = new();   // construtor lançou: não repete a tentativa nem o aviso
    readonly Dictionary<string, Button> _navBtns = new();
    readonly Dictionary<string, SolidColorBrush> _navBrush = new();
    readonly Dictionary<string, ScaleTransform> _navScale = new();
    readonly Dictionary<string, double> _navCenter = new();
    double _lastLensC = double.NaN;          // centro da gota no último quadro em que os ícones foram atualizados
    double _dir = 1;
    readonly TextBlock _badge = CreateBadge();

    static TextBlock CreateBadge()
    {
        var label = K.Num("", 9.6, K.White);
        label.FontWeight = FontWeights.Bold;
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.TextAlignment = TextAlignment.Center;
        label.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        label.LineHeight = 11;
        return label;
    }
    readonly Border _badgeBox = new()
    {
        Background = K.Red,
        BorderBrush = Brushes.Black, BorderThickness = new Thickness(1.5),
        CornerRadius = new CornerRadius(9.5),
        MinWidth = 19,
        Height = 19,
        Visibility = Visibility.Collapsed,
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, -1, 3, 0),
        IsHitTestVisible = false,
        RenderTransformOrigin = new Point(0.5, 0.5),
        RenderTransform = new ScaleTransform(1, 1),
        Padding = new Thickness(3, 0, 3, 0)
    };
    string? _pageId;
    bool _pageActive;
    // Token de transição: a fase visual é independente do estado lógico (R11).
    enum Phase { Idle, Entering, Leaving, Settled }
    Phase _phase = Phase.Settled;
    bool _settledPainted;            // o repaint do repouso já rodou para esta transição (ver Frame)

    // ---- Modo de edição dos cartões: atalho com a ilha aberta. Os cartões tremem e podem ser arrastados entre as seções ----
    bool _edit, _dragging, _dropping, _ending;
    CardHolder? _held;
    Point _downPt, _grab, _lastPtr;
    DateTime _lastMove = DateTime.MinValue;
    Dictionary<string, List<string>>? _snap;
    List<string>? _navBefore;                     // ordem da barra antes do último arraste de ícone (para o Desfazer)
    Button? _undoNav;
    Shapes.Rectangle? _ghost;
    readonly ScaleTransform _gScale = new(1, 1);
    readonly RotateTransform _gRot = new();
    readonly Spring _gx = new(0), _gy = new(0), _gs = new(1), _gr = new(0);
    MotionLoop _dragLoop = null!;
    string? _dwellId;
    readonly HashSet<string> _guestOn = new();   // seções mantidas "ligadas" só porque um cartão delas mora na seção aberta
    readonly Canvas _dragLayer = new() { IsHitTestVisible = false };
    readonly Border _editBar = new()
    {
        Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, 7, 0, 0), Background = K.Hex("#F20F0F11"), BorderBrush = K.StrokeHi, BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(17), Padding = new Thickness(16, 3, 3, 3)
    };
    readonly DispatcherTimer _dwellT = new() { Interval = TimeSpan.FromMilliseconds(420) }, _scrollT = new() { Interval = TimeSpan.FromMilliseconds(16) };

    // Um único tique lento (1 s) alimenta relógio recolhido, medidor de quadro e a checagem de tela cheia:
    // eram três DispatcherTimers acordando a UI em instantes diferentes só para ler o relógio do sistema.
    readonly DispatcherTimer _hoverT = new(), _collapseT = new(), _bannerT = new(), _tickT = new() { Interval = TimeSpan.FromSeconds(1) };
    // Varredura de tela cheia: fica ligada enquanto a ilha está acordada (2 s). O hook de foreground detecta a
    // troca de janela, mas entrar/sair de tela cheia sem trocar de janela (F11, jogo exclusivo) não dispara evento.
    readonly DispatcherTimer _fsWatch = new() { Interval = TimeSpan.FromSeconds(2) };
    // Vigia do cursor: com a janela recortada na silhueta o WM_MOUSELEAVE pode não chegar (o ponteiro segue dentro
    // do retângulo da janela), então o "o mouse saiu" é conferido no cursor de verdade. Roda enquanto a ilha está
    // aberta — recolhida, zero acordadas.
    readonly DispatcherTimer _hereT = new() { Interval = TimeSpan.FromMilliseconds(200) };
    bool _wasHovered;
    DateTime _activity = DateTime.Now;
    Point _downPos; bool _mouseDown;
    bool _moving;                 // dentro de DragMove(): quem manda na posição é o mouse, não o Place()
    bool _noExpand;

    /// <summary>
    /// Render offscreen (--shot/--matrix): a janela existe só para o WPF medir e desenhar em
    /// RenderTargetBitmap. Fica fora da tela, sem Place(), sem atalhos globais, sem halo e sem
    /// captura de tela — assim a matriz de DPI roda sem abrir nada no desktop do usuário e pode
    /// ser executada no CI. Definir ANTES de Show().
    /// </summary>
    public bool RenderOnly;

    static AppSettings S => Settings.Current;

    /// <summary>Balão de alerta: largura mínima e a altura que o aviso pede (é o conteúdo, não o canvas).</summary>
    static double BannerWidth => Math.Max(S.CollapsedWidth + 180, 420);
    double BannerHeight => _banner.Tall;
    bool Floating => S.Style == IslandStyle.Floating;
    double Ear => Floating ? 0 : 11;
    double MiniEar => Floating ? 0 : Math.Min(11, S.CollapsedHeight * 0.3);

    // Inscrições em eventos de vida longa (SystemEvents, Settings, Hub, serviços): guardadas em campos
    // para poderem ser removidas no OnClosed. Com lambda inline não havia como desinscrever, então os
    // eventos estáticos seguravam a janela fechada e cada nova ilha acumulava tratadores.
    Microsoft.Win32.PowerModeChangedEventHandler _onPower;
    Microsoft.Win32.SessionSwitchEventHandler _onSession;
    EventHandler _onDisplay;
    Action _onEco, _onPreview, _onCometPreview, _onRefresh;
    System.Collections.Specialized.NotifyCollectionChangedEventHandler _onInbox;

    public IslandWindow()
    {
        Instance = this;
        Title = "TzOrbity";
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = false;
        Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true; ShowActivated = false;
        UseLayoutRounding = true; SnapsToDevicePixels = true;

        _loop = new MotionLoop(Frame);
        // As molas nascem no tamanho da pílula: é o tamanho que o Place do primeiro Loaded mede (antes ele caía no
        // valor provisório de 200x34 e encaixava a ilha como se fosse 50 px mais larga).
        _w = _loop.Add(new Spring(S.CollapsedWidth)); _h = _loop.Add(new Spring(S.CollapsedHeight));
        _r = _loop.Add(new Spring(HitRegion.CollapsedRadius(S.Style == IslandStyle.Floating, S.CollapsedHeight)));
        _miniO = _loop.Add(new Spring(1)); _bannerO = _loop.Add(new Spring(0)); _expO = _loop.Add(new Spring(0));
        _expS = _loop.Add(new Spring(Tz.Dist.RevealScale).Tune(0.0001)); _expY = _loop.Add(new Spring(14));
        _gazeLoop = new MotionLoop(() => { if (!_blinking) PaintTopEyes(); });
        _lookX = _gazeLoop.Add(new Spring(0));
        _lookY = _gazeLoop.Add(new Spring(0));

        // Arrastar cartões: o cartão fantasma segue o ponteiro numa mola rápida (com leve atraso) e se inclina com a velocidade.
        _dragLoop = new MotionLoop(DragFrame);
        _dragLoop.Add(_gx); _dragLoop.Add(_gy); _dragLoop.Add(_gs); _dragLoop.Add(_gr);
        _gr.Stiffness = 240; _gr.Damping = 17;

        BuildTree();
        ApplySettings();
        BuildNav();
        CardCatalog.EnsurePage = id => GetPage(id);
        CardCatalog.PickUp += OnCardPick;
        _dwellT.Tick += (_, _) => OnDwell();
        _scrollT.Tick += (_, _) => OnAutoScroll();
        SourceInitialized += OnSourceInit;
        Loaded += (_, _) =>
        {
            if (!RenderOnly) Place();
            SetState(St.Collapsed, true);
            RefreshMini();
            ObserveEyeEvents();
            // A primeira página era construída DENTRO do morph de abrir (GetPage no SetState): a árvore inteira dos
            // cartões da Início nascia no primeiro clique. Aqui ela nasce ociosa, com a ilha parada, e a abertura
            // encontra a página pronta. Só a primeira: as outras entram na troca de aba, onde o custo não aparece.
            if (!RenderOnly)
                Dispatcher.InvokeAsync(() =>
                {
                    if (_pageId == null && _navBtns.Keys.FirstOrDefault() is { } first) GetPage(first);
                }, DispatcherPriority.ApplicationIdle);
            // A pílula recolhida também é vidro: sem uma captura própria ela nascia sem fundo (só tint).
            if (!RenderOnly) _ = Dispatcher.InvokeAsync(CaptureBackdrop, DispatcherPriority.Background);
            StartCometIntro();
        };
        // Energia: janela oculta, máquina dormindo ou sessão bloqueada = nenhum quadro de animação.
        // Sombra: o halo mora numa janela topmost separada, então esconder a ilha (tela cheia) não a escondia —
        // ele continuava pairando sobre o jogo/vídeo. Aqui a janela do halo é sincronizada na mesma hora.
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) { StopBlink(); ResetGaze(); StopCometIntro(); FinishBond(); }
            SyncMotionPause();
            SyncGlassTimer();
            SyncMiniActivity();
            SyncShadowWindow(IsVisible);   // some junto com a ilha; volta alinhado na hora
            if (IsVisible) GlassBehindChanged();      // escondida, a ilha não viu o que mudou atrás dela
        };
        Microsoft.Win32.PowerModeChangedEventHandler onPower =
            (_, e) => Dispatcher.InvokeAsync(() => SetAsleep(e.Mode == Microsoft.Win32.PowerModes.Suspend));
        Microsoft.Win32.SessionSwitchEventHandler onSession = (_, e) => Dispatcher.InvokeAsync(() => SetAsleep(
            e.Reason is Microsoft.Win32.SessionSwitchReason.SessionLock
                or Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect
                or Microsoft.Win32.SessionSwitchReason.RemoteDisconnect));
        _onPower = onPower; _onSession = onSession;
        Microsoft.Win32.SystemEvents.PowerModeChanged += onPower;
        Microsoft.Win32.SystemEvents.SessionSwitch += onSession;
        // Teclado: Esc fecha, Ctrl+K abre a paleta, Tab/setas trocam de página na barra lateral.
        PreviewKeyDown += (_, e) => OnWindowKey(e);
        Action onEco = () => Dispatcher.InvokeAsync(ApplyEco); _onEco = onEco; Eco.Changed += onEco;
        Game.Changed += OnGameChanged;
        Settings.ChangedKind += OnSettingsChanged;
        Action onPreview = () => Dispatcher.InvokeAsync(PreviewAnim, DispatcherPriority.Background);
        _onPreview = onPreview; Settings.PreviewAnimation += onPreview;
        Action onCometPreview = () => Dispatcher.InvokeAsync(PreviewCometIntro, DispatcherPriority.Background);
        _onCometPreview = onCometPreview; Settings.PreviewComet += onCometPreview;
        Hub.Banner += ShowBanner;
        WatchReply();
        BuildOrb();
        System.Collections.Specialized.NotifyCollectionChangedEventHandler onInbox = (_, _) => UpdateBadge();
        _onInbox = onInbox; Hub.Inbox.CollectionChanged += onInbox;
        Svc.Media.Changed += RefreshMini; Svc.Focus.Tick += RefreshMini;   // as únicas entradas do UpdateLive
        Svc.Focus.Finished += OnFocusFinished; Svc.Tasks.Completed += OnTaskCompleted;   // reações dos olhos
        EventHandler onDisplay = (_, _) => Dispatcher.InvokeAsync(Place); _onDisplay = onDisplay;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += onDisplay;

        _hoverT.Tick += (_, _) => { _hoverT.Stop(); if (S.ExpandOnHover && CursorOnIsland()) Expand(); };
        _hereT.Tick += (_, _) => WatchCursor();
        _collapseT.Tick += OnCollapseTick;
        // O balão não pode viver até o clique. O tique era único e desistia quando o cursor estava sobre a ilha —
        // e é exatamente isso que acontece ao acompanhar um download: o balão nasce embaixo do ponteiro e ficava
        // para sempre. Agora ele tenta de novo e tem teto.
        _bannerT.Tick += (_, _) =>
        {
            _bannerT.Stop();
            if (_st != St.Banner) return;
            if (ReplyBusy) return;
            bool room = DateTime.Now < _bannerHoldUntil;
            if (room && CursorOnIsland()) { HoldBanner(); return; }
            if (room && _bannerHeld)
            {
                // O mouse saiu: o que faltava do aviso ou um instante para terminar de ler, o que for maior.
                _bannerHeld = false;
                double rest = Math.Max(Tz.Banner.Linger, (_bannerEnd - DateTime.Now).TotalSeconds);
                _bannerT.Interval = TimeSpan.FromSeconds(rest);
                _bannerT.Start();
                if (LiveBanner) _banner.Countdown(rest);
                return;
            }
            if (OrbOn) { ShowOrb(); return; }       // o Orb estava em cena antes deste aviso
            CloseBanner();
        };
        _previewT.Tick += (_, _) => { _previewT.Stop(); if (_st == St.Expanded && !CursorOnIsland()) Collapse(); };
        // Vidro ao vivo: aberta, a foto é refeita a cada 500 ms (teto de frequência). Antes ela era só a foto do
        // instante em que a ilha abriu: janela mexida atrás dela deixava o desfoque velho, um "adesivo".
        _glassLive.Tick += (_, _) =>
        {
            if (_st != St.Expanded || !IsVisible) { _glassLive.Stop(); return; }
            if (_phase != Phase.Settled) return;
            CaptureBackdrop();   // já se recusa a rodar em paralelo e a repetir sem vidro
        };
        _glassBehind.Tick += (_, _) => { _glassBehind.Stop(); CaptureBackdrop(); };
        _hudT.Tick += (_, _) => { _hudT.Stop(); FadeHud(false); };
        Action onRefresh = () => Dispatcher.InvokeAsync(RefreshMini); _onRefresh = onRefresh;
        Svc.Downloads.Changed += onRefresh; Svc.Calendar.Changed += onRefresh; Hub.HeldChanged += onRefresh;
        Svc.Media.Changed += ApplyAccent;
        K.Accent.Changed += OnEyeAccent;
        Svc.Media.Changed += OnEyeSignal;
        Svc.Battery.Changed += OnEyeSignal;
        Svc.Downloads.Changed += OnEyeSignal;
        _tickT.Tick += (_, _) => OnSlowTick();
        _fsWatch.Tick += (_, _) => CheckFullscreen();
        ScheduleTick();
    }

    /// <summary>Ruído cinza neutro gerado uma vez: repetido bem pequeno, vira o grão sutil dos materiais escuros.</summary>
    static Brush MakeGrain()
    {
        const int n = 96;
        var px = new byte[n * n * 4];
        var rnd = new Random(7);
        for (int i = 0; i < px.Length; i += 4)
        {
            byte v = (byte)rnd.Next(256);
            px[i] = v; px[i + 1] = v; px[i + 2] = v; px[i + 3] = 255;
        }
        var bmp = new WriteableBitmap(n, n, 96, 96, PixelFormats.Pbgra32, null);
        bmp.WritePixels(new Int32Rect(0, 0, n, n), px, n * 4, 0);
        bmp.Freeze();
        var brush = new ImageBrush(bmp)
        {
            TileMode = TileMode.Tile, Viewport = new Rect(0, 0, n, n), ViewportUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None, Opacity = 0.03
        };
        brush.Freeze();
        return brush;
    }

    // ---------------- UI construction ----------------
    void BuildTree()
    {
        // AdornerDecorator: sem ele o WPF não desenha NENHUM FocusVisualStyle — o anel de foco lime que todo
        // controle do app declara (FK.Focusable) nunca aparecia para quem navega por teclado.
        Content = new AdornerDecorator { Child = _root };
        // O halo da sombra é o conteúdo da janela dele (fora do clipe da ilha): ver EnsureShadowWindow.
        _shadowStage.Children.Add(_shadowImg);
        _root.RenderTransform = _hopShift;
        _root.Children.Add(_island);
        _island.HorizontalAlignment = HorizontalAlignment.Center;
        _island.VerticalAlignment = VerticalAlignment.Top;
        _island.AllowDrop = true;
        // Camada de adorners PRÓPRIA dentro da ilha. Sem ela, todo adorner do app (o degradê de fim de rolagem das
        // páginas, o anel de foco) era desenhado na camada do AdornerDecorator da janela — que não é recortada pela
        // silhueta nem acompanha o morph. Era isso a faixa preta que sobrava embaixo da ilha ao recolher e ao
        // expandir: o degradê pintado no pé da página aberta continuava lá, no tamanho da página aberta, por cima do
        // papel de parede enquanto a ilha já tinha encolhido. Aqui o adorner é filho da ilha: o recorte e a escala do
        // morph valem para ele como valem para qualquer conteúdo.
        _island.Child = new AdornerDecorator { Child = _layers };
        _island.Background = null;
        _island.RenderTransformOrigin = new Point(0.5, 0);
        _island.RenderTransform = _introScale;

        // O vidro já chega desfocado da captura (ApplyGlassBlur): sem BlurEffect pendurado no Image.
        _headerFrost.Children.Add(_headerBlur);
        // As camadas de medida fixa dentro do palco, e com que compensação cada uma (ver _glassScale/_frostScale).
        // Origem no centro-topo: crescem/encolhem no lugar, alinhadas ao centro da ilha. A faixa do cabeçalho entra
        // junto com o vidro para manter a altura dela final desde o começo do recolhimento — espremida a 20%, ela
        // só esticava quando o layout assentava: esse estirão era a piscada.
        foreach (var (layer, comp) in new (FrameworkElement, ScaleTransform)[]
                 { (_backdrop, _glassScale), (_headerFrost, _frostScale), (_sheen, _frostScale) })
        {
            layer.RenderTransformOrigin = new Point(0.5, 0);
            layer.RenderTransform = comp;
        }
        _shell.Children.Add(_backdrop);
        _shell.Children.Add(_headerFrost);   // entre a captura e o tint: o cabeçalho fica mais desfocado, com o mesmo tom
        _shell.Children.Add(_tint);
        _shell.Children.Add(_sheen);
        _shell.Children.Add(_grain);
        _shell.RenderTransformOrigin = new Point(0.5, 0);   // encolhe/estica a partir do centro do topo
        _shell.RenderTransform = _shellScale;
        _layers.Children.Add(_shell);
        _layers.Children.Add(_mini);
        _layers.Children.Add(_banner.Back);
        _layers.Children.Add(_banner);
        _layers.Children.Add(_exp);
        _layers.Children.Add(_carry);
        _layers.Children.Add(_flyingCover);
        _layers.Children.Add(_outline);
        _layers.Children.Add(_innerRim);
        _layers.Children.Add(_banner.Front);
        _layers.Children.Add(_glow.Rim);
        _layers.Children.Add(_edge);          // por cima da borda de vidro e do HUD: o tempo continua à vista
        _edge.Source = EdgeValue;
        _innerRim.Stroke = InnerRimBrush;
        _innerRim.StrokeThickness = 1.6;
        _innerRim.Visibility = Visibility.Collapsed;
        // Medidor interno (Etapa 0): Ctrl+Shift+M alterna tempo de quadro / consumidores ativos.
        _statsBox.Child = _statsText;
        _layers.Children.Add(_statsBox);

        // Mini: horário centralizado (e a faixa ao vivo, quando há atividade)
        _mini.HorizontalAlignment = HorizontalAlignment.Center; _mini.VerticalAlignment = VerticalAlignment.Top;
        // Compensa a linha de base dos algarismos.
        _tText.Margin = new Thickness(0, .4, 0, -.4);       // centro dos números na linha do relógio
        _tText.VerticalAlignment = VerticalAlignment.Center; _tExtra.VerticalAlignment = VerticalAlignment.Center; _tExtra.Margin = new Thickness(4, 1, 0, 0); _tExtra.Visibility = Visibility.Collapsed;
        // O horário segue a tipografia do app (Inter SemiBold, algarismos tabulares), não a fonte padrão do Windows.
        _miniClock.HorizontalAlignment = HorizontalAlignment.Center; _miniClock.VerticalAlignment = VerticalAlignment.Center;
        _miniClock.IsHitTestVisible = false; _miniClock.Margin = new Thickness(0, -0.5, 0, 0);
        // Texto nítido: a janela NÃO usa AllowsTransparency (a silhueta é recortada por SetWindowRgn), então o Windows
        // pode usar ClearType de verdade. O modo Ideal mantém as formas exatas das letras (o Display encaixa cada letra
        // na grade de pixels e deixa a Manrope "torta"); ClearType + Hinting Fixed reduzem a suavidade cinza.
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
        TextOptions.SetTextHintingMode(this, TextHintingMode.Fixed);
        _miniLive.Children.Add(_liveL); _miniLive.Children.Add(_liveR);
        _mini.Children.Add(_miniLive);
        // Fica no palco do mini (irmão da faixa), e não dentro dela: assim o horário é centralizado na pílula
        // e nunca herda a opacidade/visibilidade animada de outro elemento.
        _mini.Children.Add(_miniClock);
        _mini.Children.Add(_eyes);
        _mini.RenderTransform = _miniShift;
        // barra de download
        var dlTf = new TransformGroup();
        dlTf.Children.Add(_dlScale); dlTf.Children.Add(_dlShift);
        _dlFill.RenderTransform = dlTf;
        _dlBar.Children.Add(_dlTrack); _dlBar.Children.Add(_dlFill);
        K.RoundClip(_dlBar, 1.5);
        _mini.Children.Add(_dlBar);
        // agenda recolhida (usa _liveL / _liveR via LayoutLive)
        _aTitle.VerticalAlignment = VerticalAlignment.Center; _aTitle.Margin = new Thickness(LiveTitleGap, 0, 0, 0);
        // O título da agenda vai inteiro; se não couber no teto da pílula, termina em reticências (ver MeasureLiveWidth).
        _aTitle.TextTrimming = TextTrimming.CharacterEllipsis;
        _aTime.VerticalAlignment = VerticalAlignment.Center;
        // HUD
        _hud.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _hud.ColumnDefinitions.Add(new ColumnDefinition { Width = K.GL("*") });
        _hud.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _hud.Children.Add(_hudIcon);
        _hudFill.RenderTransformOrigin = new Point(0, .5); _hudFill.RenderTransform = _hudScale;
        _hudBar.Children.Add(_hudTrack); _hudBar.Children.Add(_hudFill);
        _hudLabel.VerticalAlignment = VerticalAlignment.Center; _hudLabel.Visibility = Visibility.Collapsed; _hudLabel.TextTrimming = TextTrimming.CharacterEllipsis;
        _hudBar.Children.Add(_hudLabel);
        _hudBar.SizeChanged += (_, _) => UpdateHudFill(true);
        _hud.Children.Add(_hudBar.At(col: 1));
        _hudText.Margin = new Thickness(0, 0, 18, 0);
        _hud.Children.Add(_hudText.At(col: 2).Vc());
        _miniEq.Fill = _accent;
        _mini.Children.Add(_hud);

        _banner.HorizontalAlignment = HorizontalAlignment.Center; _banner.VerticalAlignment = VerticalAlignment.Top;

        // Expanded: [page host] + [barra de seções vertical à direita]
        _exp.HorizontalAlignment = HorizontalAlignment.Center; _exp.VerticalAlignment = VerticalAlignment.Top; _exp.Opacity = 0;
        _exp.RenderTransformOrigin = new Point(0.5, 0);
        _exp.RenderTransform = new TransformGroup { Children = { _expScale, _expShift } };
        _railHost.RenderTransformOrigin = new Point(0.5, 0);
        _railHost.RenderTransform = new TransformGroup { Children = { _railBirth, _railScale, _railShift } };
        _exp.ColumnDefinitions.Add(new ColumnDefinition { Width = K.GL("*") });
        _exp.Children.Add(_pageHost);
        _exp.Children.Add(_topEyes);
        _exp.PreviewMouseMove += (_, e) => FollowPointer(e.GetPosition(_exp));

        _navTrack.Children.Add(_drop);       // a gota fica atrás dos ícones
        _navTrack.Children.Add(_nav);
        _drop.Moved += OnDropMoved;
        _railLight.Span = RailSpan;
        // Sem as beiradas de SoftScroll: a barra só tem ícones e já tem o próprio esmaecimento (UpdateNavFade).
        // Um ícone por clique da roda: no passo das páginas, um clique pulava seis seções.
        _navScroll = K.Scroll(_navTrack, edgeFade: false, step: NavItemH);
        InitNavHover();
        _navScroll.SizeChanged += (_, _) => { UpdateNavFade(); _railLight.InvalidateVisual(); };
        _navScroll.ScrollChanged += (_, _) => { UpdateNavFade(); _railLight.InvalidateVisual(); };
        _navHost.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        _navHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _navHost.Width = LensW + 4;
        _navHost.HorizontalAlignment = HorizontalAlignment.Center;
        _navHost.Children.Add(_navScroll);
        _navHost.Children.Add(_navFoot.At(row: 1));
        // A cápsula da barra é IRMÃ da ilha, não coluna dela: só assim existe um vão de verdade entre as duas e o
        // vidro da barra não é recortado pela silhueta do corpo. Ela entra depois da ilha na raiz para ficar por cima.
        _railBackdrop.RenderTransform = _railPhotoShift;
        _railPhoto.Children.Add(_railBackdrop);
        _railOutline.Data = _railInner.Data = _railRim;
        // O granulado do vidro serve para o degradê não formar faixas numa área grande. Nesta coluna estreita lia como
        // pixel solto: fica só o bastante para a cor não formar degraus.
        _railGrain.Opacity = 0.3;
        _railInner.Stroke = InnerRimBrush;
        foreach (var layer in new UIElement[] { _railPhoto, _railTint, _railSheen, _railGrain, _railOutline, _railInner })
            _railStage.Children.Add(layer);
        _railStage.Clip = _railClip;          // como na ilha: só a metade de dentro dos traços aparece
        _railHost.Children.Add(_railStage);
        _railHost.Children.Add(_railLight);
        _railHost.Children.Add(_navHost);
        _root.Children.Add(_railHost);
        InitTray();

        // A barra usa a mesma lista arrastável de Configurações > Módulos: um gesto só no app inteiro. Os ícones só
        // são arrastáveis no modo de edição (o cartão arrastado também mora lá), então um clique continua trocando
        // de página. Sem `refresh`: a barra se remonta no `Settings.Apply` do próprio `Commit`.
        DragList.Attach(_nav, NavDrag, true, MarkNav, null, before =>
        {
            _navBefore = before;
            if (_undoNav != null) _undoNav.Visibility = Visibility.Visible;
        });

        // Barra do modo de edição (aparece no topo, com mola) e camada transparente onde o cartão arrastado flutua
        var barRow = new StackPanel { Orientation = Orientation.Horizontal };
        barRow.Children.Add(K.T("Arraste os cartões e os ícones da barra para reorganizar", 11, K.Dim).Vc());
        _undoNav = K.TextBtn("Desfazer", UndoNav, false, 11);
        _undoNav.Padding = new Thickness(10, 5, 10, 5); _undoNav.Margin = new Thickness(12, 0, 0, 0);
        _undoNav.Visibility = Visibility.Collapsed;
        barRow.Children.Add(_undoNav);
        var done = K.TextBtn("Concluído", () => ExitEdit(), true, 11.5);
        done.Padding = new Thickness(13, 5, 13, 5); done.Margin = new Thickness(14, 0, 0, 0);
        barRow.Children.Add(done);
        _editBar.Child = barRow;
        _exp.Children.Add(_editBar);

        _dragLayer.MouseMove += OnDragMove;
        _dragLayer.MouseLeftButtonUp += (_, e) => { e.Handled = true; EndDrag(false); };
        _dragLayer.LostMouseCapture += (_, _) => { if (_held != null && !_ending) EndDrag(true); };
        _exp.Children.Add(_dragLayer);
        _exp.Children.Add(_palette.At(colSpan: 2));
        // Interaction events
        _island.MouseEnter += (_, _) => { if (_st == St.Banner && DateTime.Now < _bannerHoldUntil) HoldBanner(); _collapseT.Stop(); PeekCurious(); if (_st == St.Collapsed && S.ExpandOnHover && !_noExpand) { _hoverT.Interval = TimeSpan.FromMilliseconds(S.HoverDelayMs); _hoverT.Start(); } };
        _island.MouseWheel += OnIslandWheel;
        _island.MouseDown += OnIslandMiddle;
        _island.MouseLeave += (_, _) => { _hoverT.Stop(); if (_st == St.Expanded) ArmCollapse(); };
        // No canvas inteiro, não só no corpo: mexer o mouse na barra lateral também é uso (antes a barra não
        // renovava a atividade e a ilha recolhia por inatividade com o ponteiro em cima dela).
        _root.PreviewMouseMove += (_, e) => _activity = DateTime.Now;
        _island.PreviewMouseDown += OnPreviewDown;
        _island.MouseLeftButtonDown += (_, e) => { _mouseDown = true; _swiped = false; _downPos = e.GetPosition(this); };
        _island.MouseMove += OnIslandMove;
        _island.MouseLeftButtonUp += OnIslandUp;
        ProductivityPage? ShortcutPage() => _st == St.Expanded && CurrentPage() is ProductivityPage { TakesFiles: true } page ? page : null;
        bool AcceptFiles(DragEventArgs e) => !_noExpand && (S.IsOn("clipboard") || ShortcutPage() != null)
            && e.Data.GetDataPresent(DataFormats.FileDrop) && (e.AllowedEffects & DragDropEffects.Copy) != 0;
        void CheckDrop(object sender, DragEventArgs e)
        {
            e.Effects = AcceptFiles(e) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }
        _island.DragEnter += (sender, e) =>
        {
            CheckDrop(sender, e);
            if (e.Effects == DragDropEffects.None) return;
            _collapseT.Stop();
            if (ShortcutPage() != null) return;
            Expand();
            // Com o widget Arquivos à vista, o arquivo cai ali mesmo, sem trocar de tela.
            if (CurrentPage() is not HomePage { ShowsFiles: true }) ShowPage("files");
        };
        _island.DragOver += CheckDrop;
        _island.DragLeave += (_, _) => ArmCollapse();
        _island.Drop += (sender, e) =>
        {
            CheckDrop(sender, e);
            if (e.Effects != DragDropEffects.Copy || e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
            if (ShortcutPage() is { } shortcuts) shortcuts.Take(paths);
            else foreach (var p in paths) Svc.Files.Add(p);
        };

        var menu = new ContextMenu();
        var mCfg = new MenuItem { Header = "Configurações…" }; mCfg.Click += (_, _) => OpenSettings();
        var mTog = new MenuItem { Header = "Expandir / recolher" }; mTog.Click += (_, _) => { if (_st == St.Expanded) Collapse(); else Expand(); };
        var mPin = new MenuItem { Header = "Ilha fixa", IsCheckable = true, IsChecked = S.PinIsland };
        mPin.Click += (_, _) => { S.PinIsland = mPin.IsChecked; Settings.Apply(SettingsChange.Behavior); };
        var mHome = new MenuItem { Header = "Editar widgets do Início" }; mHome.Click += (_, _) => EditHome();
        _island.ContextMenuOpening += (_, _) =>
        {
            mPin.IsChecked = S.PinIsland;   // o alfinete e as Configurações mudam a mesma opção
            mHome.Visibility = S.IsOn("home") ? Visibility.Visible : Visibility.Collapsed;
        };
        var mEdit = new MenuItem { Header = "Editar cartões" }; mEdit.Click += (_, _) => { Expand(); EnterEdit(); };
        var mExit = new MenuItem { Header = "Sair do TzOrbity" }; mExit.Click += (_, _) => Application.Current.Shutdown();
        menu.Items.Add(mTog); menu.Items.Add(mPin); menu.Items.Add(mHome); menu.Items.Add(mEdit); menu.Items.Add(mCfg); menu.Items.Add(new Separator()); menu.Items.Add(mExit);
        _island.ContextMenu = menu;

        // Futuristic Apple gradient border glow
        _outline.Stroke = new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(48, 255, 255, 255), 0),
                new GradientStop(Color.FromArgb(10, 255, 255, 255), 0.55),
                new GradientStop(Color.FromArgb(26, 255, 255, 255), 1)
            }, 90);
        _outline.StrokeThickness = 0.8;
        _badgeBox.Child = _badge;
        // Agenda dos olhos nasce do ajuste salvo (desligado = 24 h; rara/frequente = intervalo próprio).
        _eyesSchedOn = S.EyesEnabled; _eyesSchedFreq = S.EyesFrequency;
        NextBlinkAt();
    }

    // ---------------- Window / Placement ----------------
    void OnSourceInit(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        int ex = Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE);
        Native.SetWindowLong(_hwnd, Native.GWL_EXSTYLE, ex | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);

        _src = HwndSource.FromHwnd(_hwnd);
        if (_src?.CompositionTarget != null) _src.CompositionTarget.BackgroundColor = Colors.Transparent;
        var m = new Native.MARGINS { L = -1, R = -1, T = -1, B = -1 };
        Native.DwmExtendFrameIntoClientArea(_hwnd, ref m);
        SuppressFrame();
        _src?.AddHook(WndProc);
        // Render offscreen: nada de atalho global, bandeja de clipboard ou halo — o armazenamento de render
        // não pode roubar Ctrl+Alt+Home do usuário nem abrir uma segunda janela por caso da matriz.
        if (RenderOnly) return;
        RegisterHotkeys();
        HookForeground();
        if (S.Fullscreen != FullscreenMode.Keep || S.GameMode || S.Look != IslandLook.SolidBlack && S.BlurAmount > 0) _fsWatch.Start();
        if (!Settings.Ephemeral)
            try { Native.AddClipboardFormatListener(_hwnd); } catch (Exception clipErr) { Log.Write(clipErr); }
        EnsureShadowWindow();
    }

    /// <summary>
    /// O halo da sombra vive numa janela própria, inteiramente transparente ao mouse (WS_EX_TRANSPARENT).
    /// Antes ele era desenhado na janela da ilha e, para o DWM não cortar o degradê, a região de cliques tinha de
    /// incluí-lo: eram ~24 px invisíveis em volta da pílula onde o clique não chegava nem na ilha nem no app de baixo.
    /// </summary>
    void EnsureShadowWindow()
    {
        if (_shadowWin != null) return;
        var w = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true,
            Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false, Focusable = false,
            IsHitTestVisible = false, Topmost = true, Content = _shadowStage
        };
        w.SourceInitialized += (_, _) => { _shadowHwnd = new WindowInteropHelper(w).Handle; ClickThrough(_shadowHwnd); };
        _shadowWin = w;
    }

    /// <summary>Janela só de desenho: nenhum pixel dela pertence ao mouse.</summary>
    static void ClickThrough(IntPtr h)
    {
        if (h == IntPtr.Zero) return;
        int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
        Native.SetWindowLong(h, Native.GWL_EXSTYLE, ex | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
    }

    /// <summary>
    /// Alinha o halo à janela da ilha e o mantém logo ABAIXO dela na ordem Z (a ilha cobre o próprio halo).
    /// Sem halo (Clássico, ajuste desligado, ilha oculta ou pílula recolhida) a janela some: nada invisível fica
    /// sobre os apps.
    /// </summary>
    void SyncShadowWindow(bool force = false)
    {
        if (_shadowWin == null) return;
        // Arrasto e morph escondem o halo: no arrasto quem move a janela é o loop do Windows e ele ficaria parado
        // no lugar antigo; no morph a janela muda de tamanho a cada quadro e a janela em camadas redesenha o halo
        // inteiro em software (+22 ms por quadro, medido no --bench). Ele volta quando a forma assenta.
        if (_moving || _hopping || !(_w.Settled && _h.Settled && _r.Settled)) { HideShadow(); return; }
        // A pílula recolhida não projeta halo: ele sobe pela margem do topo (10 px) e, sobre um fundo claro, lia
        // como uma segunda forma escura atrás da pílula. O halo continua no painel aberto e no banner, onde é ele
        // que descola o cartão do fundo.
        // Com a aura do Orb em volta, a sombra só a escureceria.
        if (!(Floating && S.WindowShadow && IsVisible && _st != St.Collapsed) || _glow.Lit) { HideShadow(); return; }
        ApplyShadowBitmap();                     // cache: só desenha quando a geometria muda
        if (!_shadowWin.IsVisible)
        {
            // De volta depois de escondido: fade curto em vez de estalar na tela. A animação começa ANTES do Show:
            // mostrar com Opacity 1 e só depois animar de 0 apresentava um quadro de halo cheio, um de halo ausente e
            // só então o fade — era a piscada ao recolher (medida no sonda --flap: dois saltos de 6,4 no assentar).
            // Começa invisível; o fade sai do motor de molas (sem storyboard). Jump zera também a velocidade
            // de um fade anterior que ainda estivesse assentando.
            MotionEngine.Jump(_shadowWin, UIElement.OpacityProperty, S.Animate ? 0 : 1);
            if (S.Animate) MotionEngine.To(_shadowWin, UIElement.OpacityProperty, 1, Tz.Springs.Fade);
            AlignShadow();
            _shadowWin.Show();
            if (_shadowHwnd == IntPtr.Zero) _shadowHwnd = new WindowInteropHelper(_shadowWin).Handle;
            ClickThrough(_shadowHwnd);
            force = true;
        }
        IntPtr sh = _shadowHwnd;
        if (sh == IntPtr.Zero || _hwnd == IntPtr.Zero || !Native.GetWindowRect(_hwnd, out var rc)) return;
        bool same = !force && Native.GetWindowRect(sh, out var sr)
                    && sr.Left == rc.Left && sr.Top == rc.Top && sr.Right == rc.Right && sr.Bottom == rc.Bottom;
        if (!same)
        {
            AlignShadow();
            // Pixels do sistema (imune a DPI) e `_hwnd` como vizinho: fica exatamente embaixo da ilha, que segue em cima.
            Native.SetWindowPos(sh, _hwnd, rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top, Native.SWP_NOACTIVATE);
        }
    }

    /// <summary>Some com o halo: quem chama decide quando ele pode voltar.</summary>
    void HideShadow()
    {
        if (_shadowWin is { IsVisible: true } w) w.Hide();
    }

    /// <summary>
    /// Mesma caixa da janela da ilha para a janela do halo. Em DIPs porque o WPF mantém largura/altura próprias e
    /// reaplicaria o layout dele depois de um reposicionamento feito só no HWND (a sombra ficava na posição errada).
    /// </summary>
    void AlignShadow()
    {
        if (_shadowWin == null) return;
        _shadowWin.Width = Width; _shadowWin.Height = Height;
        _shadowWin.Left = Left; _shadowWin.Top = Top;
    }

    /// <summary>Sem moldura e sem arredondamento do Windows: a silhueta é desenhada pelo app.</summary>
    void SuppressFrame()
    {
        if (_hwnd == IntPtr.Zero) return;
        int none = unchecked((int)0xFFFFFFFE), noRound = 1;
        Native.DwmSetWindowAttribute(_hwnd, 34, ref none, 4);      // DWMWA_BORDER_COLOR = nenhuma borda
        Native.DwmSetWindowAttribute(_hwnd, 33, ref noRound, 4);   // DWMWA_WINDOW_CORNER_PREFERENCE = sem arredondar
    }

    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY)
        {
            handled = true;
            if (w.ToInt32() == 1) ToggleHomeEdit();
            else if (w.ToInt32() == 2) Svc.Orb.Talk();     // responde no balão: não abre a ilha nem tira o foco do que está na frente
            else if (w.ToInt32() == 3) ToggleStats();
            else if (w.ToInt32() == 4) TogglePalette();
            else if (w.ToInt32() == 5) Recenter();
            else if (w.ToInt32() == 6) QuickCapture();
        }
        else if (msg == Native.WM_CLIPBOARDUPDATE) Svc.Clipboard.OnSystemUpdate();
        else if (msg == Native.WM_NCHITTEST)
        {
            // O halo (e o espaço morto da janela) não é área da ilha: o clique precisa atravessar.
            // Com a região no formato da silhueta, isto só serve para os cantos do halo e para o quadro em que a
            // região ainda não foi reaplicada; o teste segue a forma redonda, não a caixa.
            try
            {
                long lp = l.ToInt64();
                int sx = (short)(lp & 0xFFFF), sy = (short)((lp >> 16) & 0xFFFF);
                var p = PointFromScreen(new Point(sx, sy));
                double iw = Math.Max(1, _w.Value), ih = Math.Max(1, _h.Value), il = BodyLeft(iw), it = _island.Margin.Top;
                double rb = Math.Clamp(_r.Value, 0, Math.Min(iw, ih) / 2);
                double ear = Detached ? HitRegion.Ear(ih) : 0;
                bool inside = Floating || Detached
                    ? InsideSilhouette(p.X - il - ear, p.Y - it, iw - 2 * ear, ih, rb)
                    : InsideNotch(p.X - il, p.Y - it, iw, ih, Math.Min(11, Math.Max(0, ih * 0.3)), rb);
                if (!inside) inside = OnRail(p) || OnTray(p);      // a cápsula e o painel dos widgets são área da ilha também
                if (!inside)
                {
                    handled = true;
                    return new IntPtr(Native.HTTRANSPARENT);
                }
            }
            catch { }
        }
        return IntPtr.Zero;
    }

    /// <summary>Ponto (em coordenadas da ilha) dentro da silhueta? Cantos redondos ficam de fora, como na tela.</summary>
    static bool InsideSilhouette(double x, double y, double w, double h, double r)
    {
        if (x < 0 || y < 0 || x > w || y > h) return false;
        r = Math.Clamp(r, 0, Math.Min(w, h) / 2);
        if (r <= 0) return true;
        double cx = x < r ? r : x > w - r ? w - r : x;      // centro do canto mais próximo
        double cy = y < r ? r : y > h - r ? h - r : y;
        double dx = x - cx, dy = y - cy;
        return dx * dx + dy * dy <= r * r;
    }

    /// <summary>Ponto dentro da silhueta de notch? Os ombros côncavos ficam de fora, como na tela.</summary>
    static bool InsideNotch(double x, double y, double w, double h, double ear, double rb)
    {
        if (x < 0 || y < 0 || x > w || y > h) return false;
        ear = Math.Clamp(ear, 0, Math.Min(w / 4, h / 2));
        rb = Math.Clamp(rb, 0, Math.Max(0, Math.Min((w - 2 * ear) / 2, h - ear)));
        double left = ear, right = w - ear;
        if (y < ear)
        {
            double grow = Math.Sqrt(Math.Max(0, ear * ear - y * y));
            left = ear - grow; right = w - ear + grow;
        }
        if (x < left || x > right) return false;
        if (rb > 0 && y > h - rb)
        {
            double dy = y - (h - rb);
            double grow = Math.Sqrt(Math.Max(0, rb * rb - dy * dy));
            if (x < ear + rb - grow || x > w - ear - rb + grow) return false;
        }
        return true;
    }

    void RegisterHotkeys()
    {
        if (_hwnd == IntPtr.Zero || Settings.Ephemeral || RenderOnly || _hotkeysPaused) return;
        Native.UnregisterHotKey(_hwnd, 1); Native.UnregisterHotKey(_hwnd, 2); Native.UnregisterHotKey(_hwnd, 3);
        Native.UnregisterHotKey(_hwnd, 5); Native.UnregisterHotKey(_hwnd, 6);
        var before = (Toggle: Hotkeys.StateOf(Hotkeys.Toggle), Orb: Hotkeys.StateOf(Hotkeys.Orb), Capture: Hotkeys.StateOf(Hotkeys.Capture));
        Hotkeys.Clear();
        RegisterFixedHotkeys();
        SyncPaletteHotkey();
        Hotkeys.Register(Hotkeys.Toggle, S.ToggleHotkey, true,
            (mod, vk) => Native.RegisterHotKey(_hwnd, 1, mod | 0x4000, vk), before.Toggle);
        Hotkeys.Register(Hotkeys.Orb, S.OrbHotkey, S.IsOn("orb"),
            (mod, vk) => Native.RegisterHotKey(_hwnd, 2, mod | 0x4000, vk), before.Orb);
        // Captura rápida: não depende de módulo ligado.
        Hotkeys.Register(Hotkeys.Capture, S.CaptureHotkey, true,
            (mod, vk) => Native.RegisterHotKey(_hwnd, 6, mod | 0x4000, vk), before.Capture);
    }

    /// <summary>Os atalhos que o usuário não troca. A combinação reservada e a registrada são sempre a mesma.</summary>
    internal void RegisterFixedHotkeys()
    {
        Fixed(3, Hotkeys.Stats);
        // Fixo de propósito: é a saída de emergência de quem arrastou a ilha para um monitor que sumiu, e precisa
        // existir mesmo com o ícone da bandeja oculto.
        Fixed(5, Hotkeys.Rescue);

        void Fixed(int id, string keys)
        {
            if (!Native.TryParseHotkey(keys, out uint mod, out uint vk)) return;
            Hotkeys.Keep(mod, vk);
            bool taken = !Native.RegisterHotKey(_hwnd, id, mod | 0x4000, vk);
            // Só na mudança: o registro se repete a cada ajuste de comportamento.
            if (taken && _fixedTaken.Add(id)) Log.Write($"atalho fixo {keys}: em uso por outro programa");
            else if (!taken) _fixedTaken.Remove(id);
        }
    }

    readonly HashSet<int> _fixedTaken = new();
    bool _hotkeysPaused;

    /// <summary>Ver <see cref="Hotkeys.Record"/>. Os fixos (medidor e resgate) continuam valendo.</summary>
    internal void PauseHotkeys(bool on)
    {
        if (_hotkeysPaused == on || _hwnd == IntPtr.Zero) return;
        _hotkeysPaused = on;
        if (!on) { RegisterHotkeys(); return; }
        Native.UnregisterHotKey(_hwnd, 1); Native.UnregisterHotKey(_hwnd, 2); Native.UnregisterHotKey(_hwnd, 6);
    }

    /// <summary>
    /// Captura rápida: uma nota nova, de qualquer app, com um atalho global. Abre a ilha na aba Notas e deixa o
    /// cursor no editor. Sem isso, anotar uma ideia custava abrir a ilha, achar Produtividade, achar Notas e clicar.
    /// </summary>
    public void QuickCapture()
    {
        OpenPage("productivity");
        if (!_pages.TryGetValue("productivity", out var page) || page is not ProductivityPage prod)
        {
            // Módulo desligado: sem página montada, o atalho não teria onde escrever. Um aviso é melhor que
            // um atalho que parece quebrado.
            Hub.Notify("Captura rápida", "Produtividade está desligada", "Ligue o módulo em Configurações → Módulos.");
            return;
        }
        // A página precisa estar montada e visível para o editor receber o foco de teclado.
        Dispatcher.InvokeAsync(() =>
        {
            if (_closed || CurrentPage() != prod) return;
            prod.Capture();
            if (CanPollPages && _pageActive) EnableKeyboard();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>A conversa com o Orb, com o cursor na caixa. <paramref name="start"/> já fica escrito.</summary>
    public void OpenOrb(string start = "")
    {
        if (!S.IsOn("orb")) return;
        OpenPage("orb");
        if (GetPage("orb") is not OrbPage orb) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (_closed || CurrentPage() != orb) return;
            if (CanPollPages && _pageActive) EnableKeyboard();
            orb.Write(start);
        }, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Ctrl+K só é capturado com a ilha aberta: registrar globalmente roubaria o atalho de editores
    /// e navegadores o tempo todo, numa app que fica sempre ligada.
    /// </summary>
    void SyncPaletteHotkey()
    {
        if (_hwnd == IntPtr.Zero || Settings.Ephemeral || RenderOnly) return;
        Native.UnregisterHotKey(_hwnd, 4);
        if (_st == St.Expanded) Native.RegisterHotKey(_hwnd, 4, 0x0002 | 0x4000, 0x4B);   // Ctrl+K
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        // No meio de um arrasto quem posiciona a janela é o loop do Windows. Um Place() aqui a puxava de volta para
        // a posição antiga (calculada com o DPI anterior) e o arrasto a trazia de novo, quadro a quadro, a cada
        // troca de monitor — era o piscar até atravessar. Região e halo, que dependem do DPI, continuam atualizados.
        if (_moving || _gluing) { UpdateRegion(); SyncShadowWindow(true); return; }
        Place();
    }

    void Place()
    {
        if (_hwnd == IntPtr.Zero || RenderOnly) return;   // offscreen: quem manda na posição é o Shot
        if (_gluing)
        {
            // A mola está levando a ilha à borda e EndGlue reposiciona; só uma posição nova interrompe a volta.
            if (_gluePlace == (S.Anchor, S.Monitor, S.CustomX, S.CustomY)) return;
            CancelGlue();
        }
        var screens = System.Windows.Forms.Screen.AllScreens;
        var sc = screens[Math.Clamp(S.Monitor, 0, screens.Length - 1)];
        if (S.Anchor == IslandAnchor.Custom)
        {
            // Na posição livre quem manda é a coordenada salva: S.Monitor pode ter ficado no monitor anterior e o
            // encaixe era calculado na área errada (a ilha ficava uns pixels abaixo do topo do monitor em que está).
            var name = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)S.CustomX, (int)S.CustomY)).DeviceName;
            sc = Array.Find(screens, s => s.DeviceName == name) ?? sc;
        }
        // O DPI do monitor de DESTINO, não o da tela onde a janela ainda está: ao trocar de monitor a centralização
        // usava a escala antiga e a ilha ficava descentralizada (o Windows só aplica o DPI novo depois do SetWindowPos).
        double dpi = Native.ScaleFor(sc.Bounds) ?? VisualTreeHelper.GetDpi(this).DpiScaleX;
        // A âncora é medida pelo canvas da expandida (o de antes de a janela encolher no recolhido): ancorar
        // pela largura atual moveria a pílula em relação à borda da tela quando o Place rodasse recolhida.
        double available = sc.Bounds.Width / dpi - 2 * RailFoot;
        if (available != AvailableBody)
        {
            AvailableBody = available;
            ResizeCanvas();
            FitPage(false);
        }
        double refW = CanvasSize().w;
        int wpx = (int)Math.Round(refW * dpi);
        int x, y = sc.Bounds.Top;
        int pad = (int)(16 * dpi);
        switch (S.Anchor)
        {
            case IslandAnchor.TopLeft: x = sc.Bounds.Left + pad; break;
            case IslandAnchor.TopRight: x = sc.Bounds.Right - wpx - pad; break;
            case IslandAnchor.Custom: x = (int)S.CustomX - wpx / 2; y = (int)S.CustomY; break;
            default: x = sc.Bounds.Left + (sc.Bounds.Width - wpx) / 2; break;
        }
        // A janela é maior que a ilha (é o canvas do halo): encaixar a janela empurraria a ilha para o lado,
        // então o que se encaixa na área de trabalho é o retângulo da ilha.
        x += (int)Math.Round((refW - Width) * dpi / 2);   // a ilha é centrada: a folga a menos vira deslocamento
        var (dx, dy) = FitIsland(x, y, dpi, sc.Bounds);
        x += dx; y += dy;
        // O brilho do cometa fica onde nasceu: se a ilha vai para outro lugar, ele acaba aqui.
        if (_cometIntro != null && Native.GetWindowRect(_hwnd, out var was) && (was.Left != x || was.Top != y)) StopCometIntro();
        Native.SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        SetEdgeGap((y - sc.Bounds.Top) / dpi);
        UpdateRegion();
        SyncShadowWindow(true);
        PlaceTray();             // com o painel aberto, a ilha volta a subir o que faltar para ele caber neste monitor
    }

    /// <param name="glued">A mola já levou a ilha à borda: vale onde ela está, não onde o ponteiro foi parar.</param>
    void SaveDraggedPosition(bool glued = false)
    {
        if (_hwnd == IntPtr.Zero || !Native.GetWindowRect(_hwnd, out var rc)) return;
        var screens = System.Windows.Forms.Screen.AllScreens;
        S.Anchor = IslandAnchor.Custom;
        // O monitor de destino é o que está sob o CURSOR, não o que ficou embaixo da janela: ao atravessar telas
        // com DPI diferente o Windows reaplica a medida em DIPs no meio do arrasto e pode devolver a janela ao
        // monitor de origem. Lendo só o retângulo da janela, a posição salva era a antiga e a ilha voltava para a
        // tela de onde saiu — dava a impressão de que arrastar para o outro monitor não funcionava.
        var cur = System.Windows.Forms.Cursor.Position;
        var dest = System.Windows.Forms.Screen.FromPoint(cur);
        var here = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((rc.Left + rc.Right) / 2, (rc.Top + rc.Bottom) / 2));
        if (glued) dest = here;
        if (dest.DeviceName != here.DeviceName)
        {
            // O mesmo ponto da janela que estava sob o ponteiro, agora no DPI do monitor novo: a ilha cai onde o
            // usuário soltou. Em fração da janela para o deslocamento não herdar a escala do monitor de origem.
            double dpi = Native.ScaleFor(dest.Bounds) ?? VisualTreeHelper.GetDpi(this).DpiScaleX;
            double wpx = Width * dpi, hpx = Height * dpi;
            S.CustomX = cur.X - _downPos.X / Math.Max(1, Width) * wpx + wpx / 2;
            S.CustomY = cur.Y - _downPos.Y / Math.Max(1, Height) * hpx;
        }
        else { S.CustomX = (rc.Left + rc.Right) / 2.0; S.CustomY = rc.Top; }
        S.Monitor = Math.Max(0, Array.FindIndex(screens, s => s.DeviceName == dest.DeviceName));
        // Modo livre: o tamanho vale para todos os monitores, então soltar a ilha numa tela menor é o único
        // momento em que dá para corrigir — depois dela só voltando às Configurações. Reduz ao que cabe (nunca
        // abaixo do mínimo do modo livre) e o Apply logo abaixo já salva e reposiciona.
        Placement.FitManualSizes(S, new System.Windows.Int32Rect(dest.Bounds.X, dest.Bounds.Y, dest.Bounds.Width, dest.Bounds.Height),
            Native.ScaleFor(dest.Bounds) ?? VisualTreeHelper.GetDpi(this).DpiScaleX);
        // Solta onde caiu, mas nunca grava uma posição sem volta (o Apply abaixo já reposiciona a janela).
        double d = Native.ScaleFor(dest.Bounds) ?? VisualTreeHelper.GetDpi(this).DpiScaleX;
        var (dx, dy) = FitIsland((int)Math.Round(S.CustomX - Width * d / 2), (int)Math.Round(S.CustomY), d, dest.Bounds);
        S.CustomX += dx; S.CustomY += dy;
        Settings.Apply();
        // Grava na hora: o Apply agenda a escrita, e fechar o app nos 400 ms seguintes (uma atualização reinicia na
        // hora) deixava a posição antiga no arquivo — a ilha voltava ao lugar de antes.
        Settings.Flush();
        // A notificação de DPI do Windows pode chegar depois do fim do arrasto: com o DPI antigo o encaixe acima
        // mede a ilha menor do que ela é e sobram alguns pixels embaixo. Um posicionamento no turno seguinte já
        // usa o DPI do monitor de destino (e não faz nada quando o DPI não mudou).
        Dispatcher.InvokeAsync(Place, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Quanto a janela precisa andar para a ilha caber na área de trabalho. Usa o tamanho desenhado (as molas, que já
    /// nascem no tamanho da pílula), e não o de layout — em transição ele é o da ilha aberta.
    /// </summary>
    (int dx, int dy) FitIsland(int x, int y, double dpi, System.Drawing.Rectangle area)
    {
        var (iw, ih) = IslandDip();
        int il = (int)Math.Round(BodyLeft(iw) * dpi), it = (int)Math.Round(_island.Margin.Top * dpi);
        var fit = Placement.Clamp(new System.Windows.Int32Rect(area.X, area.Y, area.Width, area.Height),
            x + il, y + it, (int)Math.Round(iw * dpi), (int)Math.Round(ih * dpi));
        // O Clássico cola o notch na borda de cima: uma fresta de poucos pixels (posição solta quase no topo, DPI de
        // outro monitor) parece defeito. O Flutuante tem 10 DIPs de respiro por desenho e não entra nesse caso.
        int snap = Floating ? 0 : Placement.NotchTopSnap(area.Y, fit.Y, (int)Math.Round(12 * dpi));
        return (fit.X - (x + il), fit.Y - (y + it) + snap);
    }

    public static (double w, double h) PageSize(AppSettings settings, string? page, double availableWidth)
        => (page, settings.ManualSize) switch
        {
            ("home", false) when availableWidth >= 800 => (800, 196),
            ("media", false) when availableWidth >= 560 => (560, 196),
            ("orb", false) => (settings.ExpandedWidth, Math.Max(settings.ExpandedHeight, 300)),      // a conversa e a caixa de texto
            _ => (settings.ExpandedWidth, settings.ExpandedHeight)
        };

    double AvailableBody = SystemParameters.WorkArea.Width - 2 * RailFoot;
    // Folga lateral da foto do vidro: o desfoque precisa de BlurAmount, e a barra, que usa a mesma foto, de RailFoot
    // mais uma vizinhança para o desfoque da beirada dela.
    double GlassPad => Math.Max(S.BlurAmount, RailFoot + K.Gap);
    Point? _railClick;
    bool _movingRail;
    double PageWidth => PageSize(S, _pageId, AvailableBody).w;
    double BaseHeight => PageSize(S, _pageId, AvailableBody).h;
    double PageHeight => _wantPage != null && _wantPage == _pageId ? Math.Max(BaseHeight, _wantHeight) : BaseHeight;
    string? _wantPage;            // página que pediu altura (o Espelho, com a câmera ligada, e o Início em edição)
    double _wantHeight, _wantRoom;    // a pedida e a que o canvas ainda reserva até a ilha assentar
    bool _wantPushed;             // a ilha subiu para a altura pedida caber; volta ao lugar no fim

    /// <summary>
    /// A página aberta precisa de <paramref name="extra"/> DIPs a mais (ou a menos) do que tem agora; null volta ao padrão.
    /// </summary>
    internal void RequestHeight(string page, double? extra)
    {
        if (_closed || _pageId != page || _st != St.Expanded || !(_exp.ActualHeight > 0)) return;
        WantHeight(page, extra is { } more ? _exp.ActualHeight + more : 0);
    }

    /// <summary>Altura total que a página aberta quer; 0 volta ao padrão.</summary>
    void WantHeight(string page, double want)
    {
        if (_closed || _pageId != page || _st != St.Expanded) return;
        var (area, dpi, _) = IslandArea();
        double most = Math.Max(BaseHeight, area.Height / dpi - BodyTop - 2 * TrayFoot);
        want = Math.Min(most, Math.Round(want));
        if (want <= BaseHeight) want = 0;
        if (_wantPage == page && Math.Abs(want - _wantHeight) < 1 || _wantPage == null && want == 0) return;
        _wantPage = want > 0 ? page : null;
        _wantHeight = want;
        if (want > _wantRoom) { _wantRoom = want; ResizeCanvas(); LiftFor(want); }
        FitPage(!RenderOnly);
        // Sem animação a ilha já está no tamanho final e nenhum quadro virá para assentar.
        if (_phase == Phase.Settled) { SettleHeight(); ResizeCanvas(); }
    }

    /// <summary>Ilha solta na parte de baixo da tela: sobe o que faltar para a altura nova caber.</summary>
    void LiftFor(double height)
    {
        var (area, dpi, rc) = IslandArea();
        if (rc is not { } at) return;
        int over = Math.Min(at.Top - area.Top, at.Top + (int)Math.Ceiling((BodyTop + height) * dpi) - area.Bottom);
        if (over <= 0) return;
        _wantPushed = true;
        Native.SetWindowPos(_hwnd, IntPtr.Zero, at.Left, at.Top - over, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }

    /// <summary>Área de trabalho do monitor em que o corpo da ilha está, a escala dele e o retângulo da janela (em pixels).</summary>
    (System.Drawing.Rectangle Area, double Dpi, Native.RECT? Window) IslandArea()
    {
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (RenderOnly || _hwnd == IntPtr.Zero || !Native.GetWindowRect(_hwnd, out var rc))
        {
            var main = SystemParameters.WorkArea;
            return (new System.Drawing.Rectangle(0, 0, (int)(main.Width * dpi), (int)(main.Height * dpi)), dpi, null);
        }
        var body = new System.Drawing.Point((rc.Left + rc.Right) / 2, rc.Top + (int)((BodyTop + BaseHeight / 2) * dpi));
        return (System.Windows.Forms.Screen.FromPoint(body).WorkingArea, dpi, rc);
    }

    /// <summary>Com a ilha assentada, devolve o canvas e o lugar que a altura pedida tinha tomado.</summary>
    void SettleHeight()
    {
        if (_wantPage != null && (_st != St.Expanded || _wantPage != _pageId))
        {
            _wantPage = null; _wantHeight = 0;
            _exp.Height = PageHeight;
            SyncGlassFrame();
        }
        if (_wantRoom == _wantHeight) return;
        _wantRoom = _wantHeight;
        if (!_wantPushed || _wantHeight > 0) return;
        _wantPushed = false;
        // Fora do quadro: o Place mexe na janela e na região que este quadro ainda vai usar.
        Dispatcher.InvokeAsync(Place, DispatcherPriority.Loaded);
    }
    bool Fluid => S.IslandAnim == IslandAnim.Fluid && S.MotionIntensity == MotionIntensity.Natural;
    /// <summary>
    /// Largura do canvas — a MESMA nos três estados, de propósito. A ilha é centrada na janela: encolher a largura
    /// no recolhido moveria a janela ~280 px para o lado só para a pílula ficar no mesmo ponto da tela, e a região
    /// de clique (coordenadas relativas à janela) mudaria de lugar no mesmo instante. O DWM compõe um quadro antes
    /// de a região nova valer e, nesse quadro, o recorte velho caía fora da janela já estreita: a pílula sumia por
    /// um frame — era o "piscar" do recolhimento. Com a largura fixa o canvas só encolhe para baixo.
    /// </summary>
    double CanvasWidth => Math.Max(Math.Max(S.ExpandedWidth, PageSize(S, "home", AvailableBody).w), BannerWidth) + 120 + RailFoot;

    /// <summary>Esquerda do corpo da ilha no canvas (centrado, como sempre foi).</summary>
    double BodyLeft(double w) => (Width - w) / 2;

    /// <summary>Esquerda da cápsula da barra no canvas: logo depois do corpo, com o vão entre os dois.</summary>
    double RailLeft => (CanvasWidth + PageWidth) / 2 + RailGap;

    /// <summary>A cápsula só existe (e só recebe clique) com a ilha aberta.</summary>
    bool RailOn => _st == St.Expanded;

    /// <summary>Abrindo ou trocando de página: o corpo ainda muda de largura e a barra anda com a borda dele.</summary>
    bool RailLoose => RailOn && _phase == Phase.Entering;

    /// <summary>Respiro do topo no modo Flutuante (o Clássico cola na borda). Corpo e barra partem do mesmo ponto.</summary>
    double BodyTop => Floating ? Tz.Bond.Rest : 0;

    /// <summary>Altura e posição da cápsula, num lugar só: ela encolhe até o conteúdo e fica centrada na ilha.</summary>
    void PlaceRail()
    {
        _railHost.Height = RailDip;
        _railHost.Margin = new Thickness(RailLeft, RailTop, 0, 0);
        _railClip.Rect = new Rect(0, 0, RailW, RailDip);
        double rim = _railOutline.StrokeThickness / 2;
        _railRim.Rect = new Rect(rim, rim, RailW - 2 * rim, Math.Max(0, RailDip - 2 * rim));
        _railRim.RadiusX = _railRim.RadiusY = RailRadius - rim;
        SyncRailGlass();
    }

    /// <summary>
    /// A foto da barra é a da ilha, no mesmo lugar da tela: a da ilha começa GlassPad antes do corpo, e a barra começa
    /// depois do corpo e do vão, um pouco abaixo quando é mais curta.
    /// </summary>
    void SyncRailGlass()
    {
        _railBackdrop.Width = _backdrop.Width; _railBackdrop.Height = _backdrop.Height;
        Canvas.SetLeft(_railBackdrop, -(PageWidth + RailGap + GlassPad));
        Canvas.SetTop(_railBackdrop, BodyTop - RailTop);
    }

    /// <summary>Repete na barra o material que ApplyLook/ApplyGlassTone decidiram para a ilha.</summary>
    void SyncRailMaterial()
    {
        _railBackdrop.Source = _backdrop.Source;
        _railBackdrop.Visibility = _backdrop.Visibility;
        // Opaca de propósito: a fresta de 5% da ilha deixava ler, atrás da barra estreita, o texto do app de baixo.
        _railBackdrop.Opacity = 1;
        _railTint.Fill = _tint.Fill; _railTint.Opacity = _tint.Opacity;
        _railSheen.Fill = _sheen.Fill; _railSheen.Opacity = _sheen.Opacity;
        _railSheen.Visibility = _sheen.Visibility; _railSheen.Height = _sheen.Height;
        _railOutline.Stroke = _outline.Stroke;
        _railInner.Visibility = _innerRim.Visibility; _railInner.Opacity = _innerRim.Opacity;
    }

    // Luz da borda: segue as duas pontas da gota, descontando a margem da coluna e a rolagem da lista.
    (double Top, double Bottom, double Min, double Max) RailSpan()
    {
        if (!_drop.Placed) return default;
        double min = _navHost.Margin.Top, off = min - _navScroll.VerticalOffset;
        return (Math.Min(_drop.Head, _drop.Tail) + off - Tz.Edge.RailPad,
                Math.Max(_drop.Head, _drop.Tail) + off + LensH + Tz.Edge.RailPad,
                min, min + _navScroll.ActualHeight);
    }

    void OnDropMoved()
    {
        PaintNavIcons();
        UpdateNavFade();
        _railLight.InvalidateVisual();
    }

    /// <summary>
    /// Tamanho da janela (o canvas do corpo e do halo). A expandida precisa comportar o corpo e o balão; a
    /// recolhida, só a pílula mais a folga do halo. A janela inteira é a superfície que o DWM compõe, então
    /// mantê-la na altura da expandida custava RAM e banda sem aparecer em nada — a altura é o que se encolhe.
    /// </summary>
    (double w, double h) CanvasSize() => (CanvasWidth, Math.Max(Math.Max(Math.Max(PageSize(S, "orb", AvailableBody).h, _wantRoom), BannerHeight) + 12 + 76, _trayRoom));

    /// <summary>
    /// Mantém a janela no tamanho do canvas. Na prática só muda quando o tamanho da expandida muda (ajustes):
    /// o recolhido NÃO encolhe mais a janela. A janela inteira é a superfície que o DWM compõe, mas a região recorta
    /// só a pílula, então encolher não economizava desenho — e o redimensionamento no assentar apresentava um quadro
    /// do tamanho antigo com o fundo preto, que era a piscada ao recolher (medida na sonda --flap).
    /// </summary>
    void ResizeCanvas()
    {
        var (cw, ch) = CanvasSize();
        if (Math.Abs(Width - cw) < 0.5 && Math.Abs(Height - ch) < 0.5) return;     // nada mudou
        // O harness de PNG mantém o canvas da expandida: os tamanhos dos --shot são o contrato do teste de DPI.
        if (RenderOnly) { Width = cw; Height = ch; return; }
        if (_hwnd == IntPtr.Zero || !IsLoaded) { Width = cw; Height = ch; return; }   // antes de a janela existir
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Native.GetWindowRect(_hwnd, out var rc);
        double cx = rc.Left + Width * dpi / 2;                                    // centro da ilha hoje
        int x = (int)Math.Round(cx - cw * dpi / 2), wpx = (int)Math.Round(cw * dpi), hpx = (int)Math.Round(ch * dpi);
        Width = cw; Height = ch;
        // Tamanho e posição num único SetWindowPos, ANTES de mexer na região. O WPF aplicava o tamanho novo só
        // no fim do quadro e, nesse intervalo, a região (já com as medidas novas) recortava a ilha fora da
        // janela antiga — era a piscada ao expandir e ao recolher.
        Native.SetWindowPos(_hwnd, IntPtr.Zero, x, rc.Top, wpx, hpx, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        UpdateLayout();          // a ilha se recentraliza no canvas novo antes de a região ser refeita
        // O WPF também pode reposicionar a janela ao aplicar o tamanho (Left/Top continuam os antigos):
        // corrige no mesmo quadro, antes de desenhar.
        if (Native.GetWindowRect(_hwnd, out var now) && (Math.Abs(now.Left - x) > 1 || Math.Abs(now.Top - rc.Top) > 1))
            Native.SetWindowPos(_hwnd, IntPtr.Zero, x, rc.Top, wpx, hpx, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        UpdateRegion();
        SyncShadowWindow(true);
    }

    /// <summary>
    /// Monta o halo num bitmap, como o vidro em BlurOnce: o DropShadowEffect é achatado uma vez e a janela em
    /// camadas só copia os pixels prontos. Fica em cache — reabrir no mesmo tamanho, ou só esconder e mostrar, não
    /// desenha nada. Só é chamado no modo Flutuante (o Clássico não tem halo: os ombros côncavos deixariam preto
    /// nos "ears").
    /// </summary>
    void ApplyShadowBitmap()
    {
        // Profundidade segue a forma: o banner (cartão raso) projeta um halo curto e leve; a expandida, um halo mais fundo.
        bool banner = _st == St.Banner;
        _shadowImg.Opacity = (S.Look == IslandLook.SolidBlack ? 0.62 : 0.42) * (banner ? 0.8 : 1);
        double w = Math.Round(Math.Max(1, _w.Value)), h = Math.Round(Math.Max(1, _h.Value));
        double rb = Math.Round(Math.Clamp(_r.Value, 0, Math.Min(w, h) / 2));
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double railH = RailDip;
        var key = ((int)w, (int)h, (int)rb, rail: RailOn ? 1 : 0, railH: (int)Math.Round(railH),
                   cw: (int)Math.Ceiling(Width * dpi), ch: (int)Math.Ceiling(Height * dpi), banner: banner ? 1 : 0,
                   tray: _trayRested ? (int)Math.Round(_trayRect.Height) : 0);
        if (_shadowKey == key) return;
        _shadowKey = key;
        // Bitmap em pixels do monitor (96 * dpi): o raio do desfoque é em DIPs e o WPF converte — na tela sai igual.
        var dv = new DrawingVisual
        {
            Effect = new DropShadowEffect
            {
                BlurRadius = banner ? BannerShadowBlur : ShadowBlur, ShadowDepth = banner ? BannerShadowDepth : ShadowDepth, Direction = 90,
                Opacity = banner ? 0.5 : 0.62, Color = Colors.Black, RenderingBias = RenderingBias.Performance
            }
        };
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRoundedRectangle(Brushes.Black, null,
                new Rect(Math.Round(BodyLeft(w)), Math.Round(_island.Margin.Top), w, h), rb, rb);
            // A cápsula da barra projeta o próprio halo: sem ele ela lê como colada, mesmo com o vão.
            if (RailOn)
                dc.DrawRoundedRectangle(Brushes.Black, null,
                    new Rect(Math.Round(BodyLeft(w) + w + RailGap), Math.Round(RailTop), RailW, railH), RailRadius, RailRadius);
            if (_trayRested) dc.DrawRoundedRectangle(Brushes.Black, null, _trayRect, TrayRadius, TrayRadius);
        }
        // Meia densidade: o halo é um degradê de 22 DIP, metade dos pixels não muda o que se vê — e este render do
        // DropShadowEffect era o último pico nosso da abertura (medido: 35–43 ms num quadro). A DPI acompanha para o
        // bitmap continuar do tamanho da janela em DIPs, que é como o Image desenha.
        int pw = Math.Max(1, (int)Math.Round(key.cw / 2.0)), ph = Math.Max(1, (int)Math.Round(key.ch / 2.0));
        var rtb = new RenderTargetBitmap(pw, ph, 96.0 * pw / Math.Max(1, Width), 96.0 * ph / Math.Max(1, Height), PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        _shadowImg.Source = rtb;
    }

    /// <summary>
    /// Tamanho DESENHADO da ilha em DIPs. Vem das molas, não do layout: desde que a ilha passou a ser medida no maior
    /// dos estados, o tamanho de layout pode ser maior que o desenho (ver EnsureLayout). É este retângulo que o recorte
    /// da janela, o halo e o encaixe na tela seguem.
    /// </summary>
    (double w, double h) IslandDip() => (Math.Max(1, _w.Value), Math.Max(1, _h.Value));

    /// <summary>
    /// Retrato do que pode fazer a ilha sumir, para Configurações → Diagnóstico e para o aviso de abertura.
    /// Usa o retângulo da ilha (não o da janela, que inclui o halo) convertido para pixels de tela: é ele que o
    /// usuário procura no monitor.
    /// </summary>
    public IslandHealth.Verdict Health()
    {
        try
        {
            if (_hwnd == IntPtr.Zero) return new IslandHealth.Verdict(IslandHealth.Cause.None, "janela ainda não criada");
            if (!Native.GetWindowRect(_hwnd, out var rc)) return new IslandHealth.Verdict(IslandHealth.Cause.None, "sem retângulo de janela");
            var screens = System.Windows.Forms.Screen.AllScreens
                .Select(s => new System.Windows.Int32Rect(s.Bounds.X, s.Bounds.Y, s.Bounds.Width, s.Bounds.Height))
                .ToList();
            // Retângulo FÍSICO da janela e DPI do monitor em que ela está. Multiplicar Left/Top (DIP) pelo DPI da
            // janela erra quando ela está meio em cada monitor — e um erro de 1,5× viraria "fora da tela" (com
            // conserto e aviso) numa máquina com escalas diferentes. Só o offset da ilha dentro da janela precisa
            // de DPI, e ele é uma faixa pequena.
            double dpi = Native.ScaleFor(System.Windows.Forms.Screen.FromHandle(_hwnd).Bounds) ?? VisualTreeHelper.GetDpi(this).DpiScaleX;
            var (iw, ih) = IslandDip();
            double iwpx = iw * dpi, ihpx = ih * dpi;
            double left = rc.Left + (rc.Right - rc.Left - iwpx) / 2, top = rc.Top + _island.Margin.Top * dpi;
            return IslandHealth.Check(left, top, iwpx, ihpx, IsVisible,
                _noExpand && Visibility != Visibility.Visible, screens);
        }
        catch (Exception e)
        {
            Log.Write(e);
            return new IslandHealth.Verdict(IslandHealth.Cause.None, "não foi possível conferir a ilha");
        }
    }

    /// <summary>
    /// O sistema aceita excluir esta janela da captura (0x11)? É o que permite fotografar o fundo sem a própria
    /// ilha entrar borrada na foto — e o que o --doctor precisa saber para explicar um vidro com "ilhas duplicadas".
    /// Testa e reverte na hora.
    /// </summary>
    public string CaptureAffinity()
    {
        if (_hwnd == IntPtr.Zero) return "janela ainda não criada";
        try
        {
            bool ok = Native.SetWindowDisplayAffinity(_hwnd, 0x11);
            if (ok) Native.SetWindowDisplayAffinity(_hwnd, 0);
            return ok ? "disponível (exclusão 0x11 aceita)" : "negada pelo sistema";
        }
        catch (Exception e) { Log.Write(e); return "erro: " + e.Message; }
    }

    /// <summary>Uma linha para o relatório: onde a ilha está, em que monitor e em que modo.</summary>
    public string Describe()
    {
        try
        {
            var screens = System.Windows.Forms.Screen.AllScreens;
            if (screens.Length == 0) return "ilha: nenhum monitor";
            int mi = Math.Clamp(S.Monitor, 0, screens.Length - 1);
            var b = screens[mi].Bounds;
            string state = Visibility != Visibility.Visible ? " · oculta" : _st == St.Expanded ? " · aberta" : " · recolhida";
            // O retângulo da ilha, não o da janela: o canvas do halo (880×444) não é o que o usuário procura na tela.
            var (iw, ih) = IslandDip();
            double l = Left + (Width - iw) / 2, t = Top + _island.Margin.Top;
            return $"ilha em ({l:0},{t:0}) {iw:0}×{ih:0} DIP · monitor {mi + 1}/{screens.Length} {b.Width}×{b.Height} · {S.Anchor}{state}";
        }
        catch (Exception e) { Log.Write(e); return "ilha: estado indisponível"; }
    }

    /// <summary>
    /// Conserta só o que o veredito aponta, e só duas coisas existem para consertar: tamanho degenerado ou posição
    /// fora da tela. Quem está no lugar certo num segundo monitor não perde a âncora livre por causa disso, e
    /// nenhum ajuste de aparência é tocado. Devolve true quando algum ajuste mudou.
    /// </summary>
    public bool Fix(IslandHealth.Verdict v)
    {
        bool changed = false;
        if (v.Cause == IslandHealth.Cause.ZeroSize)
        {
            if (S.CollapsedWidth < IslandHealth.MinSide || S.CollapsedHeight < IslandHealth.MinSide)
                { S.CollapsedWidth = 150; S.CollapsedHeight = 36; changed = true; }
            if (S.ExpandedWidth < IslandHealth.MinSide || S.ExpandedHeight < IslandHealth.MinSide)
                { S.ScaleExpanded(1); changed = true; }
        }
        else if (v.Cause == IslandHealth.Cause.OffScreen)
        {
            S.Anchor = IslandAnchor.TopCenter;
            try { S.Monitor = Math.Max(0, Array.FindIndex(System.Windows.Forms.Screen.AllScreens, s => s.Primary)); }
            catch (Exception e) { Log.Write(e); S.Monitor = 0; }
            changed = true;
        }
        if (Visibility != Visibility.Visible) Visibility = Visibility.Visible;   // oculta pelo momento: mostra
        // OnSettingsChanged (Layout) reposiciona a janela e o halo; tamanho e posição são os dois Layout mesmo.
        if (changed) Settings.Apply(SettingsChange.Layout);
        return changed;
    }

    /// <summary>
    /// Traz a ilha de volta ao topo do monitor principal. Saída de emergência da posição livre: se o monitor
    /// onde ela estava foi desconectado, a janela continua viva e fora da vista, e a bandeja pode estar oculta.
    /// Fica no menu da bandeja e em Ctrl+Alt+Home.
    /// </summary>
    public void Recenter()
    {
        CancelGlue();
        S.Anchor = IslandAnchor.TopCenter;
        // CustomX/CustomY ficam guardados: voltar para "Livre" devolve a ilha ao último lugar onde ela estava
        // (e o encaixe do Place impede que essa lembrança leve a janela para fora da tela).
        try { S.Monitor = Math.Max(0, Array.FindIndex(System.Windows.Forms.Screen.AllScreens, s => s.Primary)); }
        catch (Exception e) { Log.Write(e); S.Monitor = 0; }
        Settings.Apply(SettingsChange.Layout);
        // O Apply(Layout) já passa por OnSettingsChanged, que reposiciona a janela (e o halo).
    }

    // A janela PRECISA ser recortada por SetWindowRgn. HTTRANSPARENT no WM_NCHITTEST só repassa o clique para
    // janelas da mesma thread: para o navegador, a área de trabalho ou qualquer outro app, a parte vazia da
    // janela (880x444 px) continuava engolindo todos os cliques. Sem região, essa área fica "morta" na tela.
    // A região segue a SILHUETA (cantos redondos e ombros do notch), não a caixa: com a caixa cheia, os cantos
    // da ilha roubavam os cliques das abas do navegador logo abaixo dela.
    // Para não voltar o contorno de 1 px que o DWM desenhava em volta da região, o SuppressFrame é reaplicado
    // sempre que a região muda.
    int _rgnL = -1, _rgnT = -1, _rgnR = -1, _rgnB = -1, _rgnRad = -1;
    int _rgnRailH;                   // altura da cápsula na região: a barra encolhe com poucos módulos
    bool _rgnDetached, _rgnHop;               // região de cartão solto (sem os ombros do notch)
    Rect _rgnTray;                   // painel dos widgets na região (vazio = fora dela)
    bool _rgnRailLoose, _rgnRail;                   // a região inclui a cápsula da barra?
    Window? _shadowWin;              // janela do halo (click-through), ver EnsureShadowWindow
    IntPtr _shadowHwnd;              // HWND dela, guardado: montar WindowInteropHelper por quadro alocava à toa

    void UpdateRegion()
    {
        if (_hwnd == IntPtr.Zero || _layW <= 1) return;      // ainda sem medida: a primeira passada vem do EnsureLayout
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        // Medida do LAYOUT, não das molas: em transição ela é a do maior dos dois estados, então a região é criada uma
        // vez no começo do morph e outra no repouso (ver EnsureLayout).
        double w = Math.Max(1, _layW) + 2 * _introRoom, h = Math.Max(1, _layH), left = BodyLeft(w), top = _island.Margin.Top;
        // A região é SÓ a silhueta: o halo da sombra está na janela dele, então nenhum pixel invisível em volta
        // da ilha pertence ao mouse.
        int l = (int)Math.Floor(left * dpi), t = (int)Math.Floor(top * dpi);
        int r = (int)Math.Ceiling((left + w) * dpi), b = (int)Math.Ceiling((top + h) * dpi);
        // Raio do REPOUSO (alvo da mola): em voo a região descreve o maior estado, que é o que ela mesmo é.
        int rad = (int)Math.Round(_r.Target);
        l = Math.Max(0, l); t = Math.Max(0, t);
        r = Math.Min((int)Math.Ceiling(Width * dpi), r); b = Math.Min((int)Math.Ceiling(Height * dpi), b);
        if (r <= l || b <= t) return;                                     // região inválida (meio do overshoot): mantém a anterior
        bool rail = RailOn;
        int railH = rail ? (int)Math.Round(Math.Min(h, RailDip) * dpi) : 0;
        Rect tray = _trayOn ? _trayRect : default;
        if (tray == _rgnTray && l == _rgnL && t == _rgnT && r == _rgnR && b == _rgnB && rad == _rgnRad && rail == _rgnRail && railH == _rgnRailH && RailLoose == _rgnRailLoose && Detached == _rgnDetached && _hopping == _rgnHop) return;   // nada mudou: não recria a região
        _rgnTray = tray; _rgnL = l; _rgnT = t; _rgnR = r; _rgnB = b; _rgnRad = rad; _rgnRail = rail; _rgnRailH = railH; _rgnRailLoose = RailLoose; _rgnDetached = Detached; _rgnHop = _hopping;
        Native.SetWindowRgn(_hwnd, BuildHitRgn(dpi, w, h, left, top), true);   // o sistema passa a ser dono da região
        SuppressFrame();
        // O SetWindowRgn não apaga o que saiu da região: a área antiga continua com os pixels de antes até a
        // janela repintar. Era esse resto que virava o "quadrado preto" depois de abrir e fechar algumas vezes.
        // Um repaint por mudança de região (não por quadro) resolve na origem.
        RepaintWindow();
        if (DebugRegion) _ = DumpRegionAsync();
    }

    /// <summary>Repinta a janela inteira agora: limpa a área que a região deixou para trás.</summary>
    void RepaintWindow()
    {
        if (_hwnd == IntPtr.Zero) return;
        Native.RedrawWindow(_hwnd, IntPtr.Zero, IntPtr.Zero,
            Native.RDW_INVALIDATE | Native.RDW_UPDATENOW | Native.RDW_ERASE | Native.RDW_FRAME | Native.RDW_ALLCHILDREN);
    }

    // Diagnóstico opcional (TZORBITY_DEBUG_REGION=1): despeja a região para o log, para conferir o formato sem
    // depender de clicar num navegador. Uma linha por faixa de altura, com os intervalos preenchidos.
    static readonly bool DebugRegion = Environment.GetEnvironmentVariable("TZORBITY_DEBUG_REGION") == "1";

    async Task DumpRegionAsync()
    {
        await Task.Delay(120);                                            // depois do SetWindowRgn (que é assíncrono para o DWM)
        try
        {
            if (_hwnd == IntPtr.Zero) return;
            IntPtr rgn = Native.CreateRectRgn(0, 0, 1, 1);
            int type = Native.GetWindowRgn(_hwnd, rgn);
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"[região] hwnd={_hwnd} tipo={type} caixa={_rgnL},{_rgnT}..{_rgnR},{_rgnB}");
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            for (int y = 0; y < (int)Math.Ceiling(Height * dpi); y += 4)
            {
                int x0 = -1, x1 = -1;
                for (int x = 0; x < (int)Math.Ceiling(Width * dpi); x++)
                    if (Native.PtInRegion(rgn, x, y)) { if (x0 < 0) x0 = x; x1 = x; }
                sb.AppendLine($"  y={y} {(x0 < 0 ? "(vazio)" : x0 + ".." + x1)}");
            }
            Native.DeleteObject(rgn);
            Log.Write(sb.ToString());
        }
        catch (Exception e) { Log.Write(e); }
    }

    /// <summary>
    /// Região da janela para o mouse. A silhueta é composta de retângulos (corpo + degraus dos cantos), juntados
    /// numa única região com CombineRgn: um retângulo cheio deixava os cantos da ilha capturando cliques de fora.
    /// A região leva 2 px de folga: o SetWindowRgn corta em pixels inteiros e, sem ela, comia a borda
    /// antialiasada desenhada pelo WPF (os cantos apareciam em degraus).
    /// </summary>
    IntPtr BuildHitRgn(double dpi, double w, double h, double left, double top)
    {
        // A silhueta do modo (notch no Clássico, caixa arredondada no Flutuante) e a folga que devolve o degradê
        // da borda saem do HitRegion.Island: é a mesma chamada que o teste de cobertura confere pixel a pixel.
        var rects = HitRegion.Island(Floating, dpi, w, h, left, top, _r.Target, detached: Detached);
        // Trocando de formato a ilha anda dentro da janela: uma faixa só, da borda até o ponto mais baixo da puxada, vale
        // até ela parar (ver StartHop).
        if (_hopping)
        {
            double right = RailOn ? RailLeft + RailW + 2 : left + w;
            rects.Add(new Int32Rect((int)Math.Floor(left * dpi), 0, (int)Math.Ceiling((right - left) * dpi),
                (int)Math.Ceiling((h + Tz.Bond.Rest + Tz.Bond.HopRoom) * dpi)));
        }
        // A cápsula da barra é uma segunda ilha: entra na região como mais um retângulo arredondado (é o que faz os
        // ícones receberem clique e o vão entre as duas continuar atravessando para o app de baixo).
        if (RailOn)
        {
            // A cápsula é uma segunda forma: entra na região com o próprio topo e altura (ver PlaceRail).
            double railH = RailDip;
            if (RailLoose)
            {
                // O trilho percorre a margem direita sem recriar a região a cada quadro.
                rects.Add(new Int32Rect((int)Math.Floor((left + w - RailW) * dpi), (int)Math.Floor(top * dpi),
                    (int)Math.Ceiling((RailFoot + RailW + 2) * dpi), (int)Math.Ceiling(h * dpi)));
            }
            int px = (int)Math.Round(RailLeft * dpi);
            int py = (int)Math.Round(RailTop * dpi);
            int pw = Math.Max(1, (int)Math.Round(RailW * dpi));
            int ph = Math.Max(1, (int)Math.Round(railH * dpi));
            rects.AddRange(HitRegion.Grow(HitRegion.Rectangles(px, py, pw, ph, (int)Math.Round(RailRadius * dpi)), 2));
        }
        if (_trayOn)
            rects.AddRange(HitRegion.Grow(HitRegion.Rectangles((int)Math.Round(_trayRect.X * dpi), (int)Math.Round(_trayRect.Y * dpi),
                Math.Max(1, (int)Math.Round(_trayRect.Width * dpi)), Math.Max(1, (int)Math.Round(_trayRect.Height * dpi)), (int)Math.Round(TrayRadius * dpi)), 2));
        // Uma chamada ao GDI para a região inteira. Antes era um CreateRectRgn+CombineRgn+DeleteObject por faixa —
        // até ~220 chamadas por quadro durante o morph (o caminho mais quente do app), sem nenhuma diferença na forma.
        IntPtr whole = rects.Count > 0 ? RegionFromRects(rects) : IntPtr.Zero;
        if (whole != IntPtr.Zero) return whole;
        // Reserva (ExtCreateRegion recusou): a mesma região, montada faixa a faixa.
        IntPtr region = Native.CreateRectRgn(0, 0, 0, 0);            // região vazia (vira dona da memória do sistema)
        foreach (var rc in rects)
        {
            IntPtr part = Native.CreateRectRgn(rc.X, rc.Y, rc.X + rc.Width, rc.Y + rc.Height);
            Native.CombineRgn(region, region, part, Native.RGN_OR);
            Native.DeleteObject(part);
        }
        return region;
    }

    /// <summary>
    /// Região com todos os retângulos de uma vez (RGNDATA + ExtCreateRegion). O buffer existe só durante a chamada:
    /// o GDI copia os dados e a região resultante fica com o sistema, como na montagem faixa a faixa.
    /// </summary>
    static IntPtr RegionFromRects(List<Int32Rect> rects)
    {
        int head = Marshal.SizeOf<Native.RGNDATAHEADER>(), one = Marshal.SizeOf<Native.RECT>();
        int bytes = head + rects.Count * one;
        IntPtr buf = Marshal.AllocHGlobal(bytes);
        try
        {
            int l = int.MaxValue, t = int.MaxValue, r = int.MinValue, b = int.MinValue;
            foreach (var rc in rects)
            {
                l = Math.Min(l, rc.X); t = Math.Min(t, rc.Y);
                r = Math.Max(r, rc.X + rc.Width); b = Math.Max(b, rc.Y + rc.Height);
            }
            Marshal.StructureToPtr(new Native.RGNDATAHEADER
            {
                dwSize = head, iType = Native.RDH_RECTANGLES, nCount = rects.Count, nRgnSize = rects.Count * one,
                rcBound = new Native.RECT { Left = l, Top = t, Right = r, Bottom = b }
            }, buf, false);
            IntPtr p = buf + head;
            foreach (var rc in rects)
            {
                Marshal.StructureToPtr(new Native.RECT { Left = rc.X, Top = rc.Y, Right = rc.X + rc.Width, Bottom = rc.Y + rc.Height }, p, false);
                p += one;
            }
            return Native.ExtCreateRegion(IntPtr.Zero, (uint)bytes, buf);
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    // ---------------- Settings synchronization ----------------
    IslandAnim _lastAnim = Settings.Current.IslandAnim;
    MotionIntensity _lastIntensity = Settings.Current.MotionIntensity;
    double _lastEW = Settings.Current.ExpandedWidth, _lastEH = Settings.Current.ExpandedHeight;
    readonly DispatcherTimer _previewT = new() { Interval = TimeSpan.FromMilliseconds(2200) };
    readonly TextBlock _statsText = K.T("", 9.5, K.Muted);
    readonly Border _statsBox = new()
    {
        Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
        Margin = new Thickness(0, 0, 12, 8), Padding = new Thickness(6, 2, 6, 2), CornerRadius = new CornerRadius(7),
        Background = K.Hex("#E60F0F11"), IsHitTestVisible = false
    };
    bool _statsOn;

    /// <summary>Esc, Ctrl+K, Tab/setas na barra lateral. Enter/Espaço nos botões seguem o Button nativo.</summary>
    void OnWindowKey(KeyEventArgs e)
    {
        if (_palette.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape) { ClosePalette(); e.Handled = true; }
            return;                                        // o resto é tratado pela caixa de busca
        }
        if (_st == St.Banner && Replying) { if (e.Key == Key.Escape) { CloseBanner(); e.Handled = true; } return; }
        if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { TogglePalette(); e.Handled = true; return; }
        // Esc: primeiro sai do campo de texto (o editor de notas devolve o atalho da ilha ao perder o foco),
        // depois sim fecha a ilha. Antes, Esc no meio de uma anotação recolhia a ilha inteira.
        if (_st == St.Expanded && CurrentPage() is FocusPage { IsPickerOpen: true }
            && e.Key is Key.Escape or Key.Tab or Key.Up or Key.Down or Key.Left or Key.Right) return;
        if (e.Key == Key.Escape && _st == St.Expanded && CurrentPage() is HomePage { Editing: true } home) { home.StepBack(); RestAfterHomeEdit(home); e.Handled = true; return; }
        // Editando os widgets, Tab e setas andam entre os botões: trocar de página encerraria a edição.
        if (_st == St.Expanded && CurrentPage() is HomePage { Editing: true }
            && e.Key is Key.Tab or Key.Up or Key.Down or Key.PageUp or Key.PageDown) return;
        if (e.Key == Key.Escape && _st == St.Expanded && !S.PinIsland && !TypingInText(e.OriginalSource)) { Collapse(); e.Handled = true; return; }
        if (_st != St.Expanded) return;
        // Quem está escrevendo manda: dentro de um campo de texto (notas, tarefas, agenda) as setas, Tab e PageUp
        // movem o cursor e o texto. Antes, este atalho global da barra lateral "engolia" as setas do editor.
        if (TypingInText(e.OriginalSource)) return;
        // Controles que consomem ↑/↓ (minutos/segundos do Timer): o atalho de trocar de página não age neles.
        if (e.Key is Key.Up or Key.Down or Key.PageUp or Key.PageDown && (OwnsArrows(Keyboard.FocusedElement) || OwnsArrows(e.OriginalSource))) return;
        // Modo de edição: ↑/↓ no ícone em foco movem o ícone na barra, como nas listas de Configurações. Sem foco na
        // barra, as setas continuam trocando de página como sempre.
        if (_edit && (e.Key is Key.Up or Key.Down))
        {
            var id = _navBtns.FirstOrDefault(kv => ReferenceEquals(kv.Value, Keyboard.FocusedElement)).Key;
            if (id != null)
            {
                NavMove(id, e.Key == Key.Up ? -1 : +1);    // o `Commit` já remonta a barra
                if (_navBtns.TryGetValue(id, out var again)) again.Focus();
                e.Handled = true;
                return;
            }
        }
        if (e.Key is Key.Tab or Key.Down or Key.Up or Key.PageDown or Key.PageUp)
        {
            bool back = e.Key is Key.Up or Key.PageUp || e.Key == Key.Tab && (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            StepPage(back ? -1 : 1);
            e.Handled = true;
        }
    }

    /// <summary>
    /// O evento de teclado nasceu dentro de um campo de texto? Olha a origem, o foco de teclado e o foco
    /// lógico. Com WS_EX_NOACTIVATE o Windows pode manter o teclado na janela enquanto o editor continua sendo
    /// o dono do texto: só o foco de teclado não bastava, e as setas de uma nota longa caíam na barra lateral.
    /// </summary>
    bool TypingInText(object? source)
    {
        if (TextBoxOf(source) != null) return true;
        if (TextBoxOf(Keyboard.FocusedElement) != null) return true;
        if (TextBoxOf(FocusManager.GetFocusedElement(this)) != null) return true;
        return false;
    }

    static System.Windows.Controls.Primitives.TextBoxBase? TextBoxOf(object? o) =>
        o is DependencyObject d ? FindParent<System.Windows.Controls.Primitives.TextBoxBase>(d) : null;

    static bool OwnsArrows(object? o) => o is DependencyObject d && FK.GetOwnsArrows(d);

    void StepPage(int delta)
    {
        var ids = Modules.Order().Where(S.IsOn).Where(id => _navBtns.ContainsKey(id)).ToList();
        if (ids.Count == 0 || _pageId == null) return;
        int i = ids.IndexOf(_pageId);
        int j = ((i < 0 ? 0 : i) + delta + ids.Count) % ids.Count;
        EnableKeyboard();
        ShowPage(ids[j]);
        if (_navBtns.TryGetValue(ids[j], out var b)) b.Focus();
    }

    // ================= Ordem dos ícones da barra =================

    /// <summary>Mesmo gesto e mesmas palavras das listas de Configurações: arrastar reordena, o teclado também.</summary>
    static readonly DragGroup NavDrag = new("TzOrbity.Nav", Modules.Order, Modules.Commit, NavMoveTo,
        NavMove, "acima", "abaixo", "o topo");

    /// <summary>Ids que a barra mostra: só os módulos ligados, na ordem escolhida.</summary>
    static List<string> NavVisible() => Modules.Order().Where(S.IsOn).ToList();

    /// <summary>
    /// Destino do arraste na barra. O índice vem dos ícones desenhados (só os ligados), mas a ordem gravada inclui os
    /// desligados — o ícone entra logo depois do vizinho visível que fica acima dele, e quem está desligado não anda.
    /// A gravação é a mesma das outras listas (`Modules.Commit`); o que o arraste adia é a chamada em si, não o
    /// caminho — `DragList` só chama isto depois que o evento de drop terminou.
    /// </summary>
    static void NavMoveTo(string id, int at)
    {
        var vis = NavVisible();
        int i = vis.IndexOf(id);
        if (i < 0) return;
        if (at > i) at--;                            // o próprio ícone ainda conta na lista durante o arraste
        vis.RemoveAt(i);
        int slot = Math.Clamp(at, 0, vis.Count);
        vis.Insert(slot, id);
        string? prev = slot > 0 ? vis[slot - 1] : null;
        var full = Modules.Order().ToList();
        full.Remove(id);
        full.Insert(prev == null ? 0 : full.IndexOf(prev) + 1, id);
        if (full.SequenceEqual(Modules.Order())) return;   // soltar no mesmo lugar não grava nem remonta
        Modules.Commit(full);
    }

    /// <summary>Teclado: troca com o vizinho visível, pulando os módulos desligados que não estão na barra.</summary>
    static void NavMove(string id, int step)
    {
        var vis = NavVisible();
        int i = vis.IndexOf(id), j = i + step;
        if (i < 0 || j < 0 || j >= vis.Count) return;
        NavMoveTo(id, step > 0 ? j + 1 : j);
    }

    /// <summary>Destino do arraste: a pílula do hover, em acento, no ícone vizinho.</summary>
    static void MarkNav(UIElement el, bool hot)
    {
        var btn = el as Button ?? (el as Panel)?.Children.OfType<Button>().FirstOrDefault();
        if (btn == null) return;
        if (!hot) { btn.Background = Brushes.Transparent; return; }
        var c = ((SolidColorBrush)K.Accent).Color;
        btn.Background = new SolidColorBrush(Color.FromArgb(56, c.R, c.G, c.B));
    }

    /// <summary>
    /// Desfaz o último arraste de ícone. Nos cartões o modo de edição cancela com Esc porque o gesto ainda existe;
    /// aqui ele já terminou, então a volta precisa de um botão.
    /// </summary>
    void UndoNav()
    {
        if (_navBefore == null) return;
        Modules.Commit(_navBefore);      // já remonta a barra
        ClearNavUndo();
    }

    /// <summary>Sem ordem guardada e sem o botão à vista: o estado de repouso do Desfazer da barra.</summary>
    void ClearNavUndo()
    {
        _navBefore = null;
        if (_undoNav != null) _undoNav.Visibility = Visibility.Collapsed;
    }

    /// <summary>Modo economia: tique mais espaçado, sem espectro/HUD (as animações continuam normais).</summary>
    void ApplyEco()
    {
        if (Eco.Active)
        {
            _statsOn = false;
            _statsBox.Visibility = Visibility.Collapsed;
        }
        SyncMiniSpectrum();
        ScheduleTick();
    }

    /// <summary>Modo jogo: corta os enfeites visuais na partida e devolve tudo, sem pressa, ao sair.</summary>
    void OnGameChanged()
    {
        SyncGlassTimer();
        UpdateTopEyes();
        if (Game.Active)
        {
            if (Game.QuietAnimations || Game.HideEyes) StopBlink();
            if (Game.QuietAnimations) ApplyEco(); else ScheduleTick();   // pausar serviços espaça o tique
            return;
        }
        ResetEyesSchedule(force: true);
        Hub.EvaluateDnd();          // avisos segurados durante a partida viram um resumo
        RefreshMini();              // retoma o espectro da pílula, se houver mídia
        ApplyEco();
    }

    /// <summary>Abre a ilha sozinha e fecha depois de um instante, para mostrar o estilo de animação escolhido.</summary>
    void PreviewAnim()
    {
        if (_noExpand || !S.Animations) return;
        _previewT.Stop();
        if (_st != St.Expanded) Expand();
        _previewT.Start();
    }

    /// <summary>Reagenda os olhos quando o interruptor ou a frequência muda (e para a expressão se foram desligados).</summary>
    void ResetEyesSchedule(bool force = false)
    {
        UpdateTopEyes();
        if (!force && _eyesSchedOn == S.EyesEnabled && _eyesSchedFreq == S.EyesFrequency) return;   // outro ajuste de comportamento não adia a piscada
        _eyesSchedOn = S.EyesEnabled;
        _eyesSchedFreq = S.EyesFrequency;
        if (!S.EyesEnabled) StopBlink();
        NextBlinkAt();
        ScheduleTick();
    }

    bool _coverColorOn = Settings.Current.DynamicCoverColor;

    void OnSettingsChanged(SettingsChange kind)
    {
        // Granular: arrastar um slider de tamanho não reconstrói a barra nem mata animações.
        if ((kind & SettingsChange.Motion) != 0 && (S.IslandAnim != _lastAnim || S.MotionIntensity != _lastIntensity))
        {
            _lastAnim = S.IslandAnim;
            _lastIntensity = S.MotionIntensity;
            _layAnim = null;
            Dispatcher.InvokeAsync(PreviewAnim, DispatcherPriority.Background);
        }
        if (S.DynamicCoverColor != _coverColorOn)
        {
            // A cor da capa só era recalculada na faixa seguinte.
            _coverColorOn = S.DynamicCoverColor;
            Svc.Media.RefreshAccent();
            ApplyAccent();
        }
        // Só serviços leem: a ilha não se refaz. A faixa recolhida ainda lê agenda e download.
        if ((kind & ~SettingsChange.Service) == 0) { RefreshMini(); return; }
        StartHop();              // antes do layout novo: a ilha sai de onde está
        if ((kind & (SettingsChange.Layout | SettingsChange.Look | SettingsChange.Behavior)) != 0) ApplySettings();
        if ((kind & (SettingsChange.Layout | SettingsChange.Behavior)) != 0) Place();
        if ((kind & SettingsChange.Behavior) != 0) { CheckFullscreen(); ResetEyesSchedule(); }
        if ((kind & SettingsChange.Modules) != 0)
        {
            // Encerra a página antes de reconstruir a barra e trocar seu identificador.
            if (_pageId != null && !S.IsOn(_pageId))
            {
                var next = Modules.Order().FirstOrDefault(S.IsOn);
                if (next != null) ShowPage(next, false);
                else
                {
                    if (_pageActive && CurrentPage() is { } open) PageHidden(_pageId!, open);
                    HideGuests();
                    _pageHost.Children.Clear(); _pageId = null; _pageActive = false;
                }
            }
            if (!S.IsOn("mirror"))
            {
                if (_pages.GetValueOrDefault("mirror") is MirrorPage mirror) mirror.DisconnectAndCloseFullscreen();
                if (Svc.Camera.Requested) _ = Svc.Camera.StopAsync();
            }
            if (!S.IsOn("orb") && _pages.GetValueOrDefault("orb") is OrbPage orb) PageHidden("orb", orb);     // o serviço para sozinho
            BuildNav();
            if (_st == St.Expanded && !_pageActive && _pageId is { } restored)
            {
                ShowPage(restored, false);
                if (CurrentPage() is { } page) { _pageActive = true; PageShown(_pageId!, page); SyncGuests(); }
            }
        }
        if ((kind & (SettingsChange.Behavior | SettingsChange.Modules)) != 0) RegisterHotkeys();
        if ((kind & SettingsChange.Behavior) != 0)
        {
            if (S.PinIsland && !_noExpand && _st == St.Collapsed) Expand();
            else if (!S.PinIsland && _st == St.Expanded && !KeepOpen && !CursorOnIsland()) ArmCollapse();
        }
        SetState(_st);          // retarget, nunca snap
        if ((kind & SettingsChange.Layout) != 0) RetargetSize();
        RefreshMini();
    }

    /// <summary>
    /// Largura/altura/raio do corpo da ilha são molas alimentadas só por SetState, que sai cedo quando o estado não muda:
    /// mexer nas dimensões nas Configurações só redimensionava o conteúdo da pílula. Aqui o corpo recebe o novo alvo,
    /// e ao mudar as dimensões expandidas a ilha abre sozinha como prévia (fecha depois, como no preview de animação).
    /// </summary>
    void RetargetSize()
    {
        bool expChanged = S.ExpandedWidth != _lastEW || S.ExpandedHeight != _lastEH;
        _lastEW = S.ExpandedWidth; _lastEH = S.ExpandedHeight;
        bool opened = false;
        if (expChanged && !_noExpand && _st == St.Collapsed) { Expand(); opened = true; }   // SetState já aponta para o tamanho novo, com o perfil de animação escolhido
        if (!opened)
        {
            var (w, h, r) = Target(_st);
            if (S.Animations) { _w.To(w, 0, 620, 46); _h.To(h, 0, 620, 46); _r.To(r, 0, 620, 46); }
            else { _w.Snap(w); _h.Snap(h); _r.Snap(r); }
        }
        Frame();
        _loop.Kick();
        if (expChanged && _st == St.Expanded) { _previewT.Stop(); _previewT.Start(); }
    }

    void ApplySettings()
    {
        double bannerW = BannerWidth;
        // O corpo continua CENTRADO na tela (a pílula recolhida e a posição de sempre não mudam); a cápsula da barra
        // é que se pendura à direita, no espaço que o canvas já reserva para ela (ver CanvasWidth).
        _island.Margin = new Thickness(0, BodyTop, 0, 0);
        // Clássico: os "ombros" côncavos comem ~11 px de cada lado do corpo da ilha; o conteúdo precisa respeitar isso
        // (antes os ícones ficavam colados na borda). No modo flutuante nada muda.
        _exp.Width = PageWidth - 2 * Ear; _exp.Height = PageHeight;
        _mini.Width = Math.Max(1, CollapsedWidthNow - 2 * MiniEar); _mini.Height = S.CollapsedHeight;
        _banner.Width = bannerW - 2 * Ear;
        FitPill();
        PlaceTray();
        // A barra não mora mais dentro do corpo: o conteúdo usa a ilha inteira, com as duas margens iguais.
        // Margens iguais nos quatro lados (a grade do Início soma +4 no topo, ver CardBoard): os cartões ficam
        // quase encostados na borda, como na referência.
        UpdateTopEyes();
        _navHost.Margin = new Thickness(0, 10, 0, 10);
        PlaceRail();
        SyncGlassFrame();
        ApplyLook();
        if (S.Fullscreen != FullscreenMode.Hide) Visibility = Visibility.Visible;
        SyncMotionPause();
        _shadowStage.Visibility = S.WindowShadow ? Visibility.Visible : Visibility.Collapsed;
        // Trocar o formato com a ilha parada não gera quadro nenhum (SetState sai cedo quando o estado é o mesmo),
        // e o recorte/borda ficavam com a silhueta do estilo anterior: um contorno de notch sobrando em volta da pílula.
        // Uma passada de geometria aqui reaplica clip, borda e região na hora. O canvas vem antes porque o
        // tamanho da janela depende do estado (ver ResizeCanvas).
        ResizeCanvas();
        Frame();
        UpdateRegion();          // o topo (Flutuante) e o raio podem mudar sem a caixa mudar
    }

    void ApplyLook()
    {
        // Cada tema é um MATERIAL, não um degrau do mesmo vidro. A opacidade continua sendo o peso do tint de cada
        // material, mas cada um tem piso, teto, brilho, borda e desfoque próprios — antes, em 100%, o Liquid Glass
        // ficava idêntico ao Dark Glass e este ao Solid Black, e os três temas pareciam um só.
        //   Liquid Glass  vidro claro: gradiente luminoso, reflexo forte no topo, desfoque amplo.
        //   Dark Glass    vidro fumê: tint quase chapado e bem mais denso, reflexo discreto, desfoque curto.
        //   Solid Black   opaco: sem captura, sem reflexo, preto de sistema.
        // O peso do tint (Opacity de _tint) sai de ToneFor; os pincéis daqui são opacos e congelados.
        bool glass = S.Look != IslandLook.SolidBlack && S.BlurAmount > 0;
        _backdrop.Visibility = glass ? Visibility.Visible : Visibility.Collapsed;
        // Liquid é vidro mais fino = borrão mais largo; Dark é fumê = borrão mais curto sobre um tint mais pesado.
        // O raio é aplicado no bitmap da captura (ApplyGlassBlur), não num efeito vivo no Image.
        switch (S.Look)
        {
            case IslandLook.SolidBlack:
                // Um tom abaixo do BgColor para o tema opaco ser o mais profundo dos três (antes ele ficava mais claro
                // que o Dark Glass e parecia não ser o "preto sólido"). Continua sem #000 para o texto não "irradiar".
                // A referência tem o wallpaper luzindo através do vidro: aqui a aproximação é um pincel congelado
                // (violeta no alto, lima apagada na base) em vez de captura de tela — custo zero por quadro.
                _tint.Fill = SolidTint;
                _sheen.Visibility = Visibility.Collapsed;
                _outline.Stroke = Rim(18);
                break;
            case IslandLook.DarkGlass:
                _tint.Fill = DarkTint;
                _sheen.Fill = new LinearGradientBrush(Color.FromArgb(14, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90);
                _sheen.VerticalAlignment = VerticalAlignment.Top; _sheen.Height = 34; _sheen.Visibility = Visibility.Visible;
                _outline.Stroke = Rim(26);
                break;
            default:
                _tint.Fill = LiquidTint;
                _sheen.Fill = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(52, 255, 255, 255), 0),
                        new GradientStop(Color.FromArgb(16, 255, 255, 255), 0.45),
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 1)
                    }, 90);
                _sheen.VerticalAlignment = VerticalAlignment.Top; _sheen.Height = 64; _sheen.Visibility = Visibility.Visible;
                _outline.Stroke = SpecularRim(72);
                break;
        }
        _innerRim.Visibility = glass ? Visibility.Visible : Visibility.Collapsed;
        ApplyGlassTone();
        SyncGlassTimer();
        ApplyGlassBlur();
    }

    /// <summary>Fundo do tema opaco: quase preto com o sopro de luz da referência (violeta no alto, lima na base).</summary>
    internal static readonly Brush SolidTint = MakeSolidTint();

    /// <summary>Tint do Dark Glass: fumê chapado. A cobertura vem de <see cref="ToneFor"/>.</summary>
    internal static readonly Brush DarkTint = MakeDarkTint();
    /// <summary>Tint do Liquid Glass: o degradê é só de cor. Com um alfa por parada, o topo cobria a metade da base e o
    /// título ficava lavado sobre uma janela clara.</summary>
    internal static readonly Brush LiquidTint = MakeLiquidTint();

    static Brush MakeDarkTint()
    {
        var b = new SolidColorBrush(Color.FromRgb(6, 6, 8));
        b.Freeze();
        return b;
    }

    static Brush MakeLiquidTint()
    {
        var g = new LinearGradientBrush(new GradientStopCollection
        {
            new GradientStop(Color.FromRgb(28, 30, 36), 0),
            new GradientStop(Color.FromRgb(12, 13, 16), 0.55),
            new GradientStop(Color.FromRgb(4, 5, 8), 1)
        }, 90);
        g.Freeze();
        return g;
    }

    static Brush MakeSolidTint()
    {
        var g = new LinearGradientBrush(new GradientStopCollection
        {
            new GradientStop(Color.FromRgb(0x0B, 0x0A, 0x12), 0),
            new GradientStop(K.BgColor, 0.42),
            new GradientStop(Color.FromRgb(0x09, 0x0C, 0x06), 1)
        }, 125);
        g.Freeze();
        return g;
    }

    /// <summary>Realce de cor do fundo no Liquid Glass (1 = sem mudança).</summary>
    const double LiquidSaturation = 1.35;

    /// <summary>Borda do Liquid Glass: realce especular no canto superior esquerdo, fraco no meio e suave na base direita.</summary>
    internal static Brush SpecularRim(byte alpha) => new LinearGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(alpha, 255, 255, 255), 0),
            new GradientStop(Color.FromArgb((byte)(alpha * 0.12), 255, 255, 255), 0.32),
            new GradientStop(Color.FromArgb((byte)(alpha * 0.2), 255, 255, 255), 0.72),
            new GradientStop(Color.FromArgb((byte)(alpha * 0.5), 255, 255, 255), 1)
        }, new Point(0, 0), new Point(1, 1));

    /// <summary>Borda de vidro: o mesmo degradê de sempre, com a intensidade de cada tema.</summary>
    internal static Brush Rim(byte alpha) => new LinearGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(alpha, 255, 255, 255), 0),
            new GradientStop(Color.FromArgb((byte)(alpha * 0.2), 255, 255, 255), 0.55),
            new GradientStop(Color.FromArgb((byte)(alpha * 0.55), 255, 255, 255), 1)
        }, 90);

    /// <summary>Brilho interno do vidro (luz entrando pela borda superior esquerda), estático e congelado.</summary>
    static readonly Brush InnerRimBrush = MakeInnerRim();

    static Brush MakeInnerRim()
    {
        var b = new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(150, 255, 255, 255), 0),
                new GradientStop(Color.FromArgb(34, 255, 255, 255), 0.38),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.62),
                new GradientStop(Color.FromArgb(78, 255, 255, 255), 1)
            }, new Point(0, 0), new Point(1, 1));
        b.Freeze();
        return b;
    }

    /// <summary>Pesos do vidro (opacidades de tint/reflexo/foto/borda interna) em função da luminância do fundo.</summary>
    internal readonly record struct GlassTone(double Tint, double Backdrop, double Sheen, double Rim);

    /// <summary>
    /// A opacidade escolhida dá a cobertura mínima do tema e o brilho máximo que o vidro pode ter. Sobre fundo escuro vale a
    /// cobertura; sobre fundo claro ela sobe só o que falta para ficar abaixo desse teto. Assim o mesmo valor parece igual
    /// sobre um editor preto e sobre uma página branca, e o texto claro continua legível.
    /// A foto é sempre opaca: a fresta de 4 a 6% deixava ler, nítido, o texto da janela de trás.
    /// </summary>
    internal static GlassTone ToneFor(IslandLook look, double opacity, double luminance)
    {
        if (look == IslandLook.SolidBlack) return new GlassTone(1, 1, 1, 0);
        double a = Math.Clamp(opacity, 0.01, 1), l = Math.Clamp(luminance, 0, 1);
        bool dark = look == IslandLook.DarkGlass;
        double cover = dark ? 0.40 + 0.56 * a : 0.12 + 0.72 * a;       // mínimo do tema
        double ceiling = dark ? 0.40 - 0.33 * a : 0.48 - 0.28 * a;     // luminância máxima do vidro pronto
        double tint = dark ? 0.025 : 0.05;                             // luminância do próprio tint
        if (l > ceiling) cover = Math.Max(cover, (l - ceiling) / (l - tint));
        // O reflexo é luz somada em cima: num fundo que já é claro ele só lavaria o topo.
        double sheen = (dark ? 0.90 : 0.95) - 0.45 * l;
        return new GlassTone(cover, 1, sheen, (dark ? 0.72 : 0.76) + (dark ? 0.28 : 0.24) * l);
    }

    /// <summary>Luminância suposta enquanto não há foto do que está atrás.</summary>
    internal const double UnknownLuminance = 0.25;

    /// <summary>Histerese de 0,02 na luminância medida: o fundo mudando devagar não pisca o peso do tint.</summary>
    internal static double BlendLuminance(double previous, double sample)
        => Math.Abs(sample - previous) < 0.02 ? previous : Math.Clamp(sample, 0, 1);

    double _glassLum = UnknownLuminance;
    void ApplyGlassTone()
    {
        var t = ToneFor(S.Look, S.Opacity, _glassLum);
        _tint.Opacity = t.Tint;
        _backdrop.Opacity = t.Backdrop;
        _sheen.Opacity = t.Sheen;
        _innerRim.Opacity = t.Rim;
        SyncRailMaterial();
        SyncTrayMaterial();
    }

    /// <summary>
    /// Vidro sobre a linha de título. A captura de fundo já é desfocada, mas atrás dela pode estar o nome/marca de um
    /// app exatamente na altura de "Início · qua., 30 set" — e ele aparecia legível através do vidro. Esta faixa repete
    /// a MESMA captura com um desfoque muito mais forte: expandida, cobre só o topo (a linha do cabeçalho) com um
    /// degrade no fim; recolhida, cobre a pílula inteira. A intensidade acompanha a opção do usuário (sem desfoque = sem
    /// faixa) e só existe nos temas de vidro.
    /// </summary>
    void UpdateHeaderFrost()
    {
        bool on = S.Look != IslandLook.SolidBlack && S.BlurAmount > 0 && _backdrop.Source != null;
        _headerFrost.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on) return;
        double h = _st switch { St.Expanded => 46, St.Banner => BannerHeight, _ => S.CollapsedHeight };
        double fade = _st == St.Expanded ? 14 : 0;
        _headerFrost.Height = h;
        _headerFrost.OpacityMask = fade > 0
            ? new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(Colors.Black, 0),
                new GradientStop(Colors.Black, 1 - fade / h),
                new GradientStop(Color.FromArgb(0, 0, 0, 0), 1)
            }, 90)
            : null;
        _headerBlur.Width = PageWidth + GlassPad * 2;
        _headerBlur.Height = HeaderBand;
    }

    void BuildNav()
    {
        _hoverSprings.Clear();
        _nav.Children.Clear(); _navBtns.Clear(); _navBrush.Clear(); _navScale.Clear(); _navCenter.Clear();
        _lastLensC = double.NaN;             // barra nova: os ícones precisam ser pintados no próximo quadro
        var order = Modules.Order().ToList();     // ordem escolhida pelo usuário (Configurações > Módulos)
        foreach (var m in Modules.All.Where(m => S.IsOn(m.Id)).OrderBy(m => order.IndexOf(m.Id)))
        {
            var id = m.Id;
            // Botão do MESMO tamanho/raio da gota: o realce de hover coincide com ela e não vaza nos cantos.
            var b = K.IconBtn(m.Glyph, m.Title, () => ShowPage(id), 15, LensW, LensH);
            b.Tag = new CornerRadius(11); b.Margin = new Thickness(0, 2, 0, 2);
            var ink = new SolidColorBrush(((SolidColorBrush)K.Dim).Color);      // no vidro, o cinza de rótulo sumia sobre fundo claro
            var sc = new ScaleTransform(1, 1);
            if (id == "ai") { var sp = Brand.Sparkle(RailIcon, ink); sp.Fill = ink; b.Content = sp; }   // faísca de IA no lugar do texto "AI"
            else b.Content = Ico.Module(id, RailIcon, ink, RailInk);
            if (b.Content is FrameworkElement ce) { ce.RenderTransformOrigin = new Point(0.5, 0.5); ce.RenderTransform = sc; }
            _navBrush[id] = ink; _navScale[id] = sc;
            _navBtns[id] = b;
            FrameworkElement shown = b;
            if (id == "inbox")
            {
                (_badgeBox.Parent as Panel)?.Children.Remove(_badgeBox);
                var host = new Grid(); host.Children.Add(b); host.Children.Add(_badgeBox);
                shown = host;
            }
            _nav.Children.Add(shown);
            if (_edit) DragList.DragSource(shown, NavDrag, id);   // o ícone muda de lugar no modo de edição
        }
        _navFoot.Children.Clear();
        // As Configurações abrem pela engrenagem no topo da página. Com todos os módulos desligados não há página
        // nem topo: só nesse caso a engrenagem fica na barra, para a ilha não virar um beco sem saída.
        if (_nav.Children.Count == 0)
        {
            _navFoot.Children.Add(new Border { Height = 8, Background = Brushes.Transparent, IsHitTestVisible = false });
            var gear = K.IconBtn("\uE713", "Configurações", () => OpenSettings(), 14, LensW, LensH, K.Label);
            gear.Tag = new CornerRadius(11);
            gear.Content = NewsDot.On(Ico.Make("gear", RailIcon, K.Dim, RailInk), gear);
            _navFoot.Children.Add(gear);
        }
        // A altura da cápsula segue a lista montada (poucos módulos = barra curta) e ela fica centrada na ilha.
        // A região do mouse acompanha: sem isso, a área da barra antiga continuava engolindo cliques abaixo dela.
        PlaceRail();
        UpdateRegion();
        if (_pageId == null || !_navBtns.ContainsKey(_pageId)) _pageId = _navBtns.Keys.FirstOrDefault();
        LendEyes();
        FitPage(false);
        UpdateBadge();
        Dispatcher.InvokeAsync(() => MoveDot(), DispatcherPriority.Loaded);
    }

    /// <summary>Quando há mais seções do que cabem na altura, as bordas da barra esmaecem (indicando que dá para rolar).</summary>
    /// <summary>
    /// Quanto um ícone aparece perto do corte da lista: 0 encostado nele, 1 a partir de 20 DIP. Só esmaece o lado que tem
    /// mais ícones escondidos.
    /// </summary>
    internal static double NavFade(double center, double viewport, double offset, double hidden)
    {
        double fade = 1, y = center - offset;
        if (offset > 0.5) fade = Math.Min(fade, (y - 4) / 16);
        if (offset < hidden - 0.5) fade = Math.Min(fade, (viewport - y - 4) / 16);
        return Math.Clamp(fade, 0, 1);
    }

    /// <summary>
    /// Os ícones do fim da lista somem aos poucos, na própria tinta. Com OpacityMask a barra inteira passava por uma imagem
    /// intermediária reamostrada: todo traço ganhava uma cópia no pixel vizinho e os ícones saíam borrados.
    /// </summary>
    void UpdateNavFade()
    {
        if (_navScroll == null) return;
        double h = _navScroll.ActualHeight, off = _navScroll.VerticalOffset, max = _navScroll.ScrollableHeight;
        double At(double center) => h > 0 ? NavFade(center, h, off, max) : 1;
        foreach (var (id, center) in _navCenter)
            if (_navBrush.TryGetValue(id, out var ink)) ink.Opacity = At(center);
        _badgeBox.Opacity = _navCenter.TryGetValue("inbox", out double mail) ? At(mail) : 1;
        _drop.Opacity = _drop.Placed ? At(_drop.Head + LensH / 2) : 1;
    }

    void UpdateBadge()
    {
        int n = Hub.Inbox.Count;
        string txt = n > 99 ? "99+" : n.ToString();
        bool changed = _badge.Text != txt;
        _badge.Text = txt;
        _badgeBox.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (changed && n > 0 && S.Animations)
        {
            var sc = (ScaleTransform)_badgeBox.RenderTransform;
            MotionEngine.Jump(sc, ScaleTransform.ScaleXProperty, 1.45);
            MotionEngine.Jump(sc, ScaleTransform.ScaleYProperty, 1.45);
            MotionEngine.To(sc, ScaleTransform.ScaleXProperty, 1, Tz.Springs.Sheet);
            MotionEngine.To(sc, ScaleTransform.ScaleYProperty, 1, Tz.Springs.Sheet);
        }
    }

    internal void OpenSettings() => OpenSettings(null);
    /// <summary>Abre os Ajustes, opcionalmente numa página (ids de <c>SettingsWindow.PageIds</c>).</summary>
    internal void OpenSettings(string? page) => SettingsWindow.ShowSingle(page).Activate();

    internal static string NavId(string id) => id == "files" ? "clipboard" : id;

    /// <summary>Instrumentação do harness <c>--pages</c>: (id, fase: ctor/shown/hidden/fit, ms). Nulo em uso normal.</summary>
    internal static Action<string, string, double>? PageTimed;
    /// <summary>Instrumentação do harness <c>--fault</c>: id de página e fase ("ctor", "shown", "hidden") que lança. Nulo em uso normal.</summary>
    internal static string? FaultPage;
    internal static string? FaultPhase;
    static void Fault(string phase, string id)
    {
        if (FaultPage is not null && NavId(id) == NavId(FaultPage) && (FaultPhase ?? "ctor") == phase)
            throw new InvalidOperationException($"falha simulada ({phase}) na página {id}");
    }
    static long PageClock() => PageTimed != null ? Stopwatch.GetTimestamp() : 0;
    static void PageElapsed(string id, string phase, long t0)
    {
        if (PageTimed is { } cb && t0 != 0)
            cb(id, phase, (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
    }

    // ---------------- Pages ----------------
    IPage? Make(string id)
    {
        Fault("ctor", id);
        return id switch
        {
            "home" => new HomePage(), "media" => new MediaPage(), "focus" => new FocusPage(), "ambience" => new AmbiencePage(), "inbox" => new InboxPage(), "productivity" => new ProductivityPage(), "mixer" => new MixerPage(),
            "clipboard" => new ShelfPage(),
            "system" => new SystemPage(), "ai" => new AiPage(), "mirror" => new MirrorPage(), "orb" => new OrbPage(),
            _ => null
        };
    }

    IPage? GetPage(string id)
    {
        id = NavId(id);
        if (_pages.TryGetValue(id, out var p)) return p;
        if (_failedPages.Contains(id)) return null;
        long t0 = PageClock();
        IPage? np = null;
        // Um módulo defeituoso não pode derrubar a ilha nem esconder os outros: a página que lança fica de fora,
        // o erro vai para o log e o Diagnóstico, e o usuário recebe um aviso único.
        if (!Isolate.Run("página " + id, () => np = Make(id)))
        {
            _failedPages.Add(id);
            try
            {
                Hub.Notify("TzOrbity", "Módulo indisponível",
                    $"Não foi possível abrir {Modules.Title(id)}. Configurações → Diagnóstico mostra o erro.",
                    important: true, bypassDnd: true);
            }
            catch (Exception e) { Log.Write(e); }   // o aviso nunca pode escapar do isolamento da página
            return null;
        }
        if (np == null) return null;
        PageElapsed(id, "ctor", t0);
        np.View.RenderTransform = new TranslateTransform();
        _pages[id] = np;
        return np;
    }

    internal static void PageShown(string id, IPage page) =>
        Isolate.Run(page.GetType().Name + " (mostrar)", () => { Fault("shown", id); page.Shown(); });
    internal static void PageHidden(string id, IPage page) =>
        Isolate.Run(page.GetType().Name + " (ocultar)", () => { Fault("hidden", id); page.Hidden(); });

    /// <summary>
    /// Etapa 4 — matched geometry: o ícone da faixa da pílula não pisca e some; ele viaja até o herói da página
    /// (o tempo, até a página Foco) e o herói aparece na chegada. A geometria vem do layout real; se algo
    /// não puder ser medido, nada acontece e a transição segue exatamente como antes.
    /// </summary>
    void CarryFromMini(IPage page)
    {
        if (page is not PageBase pb || pb.Hero is not FrameworkElement hero) return;
        if (_live is Live.Media or Live.Both) return;
        if (_miniLive.Opacity < 0.4) return;                 // a pílula precisa estar visível: é dela que se parte
        FrameworkElement? from = _live switch
        {
            Live.Timer => _tText,
            _ => null
        };
        if (from is null || from.ActualWidth < 1 || from.ActualHeight < 1) return;
        Matched.Carry(_carry, from, hero, K.CardStrong, 15, Tz.Delays.PageIn + 0.09, round: false);
    }

    void RevealNav()
    {
        var items = _nav.Children.OfType<FrameworkElement>().Concat(_navFoot.Children.OfType<FrameworkElement>()).ToList();
        var active = _pageId != null && _navBtns.TryGetValue(_pageId, out var b) ? b : null;
        // O Inbox fica dentro de um Grid com o contador.
        int at = Math.Max(0, items.FindIndex(el => el == active || el is Panel p && active != null && p.Children.Contains(active)));
        // Sem deslocamento vertical: mover os ícones em Y invalidava os centros que a gota usa (C7).
        for (int i = 0; i < items.Count; i++) Motion.Reveal(items[i], 0.12 + Math.Abs(i - at) * 0.025, 0, 0.9);
    }

    void FitPage(bool animate)
    {
        double w = PageWidth, h = PageHeight;
        if (_exp.Width == w - 2 * Ear && _exp.Height == h) return;
        _exp.Width = w - 2 * Ear;
        _exp.Height = h;
        SyncGlassFrame();
        PlaceRail();
        PlaceTray();
        if (!RailOn) return;
        if (animate && S.Animations && !SystemMotion.Reduced)
        {
            _phase = Phase.Entering;
            _movingRail = true;
            if (Fluid) { _w.Glide(w); _h.Glide(h); }
            else
            {
                var p = AnimProfiles.Get(S.IslandAnim);
                _w.To(w, 0, p.WK, p.WC); _h.To(h, 0, p.HK, p.HC);
            }
        }
        else { _w.Snap(w); _h.Snap(h); }
        Frame();
        UpdateRegion();
        _loop.Kick();
        if (!animate && !RenderOnly) QueueGlassCapture();
    }

    /// <summary>Pulso discreto no ícone da barra (ex.: conteúdo copiado vai para a prateleira).</summary>
    public void PulseNav(string id)
    {
        if (S.Animate && !RenderOnly && _navBtns.TryGetValue(id, out var b)) Motion.Pulse(b);
    }

    public void ShowPage(string id, bool animate = true)
    {
        bool files = id == "files";
        id = NavId(id);
        if (!S.IsOn(id) || GetPage(id) is not IPage next) return;
        if (next is ShelfPage shelf) shelf.SelectTab(files ? 1 : 0);
        if (_pageId == id && _pageHost.Children.Contains(next.View)) { MoveDot(); return; }
        next.View.Visibility = Visibility.Visible;
        IPage? prev = _pageId != null && _pages.TryGetValue(_pageId, out var pp) && _pageHost.Children.Contains(pp.View) ? pp : null;
        long tHide = PageClock();
        if (prev != null && _pageActive) PageHidden(_pageId!, prev);
        PageElapsed(prev != null ? NavId(_pageId!) : id, "hidden", tHide);
        // Navegação rápida (Tab/setas): páginas que ainda estavam saindo não sobrevivem a esta troca. Antes cada
        // troca deixava a anterior no palco até a mola assentar; em sequência, duas ou três apareciam sobrepostas.
        foreach (var c in _pageHost.Children.OfType<FrameworkElement>().ToList())
        {
            if (c == next.View || (prev != null && c == prev.View)) continue;
            MotionEngine.Stop(c, UIElement.OpacityProperty);       // o callback da saída tira a página do palco
            Unstage(c);
        }
        if (_pageHost.Children.Contains(next.View))
        {
            // A página de destino ainda estava saindo (A → B → A): encerra a saída antes de reusá-la, senão ela
            // seria adicionada duas vezes (exceção) e a saída antiga removeria a página que acabou de entrar.
            MotionEngine.Stop(next.View, UIElement.OpacityProperty);
            Unstage(next.View);
        }
        var order = _navBtns.Keys.ToList();
        _dir = prev != null && order.IndexOf(id) < order.IndexOf(_pageId ?? id) ? -1 : 1;
        if (RailOn && !RenderOnly && PageWidth != PageSize(S, id, AvailableBody).w && Native.GetCursorPos(out var cursor))
        {
            var pos = PointFromScreen(new Point(cursor.X, cursor.Y));
            if (OnRail(pos)) { _railClick = pos; _collapseT.Stop(); }
        }
        EndCoverFlight();
        _pageId = id;
        LendEyes();
        bool glide = animate && S.Animate && (!RenderOnly || StressTransitions) && RailOn;
        var leaving = glide && prev?.View != next.View ? prev?.View : null;
        if (leaving != null) SendPageOut(leaving);
        double wasW = _exp.Width, wasH = _exp.Height;
        long tFit = PageClock();
        FitPage(animate);
        // O palco já tem a medida da página nova e é centrado: a que sai continua onde estava na tela.
        if (leaving != null && wasW > 0 && wasH > 0)
            leaving.Margin = new Thickness((_exp.Width - wasW) / 2, 0, (_exp.Width - wasW) / 2, _exp.Height - wasH);
        PageElapsed(id, "fit", tFit);
        if (!_pageHost.Children.Contains(next.View)) _pageHost.Children.Add(next.View);
        if (!glide && prev != null && prev.View != next.View)
        {
            MotionEngine.Stop(prev.View, UIElement.OpacityProperty);
            Unstage(prev.View);
        }
        // se esta página já estava ligada como "convidada" (um cartão dela mora na página anterior), não liga duas vezes
        long tShown = PageClock();
        if (_pageActive && !_guestOn.Remove(id)) PageShown(id, next);
        PageElapsed(id, "shown", tShown);

        // Troca de seção coordenada em todos os estilos: a página nova desliza na direção da barra, o fade entra
        // junto e os blocos chegam em cascata. As tracks são independentes: interromper no meio retargeta, sem saltar.
        if (glide)
        {
            double wait = prev != null ? Tz.Delays.PageIn : 0;
            MotionEngine.Jump(next.View, UIElement.OpacityProperty, 0);
            Motion.SetSlide(next.View, Tz.Dist.RevealY * _dir);
            MotionEngine.To(next.View, UIElement.OpacityProperty, 1, Tz.Springs.Fade, wait);
            Motion.SlideTo(next.View, 0, wait);
            // O contêiner já desliza. Os blocos entram sem somar outro deslocamento.
            Motion.RevealPage(next, wait, Tz.Delays.Wave, 0, 1);
        }
        else Motion.Rest(next.View, 1, 0);
        MoveDot();
        SyncGuests();
        _loop.Kick();
    }

    /// <summary>
    /// Saída curta da página anterior, na direção da troca. As páginas não têm fundo: ela some em ~100 ms, quase toda
    /// antes de a nova aparecer. O tamanho fica preso ao que era, para a troca de largura da ilha não remontá-la.
    /// </summary>
    void SendPageOut(FrameworkElement view)
    {
        view.Width = view.ActualWidth; view.Height = view.ActualHeight;
        view.IsHitTestVisible = false;
        Motion.SlideTo(view, -Tz.Dist.ExitY * _dir);
        MotionEngine.To(view, UIElement.OpacityProperty, 0, Tz.Springs.PageOut, 0, () => Unstage(view));
    }

    /// <summary>Tira a página do palco e desfaz o que a saída prendeu nela.</summary>
    void Unstage(FrameworkElement view)
    {
        _pageHost.Children.Remove(view);
        view.ClearValue(WidthProperty); view.ClearValue(HeightProperty);
        view.ClearValue(MarginProperty);
        view.ClearValue(IsHitTestVisibleProperty);
        Motion.Rest(view, 1, 0);
    }

    void FinishTransition()
    {
        // Não força mais o fim de uma transição em voo: cada página é encerrada no valor visual atual.
        var cur = CurrentPage()?.View;
        foreach (var c in _pageHost.Children.OfType<FrameworkElement>().ToList())
            if (c != cur)
            {
                MotionEngine.Stop(c, UIElement.OpacityProperty);
                Unstage(c);
            }
    }

    public void OpenPage(string id) { ShowPage(id, RailOn); Expand(); }

    internal void OpenFocus(int tab)
    {
        if (!S.IsOn("focus")) return;
        OpenPage("focus");
        if (CurrentPage() is FocusPage focus) focus.SelectTab(tab);
    }

    /// <summary>Abre a página Produtividade já numa aba ("notes", "tasks", "agenda", "shortcuts").</summary>
    public void OpenProductivity(string tab) { OpenPage("productivity"); if (GetPage("productivity") is ProductivityPage pp) pp.SelectTab(tab); }

    void MoveDot(bool instant = false)
    {
        if (_pageId == null || !_navBtns.TryGetValue(_pageId, out var b)) return;
        _nav.UpdateLayout();
        try
        {
            // Posição só de layout (sem RenderTransform): medir no meio de uma animação deixava a gota fora do lugar.
            // A entrada dos ícones agora não desloca em Y (só fade + escala), então os centros continuam válidos.
            double navY = VisualTreeHelper.GetOffset(_nav).Y;
            // soma os deslocamentos até a barra: o botão do Inbox fica dentro de um Grid (junto com o contador),
            // e o offset dele em relação a esse Grid é 0 — a gota ia parar no topo, em cima do Início.
            double CenterOf(FrameworkElement el)
            {
                double y = 0;
                for (DependencyObject d = el; d != null && d != _nav; d = VisualTreeHelper.GetParent(d))
                    if (d is Visual v) y += VisualTreeHelper.GetOffset(v).Y;
                return navY + y + el.ActualHeight / 2;
            }
            double y = CenterOf(b) - LensH / 2;
            foreach (var kv in _navBtns)
            {
                _navCenter[kv.Key] = CenterOf(kv.Value);
                System.Windows.Automation.AutomationProperties.SetItemStatus(kv.Value, kv.Value == b ? "Selecionado" : "");
            }
            // Os centros acabaram de ser (re)medidos: os ícones precisam ser repintados, mesmo que a gota já esteja
            // parada no lugar certo.
            _lastLensC = double.NaN;
            UpdateNavFade();
            // --shot: sem animar, a gota e os ícones ficam no estado final.
            _drop.To(y, S.Animate && !RenderOnly && !instant);
            PaintNavIcons();
            b.BringIntoView(new Rect(0, -LensH, b.ActualWidth, b.ActualHeight + LensH * 2));   // ativo sempre visível quando a barra rola
        }
        catch { }
    }

    /// <summary>
    /// Acende e cresce cada ícone conforme a gota passa por ele (tudo sincronizado com o movimento dela).
    /// Com a gota parada o resultado seria idêntico ao do quadro anterior: só itera quando ela anda de verdade.
    /// </summary>
    void PaintNavIcons()
    {
        double lensC = _drop.Head + LensH / 2;
        // IsNaN primeiro: depois de BuildNav (que grava NaN) a comparação com NaN é sempre falsa, e os ícones nunca
        // mais seriam pintados — a gota podia andar à vontade que o laço continuava pulando.
        if (!double.IsNaN(_lastLensC) && Math.Abs(lensC - _lastLensC) <= 0.05) return;
        _lastLensC = lensC;
        var off = ((SolidColorBrush)K.Dim).Color; var on = ((SolidColorBrush)K.Accent).Color;
        foreach (var kv in _navCenter)
        {
            double near = Math.Clamp(1 - Math.Abs(lensC - kv.Value) / (LensH * 0.85), 0, 1);
            if (_navBrush.TryGetValue(kv.Key, out var br)) br.Color = FK.Lerp(off, on, near);
            if (_navScale.TryGetValue(kv.Key, out var sc)) sc.ScaleX = sc.ScaleY = 1 + 0.09 * near + HoverBoost(kv.Key);
        }
    }

    // ---------------- State transitions ----------------
    // Com atividade ao vivo o horário fica no centro: a pílula ganha a largura que a faixa realmente pede.
    double CollapsedWidthNow => S.CollapsedWidth + _liveExtra;

    const double LiveEdgeInset = 10;   // margem lateral da faixa (ver LayoutLive)
    const double LiveClockGap = 8;     // respiro entre o horário e o lado mais largo da faixa
    const double LiveTitleGap = 7;     // respiro entre o ícone da agenda e o título

    /// <summary>Teto da pílula recolhida: nunca passa da largura do painel aberto, nem de 70% da tela.</summary>
    double LiveMaxWidth => Math.Max(S.CollapsedWidth, Math.Min(S.ExpandedWidth, SystemParameters.WorkArea.Width * 0.7));

    /// <summary>
    /// Piso por modo: a largura com que a pílula já era vista (a faixa respira ao lado do horário). A medida do
    /// conteúdo só cresce acima dele, quando um título ou um texto de download não caberia.
    /// </summary>
    static double LiveExtraFloor(Live m) => m switch
    {
        Live.Media => 60,
        Live.Timer or Live.Both => 0,     // a medida dos dois lados já reserva espaço para o tempo, extras e mídia
        Live.Download => 122,
        Live.Agenda => 170,
        _ => 0
    };

    /// <summary>
    /// Mede a faixa ao vivo (com os textos já atualizados) e guarda a largura extra necessária. Medir com espaço
    /// infinito dá a largura natural dos textos: um compromisso de título comprido alarga a pílula em vez de ser
    /// cortado. As margens internas da faixa entram no painel; só a das bordas (LiveEdgeInset) fica de fora.
    /// </summary>
    void MeasureLiveWidth()
    {
        if (_live == Live.None) { _liveExtra = 0; return; }
        var inf = new Size(double.PositiveInfinity, double.PositiveInfinity);
        bool agenda = _live == Live.Agenda;
        if (agenda) _aTitle.MaxWidth = double.PositiveInfinity;   // o texto natural é que diz se caberia
        _liveL.Measure(inf); _liveR.Measure(inf); _miniClock.Measure(inf);
        // O horário é centralizado: cada lado da faixa precisa ir da borda até a metade dele, e a simetria manda
        // os dois — por isso o lado mais largo é que define a largura (somar as três larguras subestimaria).
        double edge = LiveEdgeInset + Math.Max(_liveL.DesiredSize.Width, _liveR.DesiredSize.Width);
        double need = 2 * (LiveClockGap + _miniClock.DesiredSize.Width / 2 + edge) - S.CollapsedWidth;
        // Com o relógio de contagem ao lado da hora, os dois são números: os ombros do Clássico não podem comer o vão.
        if (_live is Live.Timer or Live.Both) need += 2 * (MiniEar + LiveClockGap / 2);
        double extra = Math.Max(LiveExtraFloor(_live), Math.Ceiling(need));
        double max = LiveMaxWidth - S.CollapsedWidth;
        if (agenda && extra > max)
        {
            // Título comprido: a pílula pára no teto e o texto é que encolhe (TextTrimming), em vez de uma pílula
            // atravessando a tela. O que o título pode ocupar é o que sobra da metade de cá até o horário.
            extra = max;
            _aIcon.Measure(inf);
            double side = (S.CollapsedWidth + extra) / 2 - LiveClockGap - _miniClock.DesiredSize.Width / 2 - LiveEdgeInset;
            _aTitle.MaxWidth = Math.Max(40, side - _aIcon.DesiredSize.Width - LiveTitleGap);
        }
        _liveExtra = extra;
    }

    (double w, double h, double r) Target(St s) => s switch
    {
        St.Expanded => (PageWidth, PageHeight, HitRegion.ExpandedRadius(Floating)),
        St.Banner => (BannerWidth, BannerHeight, Floating ? 38 : 26),
        _ => (CollapsedWidthNow, S.CollapsedHeight, HitRegion.CollapsedRadius(Floating, S.CollapsedHeight))
    };

    void SetState(St s, bool snap = false)
    {
        if (_st == s && !snap) return;
        if ((_introOn || _cometIntro != null) && s != St.Collapsed) StopCometIntro();
        StopBlink();
        _carry.Children.Clear();          // portadores de uma transição anterior não sobrevivem a uma nova
        var prev = _st; _st = s;
        _layAnim = null;
        _carryArt = (prev == St.Collapsed && s == St.Expanded) || (prev == St.Expanded && s == St.Collapsed);
        if (!_carryArt) RestoreCover();
        if (s != St.Expanded) ResetGaze();
        _movingRail = false;
        _railClick = null;
        _settledPainted = false;
        _phase = s == St.Expanded ? Phase.Entering : Phase.Leaving;
        if (prev == St.Banner && s != St.Banner) LeaveReply(s);
        if (s != St.Expanded && _palette.Visibility == Visibility.Visible) ClosePalette();
        SyncPaletteHotkey();
        SyncMotionPause();                                      // janela oculta não precisa de quadros
        if (s == St.Expanded) _pageId ??= _navBtns.Keys.FirstOrDefault();
        var (w, h, r) = Target(s);
        bool exp = s == St.Expanded;
        bool instantOut = s == St.Collapsed && prev == St.Expanded && S.CollapseSpeed == CollapseMode.Instant;
        bool fastOut = !exp && S.CollapseSpeed == CollapseMode.Fast;
        bool anim = S.Animate && !snap && !instantOut;
        bool resumeContent = exp && _expO.Value > .001;

        ResizeCanvas();          // expandir/balão precisam do canvas grande antes da foto
        UpdateRegion();          // a cápsula da barra entra/sai da região junto com o estado
        SyncGlassTimer();
        // Foto nova já no começo da abertura: esperar o morph assentar deixava ~1 s com o que estava atrás da pílula.
        if (exp && prev != St.Expanded) CaptureBackdrop();
        if (!exp && prev == St.Expanded && _pageActive) { _pageActive = false; if (CurrentPage() is { } open) PageHidden(_pageId!, open); }
        if (!exp && prev == St.Expanded) { ReturnFocus(); _editAway = 0; DropHiddenPages(); if (_edit) ExitEdit(); HideGuests(); }
        if (exp && prev != St.Expanded)
        {
            _pageHost.Visibility = Visibility.Visible;
            if (_pageId == null) _pageId = _navBtns.Keys.FirstOrDefault();
            if (_pageId != null)
            {
                FinishTransition();
                if (GetPage(_pageId) is IPage cur)
                {
                    foreach (var c in _pageHost.Children.OfType<FrameworkElement>().Where(c => c != cur.View).ToList()) _pageHost.Children.Remove(c);
                    if (!_pageHost.Children.Contains(cur.View)) _pageHost.Children.Add(cur.View);
                    _pageActive = true; PageShown(_pageId!, cur);
                    Motion.Rest(cur.View, 1, 0);
                    if (anim && !resumeContent)
                    {
                        var rp = AnimProfiles.Get(S.IslandAnim);
                        if (Fluid) Motion.RevealPage(cur, Tz.Glide.Delay, Tz.Glide.Cascade, Tz.Glide.CascadeY, 1);
                        else Motion.RevealPage(cur, rp.RevealBase, rp.RevealStep, rp.RevealY, rp.RevealScale);
                        CarryFromMini(cur);
                    }
                }
            }
            MoveDot();
            SyncGuests();
            // Entrada da barra: a luz dá uma volta e os ícones acendem do ativo para fora. Reabrir no meio não repete.
            if (anim && !resumeContent)
            {
                RevealNav();
                MotionEngine.Jump(_railLight, RailLight.GlintProperty, 0);
                MotionEngine.To(_railLight, RailLight.GlintProperty, 1, Tz.Springs.RailGlint, Tz.Glide.Delay);
            }
            else if (!anim) MotionEngine.Jump(_railLight, RailLight.GlintProperty, 1);
        }
        // Expandida não há espectro; recolhida, o RefreshMini no fim deste método é quem decide (com som saindo).
        if (s == St.Expanded) _miniEq.Running = false;

        var P = AnimProfiles.Get(S.IslandAnim);
        if (anim && Fluid && s != St.Banner && prev != St.Banner)
        {
            double duration = fastOut ? Tz.Glide.Fast : Tz.Glide.Duration;
            _w.Glide(w, duration); _h.Glide(h, duration); _r.Glide(r, duration);
            // Conteúdo e barra acompanham o fade. Só reposicione quando invisíveis,
            // preservando posição e velocidade ao inverter o gesto.
            if (exp && _expO.Value <= 0.001)
            {
                _expS.Snap(Tz.Dist.RevealScale);
                _expY.Snap(Tz.Dist.RevealY);
            }
            double delay = exp ? Tz.Glide.Delay : 0;
            _expO.Glide(exp ? 1 : 0, Tz.Glide.Reveal, delay, fade: true);
            _expS.Glide(exp ? 1 : Tz.Dist.RevealScale, Tz.Glide.Reveal, delay, fade: true);
            _expY.Glide(exp ? 0 : Tz.Dist.RevealY, Tz.Glide.Reveal, delay, fade: true);
            _miniO.Glide(exp ? 0 : 1, Tz.Glide.Mini, fade: true);
            _bannerO.Snap(0);
        }
        else if (anim)
        {
            if (exp)
            {
                // Expandir: a forma "se abre" com larguras e alturas em molas diferentes (efeito de morph);
                // o conteúdo entra um instante depois, com escala + subida, e os cartões chegam em cascata.
                // Os números de cada estilo (Fluida, Elástica, Cristal, Precisa, Bolha) ficam em AnimProfiles.
                // Só pré-posiciona quando o conteúdo está REALMENTE invisível: reabrir no meio do fechamento não salta mais.
                if (_expO.Value <= 0.001) { _expS.Snap(P.SStart); _expY.Snap(P.YStart); }
                _w.To(w, 0, P.WK, P.WC); _h.To(h, P.HDelay, P.HK, P.HC); _r.To(r, P.RDelay, P.RK, P.RC);
                _expO.To(1, P.ODelay, P.OK, P.OC); _expS.To(1, P.SDelay, P.SK, P.SC); _expY.To(0, P.YDelay, P.YK, P.YC);
                _miniO.To(0, 0, Tz.Springs.Pill); _bannerO.To(0, 0, Tz.Springs.Pill);
            }
            else
            {
                // Recolher: o conteúdo some primeiro (rápido) e só então a forma encolhe — nada fica espremido.
                bool banner = s == St.Banner;
                // O balão abre com as molas do estilo escolhido, como a ilha.
                double k = banner ? P.WK : fastOut ? Math.Min(P.CK * 2.35, 1400) : P.CK, c = banner ? P.WC : fastOut ? P.CC * 1.65 : P.CC;
                bool stagger = s == St.Collapsed && !fastOut;
                double shapeDelay = stagger ? P.CShapeDelay : 0;
                // Peso da forma: a largura fecha primeiro, a altura entra logo depois e o raio fecha por último.
                _w.To(w, shapeDelay, k, c);
                if (banner) _h.To(h, P.HDelay, P.HK, P.HC);
                else _h.To(h, shapeDelay + (stagger ? Tz.Delays.CollapseEdge : 0), k, AnimProfile.FirmDamping(k, c));
                _r.To(r, shapeDelay + (stagger ? Tz.Delays.CollapseRadius : 0), k, c);
                if (fastOut) { _expO.To(0, 0, Tz.Springs.Rapid); _expS.To(P.SOut, 0, P.CSK * 1.6, P.CSC * 1.3); }
                else { _expO.To(0, 0, P.COK, P.COC); _expS.To(P.SOut, 0, P.CSK, P.CSC); }
                _expY.To(P.YOut, 0, Tz.Springs.Dismiss);
                _miniO.To(s == St.Collapsed ? 1 : 0, s == St.Collapsed ? (fastOut ? 0.02 : P.MiniDelay) : 0, Tz.Springs.Pill);
                // Entrando, quem revela o conteúdo é a coreografia do balão: a camada já precisa estar visível para a gota.
                _bannerO.To(banner ? 1 : 0, 0, banner ? Tz.Springs.Rapid : Tz.Springs.Pill);
            }
        }
        else
        {
            _w.Snap(w); _h.Snap(h); _r.Snap(r);
            _miniO.Snap(s == St.Collapsed ? 1 : 0); _bannerO.Snap(s == St.Banner ? 1 : 0); _expO.Snap(exp ? 1 : 0);
            _expS.Snap(exp ? 1 : P.SOut); _expY.Snap(exp ? 0 : P.YStart);
        }
        _exp.IsHitTestVisible = exp;
        _railHost.IsHitTestVisible = exp;
        _mini.IsHitTestVisible = s == St.Collapsed;
        UpdateHeaderFrost();     // a faixa do cabeçalho muda de altura conforme o estado (pílula / balão / expandida)
        Frame();
        _loop.Kick();
        if (exp) { _activity = DateTime.Now; _wasHovered = CursorOnIsland(); }
        else _bannerT.Stop();
        if (!anim) { _phase = Phase.Settled; ResizeCanvas(); Frame(); }
        SyncTray();
        if (exp) ScheduleTick();
        else RefreshMini();   // a pílula ficou congelada enquanto a ilha estava aberta (ver RefreshMini)
    }

    // ---------------- Energia ----------------
    bool _asleep;

    /// <summary>Um único lugar decide se o relógio de animação roda: sono/sessão bloqueada ou janela oculta.</summary>
    internal static bool RunPageTimers(bool shown, bool visible, bool asleep) => shown && visible && !asleep;
    internal bool CanPollPages => RunPageTimers(!_closed, IsVisible, _asleep);

    void SyncMotionPause()
    {
        MotionHost.Paused = _asleep || Visibility != Visibility.Visible;
        if (MotionHost.Paused && _glow.Lit) _glow.Stop();      // a aura mora noutra janela: não pode sobrar sozinha
        foreach (var page in _pages.Values)
            if (page is PollingPage polling) polling.SyncPolling(CanPollPages);
        _hereT.IsEnabled = CanPollPages && _st == St.Expanded;
    }

    void SyncMiniActivity()
    {
        if (!CanPollPages)
        {
            _tickT.Stop();
            _miniEq.Running = false;
            return;
        }
        // Ao voltar, atualize a pílula uma vez ou rearme só o relógio dos olhos e das métricas.
        if (_st == St.Expanded) ScheduleTick();
        else RefreshMini();
    }

    /// <summary>Harness de estresse (Fase 11.2): simula suspensão/retomada do Windows sem evento real.</summary>
    internal void StressAsleep(bool asleep) => SetAsleep(asleep);

    void SetAsleep(bool asleep)
    {
        if (_closed || _asleep == asleep) return;
        _asleep = asleep;
        SyncGlassTimer();
        if (asleep) { ResetGaze(); StopBlink(); Game.Evaluate(false, ""); }
        SyncMotionPause();
        SyncMiniActivity();
        if (asleep) _fsWatch.Stop();
        else { CheckFullscreen(); GlassBehindChanged(); }
        if (!Settings.Ephemeral) Svc.Orb.Sleep(asleep);
    }

    // ---------------- Verificação visual (--shot) ----------------
    /// <summary>Aplica um estado sem animar (modo --shot: o PNG precisa da geometria final).</summary>
    public void ApplyShotState(string state)
    {
        if (state is "expanded" or "expanded-look") SetState(St.Expanded, true);
        else if (state == "banner")
        {
            _banner.Fill(Demo.Notice(0));
            SetState(St.Banner, true);
        }
        else SetState(St.Collapsed, true);
        if (state is "eyes" or "eyes-left" or "eyes-right" or "eyes-closed" or "eyes-half")
        {
            _mood = EyeMood.Blink; _moodSpeed = 1;   // um estado anterior da mesma janela não troca a expressão
            PaintBlink(state switch
            {
                "eyes-left" => .85, "eyes-right" => 1.6,
                "eyes-half" => 2.34, "eyes-closed" => 2.47, _ => .3
            });
        }
        // Ilha aberta com o cursor abaixo e à direita: confere o curso dos olhos na faixa do topo.
        if (state == "expanded-look")
        {
            _lookX.Snap(.5); _lookY.Snap(.8);
            PaintTopEyes();
        }
        // Olhar em diagonal (cursor abaixo e à direita) e o despertar no instante arregalado.
        if (state is "eyes-curious" or "eyes-wake")
        {
            _mood = state == "eyes-wake" ? EyeMood.Wake : EyeMood.Curious;
            _moodSpeed = 1; _moodGaze = double.NaN;
            _peekX = .7; _peekY = .5;
            PaintBlink(_mood == EyeMood.Wake ? .75 : 1.2);
        }
        // Expressões da personalidade (3.16) para conferir o desenho no harness.
        if (state is "eyes-happy" or "eyes-startled" or "eyes-suspicious" or "eyes-sleepy")
        {
            _mood = state switch
            {
                "eyes-happy" => EyeMood.Happy, "eyes-startled" => EyeMood.Startled,
                "eyes-suspicious" => EyeMood.Suspicious, _ => EyeMood.Sleepy
            };
            _moodSpeed = 1; _moodGaze = .7;
            PaintBlink(_mood switch { EyeMood.Startled => .6, EyeMood.Suspicious => 1.5, _ => 1.0 });
        }
        // Borda do timer e barra já prontas: o PNG não espera o acender nem a volta de luz.
        _edge.Settle();
        if (_st == St.Expanded)
        {
            MoveDot(true);
            MotionEngine.Jump(_railLight, RailLight.GlintProperty, 1);
        }
    }

    /// <summary>Abre uma página sem animar (modo --shot).</summary>
    public void ShotPage(string id)
    {
        // --page productivity=tasks seleciona também a aba interna (usado para fotografar Tarefas).
        var parts = id.Split('=', 2);
        ShowPage(parts[0], false);
        if (parts.Length == 2 && CurrentPage() is FocusPage focus)
        {
            focus.SelectTab(parts[1] switch { "timer" => 0, "watch" => 2, "water" => 3, _ => 1 });
            int column = parts[1] switch { "short" => 0, "long" => 1, "sessions" => 2, _ => -1 };
            if (column >= 0) focus.OpenPicker(column);
        }
        if (parts.Length == 2 && parts[1] == "work" && CurrentPage() is HomePage hp) hp.ShotWork();
        if (parts.Length == 2 && GetPage(parts[0]) is ProductivityPage pp) pp.SelectTab(parts[1]);
        MoveDot(true);   // gota no ícone certo já no estado final (sem esperar a mola)
    }

    /// <summary>Data fixa para o PNG do Início (modo --shot --clockdate).</summary>
    public void ShotDate(DateTime d)
    {
        if (CurrentPage() is HomePage hp) { hp.ShotDate(d); UpdateLayout(); }
    }

    /// <summary>Clima falso para o PNG do Início (modo --shot --wx).</summary>
    public void ShotWeather(double temp, string label, string icon = "cloud")
    {
        if (CurrentPage() is HomePage hp) { hp.ShotWeather(temp, label, icon); UpdateLayout(); }
    }

    /// <summary>Widgets do Início escolhidos para o PNG (modo --shot --tiles) e o modo de edição (--edit).</summary>
    internal void ShotTiles(int tab, string[] ids) { if (CurrentPage() is HomePage hp) { hp.ShotTiles(tab, ids); UpdateLayout(); } }
    internal void ShotEdit(bool gallery) { if (CurrentPage() is HomePage hp) { hp.ShotEdit(gallery); UpdateLayout(); } }
    internal void ShotKind(string? kind) { if (CurrentPage() is HomePage hp) { hp.ShowKind(kind); UpdateLayout(); } }
    internal void ShotEditEnd() { if (CurrentPage() is HomePage hp) { hp.FinishEdit(); UpdateLayout(); } }

    /// <summary>Medida do cartão do relógio no PNG (modo --shot).</summary>
    public string ShotClockReport(FrameworkElement root) => CurrentPage() is HomePage hp ? hp.ShotClockReport(root) : "";
    internal void ShotLyrics() { if (CurrentPage() is MediaPage media) media.ShotLyrics(); }
    internal bool ShotDiscOk() => CurrentPage() is MediaPage media && media.ShotDiscOk();
    internal bool ShotCoverCycle()
    {
        var page = CurrentPage();
        bool HasArt() => page switch
        {
            MediaPage media => media.HasCoverReferences,
            HomePage home => home.HasCoverReferences,
            _ => false
        };
        var original = Svc.Media.Cover;
        bool loaded = original != null && HasArt();
        ApplyShotState("collapsed");
        bool released = !HasArt();
        ApplyShotState("expanded");
        UpdateLayout();
        return loaded && released && HasArt() && ReferenceEquals(original, Svc.Media.Cover);
    }
    public string ShotRowReport(FrameworkElement root, out bool ok)
    {
        if (CurrentPage() is HomePage hp) return hp.ShotRowReport(root, out ok);
        ok = false;
        return "";
    }
    public void ShotMedia() { if (CurrentPage() is HomePage hp) hp.ShotMedia(); }
    public void ShotBrightness() { if (CurrentPage() is HomePage hp) hp.ShotBrightness(); }

    /// <summary>Altura rolável da barra de seções (harness --shot --navscroll).</summary>
    public double NavScrollMax() { _navScroll?.UpdateLayout(); return _navScroll?.ScrollableHeight ?? 0; }

    /// <summary>Rola a barra de seções até o deslocamento pedido, sem animar (modo --shot).</summary>
    public void ShotNavScroll(double offset)
    {
        if (_navScroll == null) return;
        _navScroll.UpdateLayout();
        _navScroll.ScrollToVerticalOffset(offset);
        _navScroll.UpdateLayout();
    }

    /// <summary>Tamanho da imagem do Espelho em DIPs (fixture).</summary>
    internal Size ShotMirror(bool stage = false) => CurrentPage() is MirrorPage mirror ? stage ? mirror.StageSize : mirror.FrameSize : default;

    /// <summary>Corpo da ilha na tela, em pixels, e a altura da janela em DIPs (testes em tela real).</summary>
    internal (Rect Body, double Canvas) BodyOnScreen()
    {
        var (w, h) = IslandDip();
        return (new Rect(PointToScreen(new Point(BodyLeft(w), BodyTop)), PointToScreen(new Point(BodyLeft(w) + w, BodyTop + h))), Height);
    }

    internal ScrollViewer NavScroller => _navScroll;
    internal FrameworkElement PageView(string id) => GetPage(id)!.View;
    internal ScrollViewer? PageScroll() => CurrentPage() is { } page ? FindScroll(page.View) : null;

    static ScrollViewer? FindScroll(DependencyObject from)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is SoftScroll { IsVisible: true, ScrollableHeight: > 0 } hit) return hit;
            if (FindScroll(child) is { } deep) return deep;
        }
        return null;
    }

    /// <summary>Rola a página aberta até o deslocamento pedido, sem animar (modo --shot: o Início passa da altura).</summary>
    public void ShotScroll(double offset)
    {
        var page = CurrentPage();
        if (((page as ICardPage)?.Scroller ?? (page == null ? null : FindScroll(page.View))) is not { } sv) return;
        sv.UpdateLayout();
        sv.ScrollToVerticalOffset(offset);
        sv.UpdateLayout();
    }


    // ---------------- Harness de ciclo (--cycle) ----------------
    /// <summary>Um clique de abrir/recolher, animado, para o harness exercitar o ciclo de verdade.</summary>
    internal bool StressTransitions { get; init; }
    internal bool ShelfExitComplete => CurrentPage() is ShelfPage shelf && !shelf.PanelVisible(1 - shelf.Tab);
    internal bool SoakSettled => _phase == Phase.Settled && _pageHost.Children.Count <= 1;

    internal void CheckSoakState(string? page, bool visible = true)
    {
        if (_phase == Phase.Settled && _pageHost.IsVisible != (visible && page != null))
            throw new InvalidOperationException("Visibilidade do conteúdo divergente após a transição.");
        if (page == null && CurrentPage() is ShelfPage { FileTileCount: > 0 })
            throw new InvalidOperationException("Arquivos manteve miniaturas após o recolhimento.");
        if (_tickT.IsEnabled != visible || _hereT.IsEnabled != (visible && page != null))
            throw new InvalidOperationException("Timers da ilha divergentes da visibilidade ou da aba ativa.");
        if (page is "clipboard" or "files")
        {
            int tab = page == "files" ? 1 : 0;
            if (CurrentPage() is not ShelfPage shelf || shelf.Tab != tab || !shelf.PanelVisible(tab))
                throw new InvalidOperationException($"Painel incorreto em {page}.");
            if (tab == 1 && shelf.FileTileCount != (visible ? Svc.Files.Items.Count : 0))
                throw new InvalidOperationException("Miniaturas divergentes da visibilidade de Arquivos.");
            page = "clipboard";
        }
        var expectedGuests = page != null && CurrentPage() is ICardPage cards
            ? CardCatalog.For(cards.PageId).Select(c => c.Owner).Where(owner => owner != cards.PageId).ToHashSet()
            : new HashSet<string>();
        if (!_guestOn.SetEquals(expectedGuests))
            throw new InvalidOperationException("Páginas convidadas divergentes dos cartões exibidos.");
        if (IsVisible != visible || _pageActive != (page != null)
            || (page == null ? _st != St.Collapsed : _st != St.Expanded || _pageId != page
                || _pageHost.Children.Count != 1 || _pageHost.Children[0] != CurrentPage()?.View))
            throw new InvalidOperationException($"Estado inesperado durante o teste de {page ?? "recolhimento"}.");
        foreach (var (id, view) in _pages)
            if (view is PollingPage polling && polling.Polling != (visible && page != null && (id == page || expectedGuests.Contains(id))))
                throw new InvalidOperationException($"Atualização periódica inesperada em {id}.");
    }

    internal bool CycleCollapsed => _st == St.Collapsed;
    public void CycleToggle() { if (_st == St.Expanded) Collapse(); else Expand(); }

    /// <summary>Caixa da silhueta em pixels da janela: o que cai fora dela é canvas e não pode ficar preto.</summary>
    public System.Windows.Int32Rect CycleBox()
    {
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double w = Math.Max(1, _layW), h = Math.Max(1, _layH), left = BodyLeft(w), top = _island.Margin.Top;
        return new System.Windows.Int32Rect((int)Math.Floor(left * dpi), (int)Math.Floor(top * dpi),
            (int)Math.Ceiling(w * dpi), (int)Math.Ceiling(h * dpi));
    }

    IPage? CurrentPage() => _pageId != null && _pages.TryGetValue(_pageId, out var p) ? p : null;
    /// <summary>Id da página aberta no momento (harness <c>--fault</c>).</summary>
    internal string? CurrentPageId => _pageId;

    void Expand() { if (_noExpand) return; SetState(St.Expanded); }
    internal void Collapse() => SetState(St.Collapsed);
    /// <summary>Atalho (Ctrl+Alt+E): abre a ilha no Início já editando os widgets; de novo, conclui.</summary>
    internal void ToggleHomeEdit()
    {
        if (_st == St.Expanded && CurrentPage() is HomePage { Editing: true } open) { open.FinishEdit(); RestAfterHomeEdit(open); }
        else if (S.IsOn("home")) EditHome();
        else if (_st != St.Expanded) Expand();             // sem o Início não há widget: o atalho só abre e fecha
        else if (!S.PinIsland) Collapse();
    }

    /// <summary>
    /// Abre o Início em edição (atalho, menu e paleta). Quem chega pelo teclado precisa do teclado aqui: a ilha
    /// recebe o foco e o devolve à janela de antes ao concluir ou recolher.
    /// </summary>
    internal void EditHome()
    {
        if (_closed || _noExpand || !S.IsOn("home")) return;
        if (_palette.Visibility == Visibility.Visible) ClosePalette();
        if (_edit) ExitEdit();
        OpenPage("home");
        if (CurrentPage() is not HomePage home || home.Editing) return;
        home.BeginEdit();
        Dispatcher.InvokeAsync(() =>
        {
            if (_closed || CurrentPage() != home || !home.Editing || !CanPollPages || !_pageActive) return;
            BorrowKeyboard();
            home.FocusEdit();
        }, DispatcherPriority.Loaded);
    }

    IntPtr _focusBack;              // quem tinha o teclado antes da edição ou da paleta
    long _editAway;                 // desde quando o mouse está fora da ilha com a edição aberta (0 = está nela)
    /// <summary>Fora da ilha por este tempo, a edição aberta pelo mouse foi abandonada (as escolhas já estão salvas).</summary>
    internal const int EditAwayMs = 8000;

    /// <summary>Edição encerrada: devolve o teclado e, com o mouse longe, deixa a ilha recolher.</summary>
    internal void RestAfterHomeEdit(HomePage home)
    {
        if (home.Editing) return;
        ReturnFocus();
        if (_st == St.Expanded && !CursorOnIsland()) ArmCollapse();
    }

    /// <summary>Toma o teclado lembrando de quem era; <see cref="ReturnFocus"/> devolve.</summary>
    void BorrowKeyboard()
    {
        IntPtr before = Native.GetForegroundWindow();
        if (before != _hwnd) _focusBack = before;
        EnableKeyboard();
    }

    void ReturnFocus()
    {
        IntPtr back = _focusBack;
        _focusBack = IntPtr.Zero;
        if (back != IntPtr.Zero && Native.GetForegroundWindow() == _hwnd) Native.SetForegroundWindow(back);
    }

    // ================= Modo de edição dos cartões =================

    void EnterEdit()
    {
        if (_edit || _st != St.Expanded) return;
        _edit = true; _activity = DateTime.Now; _collapseT.Stop();
        CardCatalog.SetEditing(true);
        ClearNavUndo();
        BuildNav();                                   // liga o arraste dos ícones da barra
        _editBar.Visibility = Visibility.Visible;
        if (S.Animations) Motion.Reveal(_editBar, 0, -14, 0.88);
        else MotionEngine.Jump(_editBar, UIElement.OpacityProperty, 1);
    }

    void ExitEdit()
    {
        if (!_edit) return;
        if (_held != null) EndDrag(true);
        _edit = false;
        CardCatalog.SetEditing(false);
        ClearNavUndo();
        BuildNav();                                   // desliga o arraste dos ícones
        Settings.Save();
        if (S.Animations)
            MotionEngine.To(_editBar, UIElement.OpacityProperty, 0, Tz.Springs.Exit, 0,
                () => { if (!_edit) _editBar.Visibility = Visibility.Collapsed; });
        else { MotionEngine.Jump(_editBar, UIElement.OpacityProperty, 0); _editBar.Visibility = Visibility.Collapsed; }
        if (_st == St.Expanded && !CursorOnIsland()) ArmCollapse();
    }

    /// <summary>Seções cujos cartões estão na seção aberta precisam continuar "ligadas" (volume, brilho, relógio...).</summary>
    void SyncGuests()
    {
        var want = new HashSet<string>();
        if (_st == St.Expanded && _pageActive && CurrentPage() is ICardPage cp)
            foreach (var c in CardCatalog.For(cp.PageId))
                if (c.Owner != cp.PageId) want.Add(c.Owner);

        foreach (var id in _guestOn.ToList())
            if (!want.Contains(id))
            {
                _guestOn.Remove(id);
                if (!(id == _pageId && _pageActive) && _pages.TryGetValue(id, out var gp)) PageHidden(id, gp);
            }
        foreach (var id in want)
            if (id != _pageId && _guestOn.Add(id) && _pages.TryGetValue(id, out var gp)) PageShown(id, gp);
    }

    void HideGuests()
    {
        foreach (var id in _guestOn.ToList())
            if (_pages.TryGetValue(id, out var gp)) PageHidden(id, gp);
        _guestOn.Clear();
    }

    /// <summary>
    /// Ao recolher, solta as páginas que não estão à vista: cada uma segurava a própria árvore visual até o app
    /// fechar. Precisa rodar antes de <see cref="HideGuests"/> (é <c>_guestOn</c> quem diz quem serve cartão) e
    /// nunca solta uma página que ainda está no palco, porque o retorno do animate de saída mexe nela.
    /// </summary>
    void DropHiddenPages(bool deepRest = false)
    {
        // Fase 7: em uso normal preserva o que custa caro ou guarda estado vivo (Início já pré-aquecido,
        // Mídia tocando, Foco com timer rodando, Produtividade com edição aberta); no repouso profundo
        // (recolhida e ociosa) essas também saem, para devolver RAM ao SO.
        var keep = new List<string>();
        if (!deepRest)
        {
            if (_pages.ContainsKey("home")) keep.Add("home");
            if (_pages.ContainsKey("media") && Svc.Media.Playing) keep.Add("media");
            if (_pages.ContainsKey("focus") && Svc.Focus.Pomo.Running) keep.Add("focus");
            if (_pages.TryGetValue("productivity", out var prod) && prod.KeepOpen) keep.Add("productivity");
        }
        var drop = PageCache.DropOnCollapse(
            _pages.Where(kv => !_pageHost.Children.Contains(kv.Value.View)).Select(kv => kv.Key),
            _pageId, _guestOn, _pages.Where(kv => kv.Value is ICardPage).Select(kv => kv.Key), keep);
        foreach (var id in drop) _pages.Remove(id);
    }

    void RelayoutAllBoards()
    {
        foreach (var p in _pages.Values.OfType<ICardPage>())
            p.Board.Layout(CardCatalog.For(p.PageId), true, true);
    }

    // ---- Pegar o cartão ----
    void OnCardPick(CardHolder h, MouseButtonEventArgs e)
    {
        if (!_edit || _held != null || _ending) return;
        _held = h; _dragging = false; _dropping = false;
        _downPt = e.GetPosition(_dragLayer); _lastPtr = _downPt; _grab = e.GetPosition(h);
        _dragLayer.Background = Brushes.Transparent;
        _dragLayer.IsHitTestVisible = true;
        _dragLayer.CaptureMouse();
    }

    void OnDragMove(object sender, MouseEventArgs e)
    {
        if (_held == null || _dropping) return;
        var p = e.GetPosition(_dragLayer);
        _lastPtr = p; _activity = DateTime.Now;
        if (!_dragging)
        {
            if ((p - _downPt).Length < 5) return;      // pequeno tremor do mouse não conta como arrastar
            BeginDrag();
        }
        _gx.To(p.X - _grab.X, 0, 820, 52); _gy.To(p.Y - _grab.Y, 0, 820, 52);
        _dragLoop.Kick();
        UpdateDropTarget(p);
    }

    void BeginDrag()
    {
        var h = _held!;
        _dragging = true;
        _snap = CardCatalog.Snapshot();
        var org = h.TranslatePoint(new Point(0, 0), _dragLayer);
        _ghost = new Shapes.Rectangle
        {
            Width = Math.Max(1, h.ActualWidth), Height = Math.Max(1, h.ActualHeight), RadiusX = 18, RadiusY = 18,
            Fill = new VisualBrush(h.Card) { Stretch = Stretch.Fill },       // cópia ao vivo do cartão
            Stroke = K.StrokeHi, StrokeThickness = 1, IsHitTestVisible = false,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new TransformGroup { Children = { _gScale, _gRot } }
        };
        Canvas.SetLeft(_ghost, org.X); Canvas.SetTop(_ghost, org.Y);
        _dragLayer.Children.Add(_ghost);
        _gx.Snap(org.X); _gy.Snap(org.Y); _gr.Snap(0); _gs.Snap(1);
        _gs.To(1.05, 0, 320, 15);                       // "pop" elástico ao levantar
        h.SetPlaceholder(true);
        _scrollT.Start();
        _dragLoop.Kick();
    }

    void DragFrame()
    {
        if (_ghost == null) return;
        Canvas.SetLeft(_ghost, _gx.Value); Canvas.SetTop(_ghost, _gy.Value);
        // inclina conforme a velocidade horizontal; ao pousar, volta a zero
        _gr.Target = _dropping ? 0 : Math.Clamp(_gx.Velocity * 0.0055, -7, 7);
        _gScale.ScaleX = _gScale.ScaleY = _gs.Value;
        _gRot.Angle = _gr.Value;
        if (_dropping && _gx.Settled && _gy.Settled && _gs.Settled && _gr.Settled) FinishDrop();
    }

    // ---- Onde soltar ----
    void UpdateDropTarget(Point p)
    {
        // 1) barra lateral: parar sobre um ícone por um instante troca de seção (o cartão continua na mão)
        var navId = NavIdAt(p);
        if (navId != _dwellId)
        {
            _dwellT.Stop(); ClearNavHighlight();
            _dwellId = navId;
            if (navId != null && navId != _pageId) { HighlightNav(navId); _dwellT.Start(); }
        }
        if (navId != null) return;

        // 2) área da seção aberta
        if (CurrentPage() is not ICardPage page) return;
        var tl = _pageHost.TranslatePoint(new Point(0, 0), _dragLayer);
        if (!new Rect(tl, new Size(_pageHost.ActualWidth, _pageHost.ActualHeight)).Contains(p)) return;
        var bp = _dragLayer.TranslatePoint(p, page.Board.Host);
        int idx = page.Board.InsertIndex(bp, _held);
        if (idx >= 0) MoveHeld(page, idx);
    }

    void MoveHeld(ICardPage page, int idx)
    {
        if ((DateTime.Now - _lastMove).TotalMilliseconds < 110) return;      // dá tempo para a mola anterior assentar
        var id = _held!.Info.Id;
        string cur = CardCatalog.HostOf(id);
        if (cur == page.PageId && CardCatalog.For(page.PageId).FindIndex(c => c.Id == id) == idx) return;
        _lastMove = DateTime.Now;
        CardCatalog.Move(id, page.PageId, idx);
        page.Board.Layout(CardCatalog.For(page.PageId), true, true);
        if (cur != page.PageId && _pages.TryGetValue(cur, out var src) && src is ICardPage sp)
            sp.Board.Layout(CardCatalog.For(sp.PageId), true, true);
        SyncGuests();
    }

    string? NavIdAt(Point p)
    {
        foreach (var kv in _navBtns)
        {
            var b = kv.Value;
            if (b.ActualWidth <= 0) continue;
            Point tl;
            try { tl = b.TranslatePoint(new Point(0, 0), _dragLayer); } catch { continue; }
            if (new Rect(tl.X - 8, tl.Y - 1, b.ActualWidth + 16, b.ActualHeight + 2).Contains(p)) return kv.Key;
        }
        return null;
    }

    // Tile opaco: cinza translúcido clareava demais sobre o vidro claro e o ícone branco sumia.
    void HighlightNav(string id) { if (_navBtns.TryGetValue(id, out var b)) b.Background = K.Raised; }
    void ClearNavHighlight() { foreach (var b in _navBtns.Values) b.ClearValue(Control.BackgroundProperty); }

    void OnDwell()
    {
        _dwellT.Stop();
        if (_held == null || _dwellId == null) return;
        var id = _dwellId;
        ClearNavHighlight();
        _dwellId = null;
        if (id != _pageId) ShowPage(id);
    }

    void OnAutoScroll()
    {
        if (_held == null || !_dragging || _dropping) return;
        if (CurrentPage() is not ICardPage page) return;
        var sv = page.Scroller;
        if (sv == null || sv.ScrollableHeight <= 0.5) return;
        var sp = _dragLayer.TranslatePoint(_lastPtr, sv);
        const double edge = 42;
        double dy = 0;
        if (sp.Y < edge && sp.Y > -24) dy = -(edge - sp.Y) / edge * 14;
        else if (sp.Y > sv.ActualHeight - edge && sp.Y < sv.ActualHeight + 24) dy = (sp.Y - (sv.ActualHeight - edge)) / edge * 14;
        if (Math.Abs(dy) < 0.2) return;
        sv.ScrollToVerticalOffset(Math.Clamp(sv.VerticalOffset + dy, 0, sv.ScrollableHeight));
        UpdateDropTarget(_lastPtr);
    }

    // ---- Soltar ----
    void EndDrag(bool cancel)
    {
        if (_held == null || _ending) return;
        _ending = true;
        _dwellT.Stop(); _scrollT.Stop(); ClearNavHighlight(); _dwellId = null;
        _dragLayer.ReleaseMouseCapture();
        var h = _held;

        if (!_dragging)       // foi só um clique, sem arrastar
        {
            _held = null; _ending = false;
            _dragLayer.IsHitTestVisible = false; _dragLayer.Background = null;
            return;
        }

        if (cancel && _snap != null) { CardCatalog.Restore(_snap); RelayoutAllBoards(); }
        else { CardCatalog.SyncHomeOrder(); Settings.Save(); }
        SyncGuests();

        // o cartão fantasma desliza (com mola) até o espaço reservado e só então o cartão de verdade reaparece
        _dropping = true;
        Point? dest = null;
        if (h.Parent is Grid g && g.IsLoaded && g.IsVisible && CurrentPage() is ICardPage cp && cp.Board.Contains(h))
            dest = cp.Board.OriginIn(h, _dragLayer);
        if (dest == null) { FinishDrop(); return; }
        _gx.To(dest.Value.X, 0, 480, 25); _gy.To(dest.Value.Y, 0, 480, 25); _gs.To(1, 0, 380, 14);
        _dragLoop.Kick();
    }

    void FinishDrop()
    {
        _dropping = false; _dragging = false;
        if (_ghost != null) { _dragLayer.Children.Remove(_ghost); _ghost = null; }
        _dragLayer.IsHitTestVisible = false; _dragLayer.Background = null;
        var h = _held; _held = null; _ending = false; _snap = null;
        if (h == null) return;
        h.SetPlaceholder(false);
        if (S.Animations) h.Pulse();
    }

    // ---------------- Animation frame step ----------------
    // (o antigo Soft aplicava BlurEffect de software a cada quadro — removido: opacidade basta e é barata)

    AnimProfile? _layAnim;      // perfil da transição em curso: EnsureLayout roda por quadro e não pode criar outro

    /// <summary>
    /// Tamanho de LAYOUT da ilha. Em transição é o maior dos dois estados: mede-se uma vez, no começo dela, e a ilha —
    /// com a página dentro — não volta ao layout a cada quadro (antes, Width/Height por quadro re-arranjavam a página
    /// inteira). No repouso volta a ser exatamente o do estado, que é a forma que a região da janela precisa ter.
    /// </summary>
    void EnsureLayout()
    {
        var (tw, th, _) = Target(_st);
        tw = Math.Max(1, tw); th = Math.Max(1, th);
        if (_st != St.Collapsed && _phase != Phase.Settled)
        {
            // Reserva o pico do movimento antes de criar a região nativa: sem isto ela cortava a sobra das molas.
            double px = Tz.Glide.Peak, py = px;
            if (!Fluid || !RailOn)
            {
                var p = _layAnim ??= AnimProfiles.Get(S.IslandAnim);
                px = AnimProfile.Overshoot(p.WK, p.WC); py = AnimProfile.Overshoot(p.HK, p.HC);
            }
            tw += Math.Ceiling(tw * px);
            th += Math.Ceiling(th * py);
        }
        double w = _phase == Phase.Settled ? tw : Math.Max(tw, _layW);
        double h = _phase == Phase.Settled ? th : Math.Max(th, _layH);
        if (Math.Abs(w - _layW) < 0.01 && Math.Abs(h - _layH) < 0.01) return;
        _layW = w; _layH = h;
        _island.Width = w; _island.Height = h;
        // A região segue o LAYOUT (um SetWindowRgn por transição, não por quadro): o desenho continua recortado na
        // silhueta atual pelo clip do WPF e, no repouso, as duas medidas coincidem. Em voo a região fica sendo a do
        // maior dos estados — deliberadamente generosa por ~300 ms em vez de reconstruir a HRGN a cada quadro.
        UpdateRegion();
    }

    /// <summary>
    /// Forma do quadro: o material anda por ESCALA até o retângulo atual e o recorte/borda por geometria. Nenhum dos
    /// dois pede medida ou arranjo — é o que separa este morph do anterior, que mexia em Width/Height a cada quadro.
    /// </summary>
    void ApplyShape(double w, double h)
    {
        double sx = w / _layW, sy = h / _layH;
        _shellScale.ScaleX = sx;
        _shellScale.ScaleY = sy;
        // Camadas de medida fixa: desfazem a escala do palco no eixo em que não acompanham o material (ver
        // _glassScale/_frostScale). É o que as mantém do mesmo tamanho quando o layout assenta e _shellScale vai a 1.
        double ix = 1 / Math.Max(sx, 0.01), iy = 1 / Math.Max(sy, 0.01);
        _glassScale.ScaleX = ix; _glassScale.ScaleY = iy;
        _frostScale.ScaleY = iy;
        double dx = (_layW - w) / 2;            // a ilha (e o desenho) ficam centrados no topo
        if (Floating && !_hopping)
        {
            if (_roundClip == null) _roundClip = new RectangleGeometry();
            // voltando do Clássico o recorte precisa ser reatribuído (senão fica a silhueta do notch)
            if (!ReferenceEquals(_island.Clip, _roundClip)) { _island.Clip = _roundClip; _outline.Data = _roundClip; }
            _roundClip.Rect = new Rect(dx, 0, w, h);
            _roundClip.RadiusX = _roundClip.RadiusY = HitRegion.Radius(_r.Value, w, h);
            _edge.Body(dx, w, h, _roundClip.RadiusX);
            _glow.Body(w, h, _roundClip.RadiusX);
            _banner.Body(dx, w, h, _roundClip.RadiusX);
        }
        else
        {
            // Clássico: topo reto colado na borda da tela, ombros côncavos e base arredondada (silhueta de notch).
            // Geometria mutável: os pontos são reescritos, a estrutura das figuras não é recriada por quadro.
            // Na troca de formato os ombros encolhem até a largura cheia da cápsula (ver StyleHop).
            double ear = HitRegion.Ear(h) * (_hopping ? _hop!.Ears : 1);
            _notch ??= new NotchPath();
            double bottom = HitRegion.NotchBottom(_r.Value, w, h, ear), shoulder = _hopping ? HopShoulder(ear, bottom) : EdgeBond.Shoulder(_edgeGap, ear, bottom);
            bool closed = shoulder < 0 && !((_bonding || _hopping) && _bond.Linked);
            _notch.Update(w, h, ear, bottom, dx, shoulder, closed);
            _edge.Notch(w, h, ear, bottom, dx, shoulder, closed);
            _glow.Notch(w, h, ear, bottom, shoulder, closed);
            _banner.Notch(w, h, ear, bottom, dx, shoulder, closed);
            if (!ReferenceEquals(_island.Clip, _notch.Fill)) { _island.Clip = _notch.Fill; _outline.Data = _notch.Line; }
        }
        // A borda interna acompanha o mesmo contorno (mutável no Clássico) e o mesmo recorte do preenchimento.
        _innerRim.Data = _outline.Data;
        if (!ReferenceEquals(_innerRim.Clip, _island.Clip)) _innerRim.Clip = _island.Clip;
    }

    void Frame()
    {
        // Mola pode ultrapassar zero no fechamento rápido: geometria nunca recebe valor negativo
        // (Math.Clamp(x, 0, negativo) lançava ArgumentException e abortava o resto do quadro).
        double w = Math.Max(1, _w.Value), h = Math.Max(1, _h.Value);
        // A fase visual vira "assentada" quando todas as molas param (é o que os gestos leem). Antes vinha no fim do
        // quadro: o repouso só era aplicado no quadro seguinte, que podia não existir.
        if (_phase != Phase.Settled && _w.Settled && _h.Settled && _r.Settled
            && _miniO.Settled && _bannerO.Settled && _expO.Settled && _expS.Settled && _expY.Settled)
            _phase = Phase.Settled;
        bool settledNow = _phase == Phase.Settled && !_settledPainted;
        if (settledNow && (_st is St.Collapsed or St.Expanded) && _pendingMood.HasValue)
            Dispatcher.InvokeAsync(TryStartPending, DispatcherPriority.Background);
        EnsureLayout();          // medir uma vez por transição, nunca por quadro
        if (settledNow)
        {
            // Estado final: a raiz é redesenhada do zero uma vez, com a região já no tamanho do repouso. Sem isto
            // sobrava o desenho da transição (a "superfície antiga") nas bordas da silhueta nova.
            _settledPainted = true;
            // Recolhida também é vidro e precisa de foto nova. Só no repouso: a captura no meio do morph engasgava o recolhimento.
            if (_st == St.Expanded) QueueGlassCapture();
            else if (!RenderOnly) Dispatcher.InvokeAsync(CaptureBackdrop, DispatcherPriority.Background);
            _island.InvalidateVisual();
            _root.InvalidateVisual();
            RepaintWindow();
        }
        else if (_phase != Phase.Settled) _settledPainted = false;
        ApplyShape(w, h);        // escala do material + recorte/borda (geometria, sem layout)
        double mini = Math.Clamp(_miniO.Value, 0, 1);
        _banner.Fade(_bannerO.Value, _st != St.Banner, w / Math.Max(1, BannerWidth));
        // Relógio e olhos ocupam a mesma faixa. A passagem pelo centro é exclusiva.
        double reveal = Math.Clamp(_expO.Value, 0, 1);
        if (_phase != Phase.Settled && !_movingRail && reveal > 0)
        {
            // A curva da forma pode fechar antes do fade, sobretudo numa inversão.
            double room = Math.Min(w / Math.Max(1, PageWidth), h / Math.Max(1, PageHeight));
            double u = Math.Clamp((room - .45) / .47, 0, 1);
            reveal *= u * u * (3 - 2 * u);
        }
        _exp.Opacity = reveal;
        _topEyes.Opacity = Math.Max(0, reveal - mini);
        _mini.Opacity = Math.Max(0, mini - reveal);
        _edge.Show(_mini.Opacity, _banner.Opacity);      // a borda é da pílula; o balão só a vê no clarão do fim
        // A cápsula entra e sai junto com o conteúdo aberto, nas mesmas molas (fade, escala e subida): some no recolhido
        // (ela não pertence à pílula) e abre e recolhe igual à ilha.
        // A barra tem região nativa própria. Só a revele quando a borda estiver próxima,
        // sem deslocar os alvos de clique nem reconstruir a região a cada quadro.
        double near = _movingRail || _phase == Phase.Settled ? 1
            : Math.Clamp(1 - (PageWidth - w) / (2 * RailW), 0, 1);
        _railHost.Opacity = reveal * near * near * (3 - 2 * near);
        _railScale.ScaleX = _railScale.ScaleY = _expS.Value;
        if (settledNow)
        {
            _movingRail = false;
            UpdateRegion();
            SettleHeight();
        }
        // Na sobra da mola o corpo empurra a barra, em vez de passar por baixo dela.
        double push = (w - PageWidth) / 2;
        _railShift.X = _movingRail ? push : RailLoose ? Math.Max(0, push) : 0;
        _railShift.Y = _expY.Value;
        // A foto da barra fica parada em relação à tela, como a da ilha, enquanto a cápsula desliza.
        _railPhotoShift.X = -_railShift.X; _railPhotoShift.Y = -_railShift.Y;
        _railBirth.ScaleX = S.Animate && !SystemMotion.Snap
            ? Tz.Edge.RailBirth + (1 - Tz.Edge.RailBirth) * _railHost.Opacity : 1;
        // O conteúdo cresce e encolhe com a largura da forma: sem isto ela só destapava uma página já no tamanho final.
        double fit = _phase == Phase.Settled || _movingRail ? 1 : Math.Min(1, w / Math.Max(1, PageWidth));
        _expScale.ScaleX = _expScale.ScaleY = _expS.Value * fit;
        _expShift.Y = _expY.Value;
        UpdateCoverFlight(h);
        // O fade usa opacidade. Só sinalize a ocultação real depois do voo da capa,
        // mantendo a medição do layout para a próxima abertura.
        if (settledNow && _st != St.Expanded) _pageHost.Visibility = Visibility.Hidden;
        // A borda responde à física (identidade TzOrbity): espessa um pouco no movimento, volta ao repouso.
        // (espessura e não opacidade, para o repouso continuar idêntico ao de antes)
        _outline.StrokeThickness = 0.8 + Math.Round(Math.Min(0.35, (Math.Abs(_w.Velocity) + Math.Abs(_h.Velocity)) / 3000) * 20) / 20;   // passos de 0,05 px: invisível, mas não retessela o traço a cada quadro
        _innerRim.StrokeThickness = _outline.StrokeThickness * 2;
        double mw = Math.Max(1, CollapsedWidthNow - 2 * MiniEar);   // a pílula tem largura própria, não a da ilha medida
        if (Math.Abs(_mini.Width - Math.Round(mw)) > 0.2) _mini.Width = Math.Round(mw);   // só quando muda de verdade: menos layout por quadro
        // Sombra: o bitmap do halo só é montado quando ele vai aparecer (SyncShadowWindow → ApplyShadowBitmap).
        // Aqui, por quadro, não há conta nenhuma a fazer — era exatamente esta a que custava a abertura.
        SyncShadowWindow();
        ResizeCanvas();          // encolhe o canvas quando o recolhimento assenta
    }

    // ---------------- Interaction ----------------
    void OnPreviewDown(object sender, MouseButtonEventArgs e)
    {
        _activity = DateTime.Now;
        if (e.OriginalSource is DependencyObject d && FindParent<System.Windows.Controls.Primitives.TextBoxBase>(d) != null) EnableKeyboard();
        else if (e.OriginalSource is DependencyObject o) DropTextFocus(o);
    }

    /// <summary>
    /// Clicou fora de um campo de texto: o campo perde o foco de verdade (caret para de piscar, atalhos da ilha
    /// voltam) e o clique segue para o botão/aba que estava embaixo. Antes o foco ficava preso no editor: clicar
    /// em qualquer outro lugar da ilha não tirava o "modo de digitação" e as setas continuavam indo para a nota.
    /// </summary>
    void DropTextFocus(DependencyObject? clicked)
    {
        // Foco de teclado e foco lógico podem discordar (janela sem ativação): o campo pode ser o dono do texto
        // sem ser o foco de teclado, e era por isso que o caret continuava piscando depois do clique fora.
        var tb = TextBoxOf(Keyboard.FocusedElement) ?? TextBoxOf(FocusManager.GetFocusedElement(this));
        if (tb == null) return;
        // clicou dentro do próprio campo (ou no documento do editor): o foco fica onde está
        if (clicked != null && (clicked == tb || TextBoxOf(clicked) == tb)) return;
        // Sai dos dois focos: o RichTextBox só encerra o caret e devolve as setas quando nenhum deles aponta para ele.
        FocusManager.SetFocusedElement(this, this);
        if (tb.IsKeyboardFocusWithin) Keyboard.ClearFocus();
        if (clicked != null) Focus();      // o clique continua na ilha; ao desativar a janela, não reativa
    }

    static T? FindParent<T>(DependencyObject d) where T : DependencyObject
    {
        while (d != null)
        {
            if (d is T t) return t;
            // Elementos de texto (Run, Paragraph do RichTextBox) não são Visual: sobe pela árvore lógica.
            d = d is Visual || d is System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d)
                : d is FrameworkContentElement fce ? fce.Parent ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }

    public void EnableKeyboard()
    {
        int ex = Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE);
        Native.SetWindowLong(_hwnd, Native.GWL_EXSTYLE, ex & ~Native.WS_EX_NOACTIVATE);
        Activate();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        ReplyAway();
        DropTextFocus(null);                // clicar em outro app também encerra a digitação (caret e setas)
        _focusBack = IntPtr.Zero;
        if (CurrentPage() is HomePage { Editing: true } home) home.FinishEdit();     // e a edição aberta pelo atalho
        int ex = Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE);
        Native.SetWindowLong(_hwnd, Native.GWL_EXSTYLE, ex | Native.WS_EX_NOACTIVATE);
        if (_st == St.Expanded) ArmCollapse();
    }

    bool GestureOk => S.CollapsedGestures && _st == St.Collapsed && !_noExpand;
    static bool CtrlDown => Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl);

    void OnIslandMove(object sender, MouseEventArgs e)
    {
        // Ilha recolhida com mídia: arrastar para os lados troca de faixa (segure Ctrl para reposicionar a ilha).
        if (_mouseDown && e.LeftButton == MouseButtonState.Pressed && GestureOk && Svc.Media.HasSession && !CtrlDown)
        {
            var d = e.GetPosition(this) - _downPos;
            if (Math.Abs(d.X) >= 34 && Math.Abs(d.X) > Math.Abs(d.Y) * 1.4) { _mouseDown = false; _swiped = true; DoSwipe(d.X < 0); return; }
            if (d.Length >= 7) return;      // não deixa o "arrastar para mover" começar antes de o gesto poder acontecer
        }
        if (!_mouseDown || e.LeftButton != MouseButtonState.Pressed || !S.AllowDrag) return;
        if ((e.GetPosition(this) - _downPos).Length < 7) return;
        _mouseDown = false;
        StopCometIntro();
        _moving = true;
        BeginBond();
        try { DragMove(); } catch { } finally { _moving = false; }
        if (StartGlue()) return;     // pescoço inteiro: volta à borda por mola e grava ao chegar
        SaveDraggedPosition();
        SyncShadowWindow(true);      // o halo estava escondido durante o gesto: reaparece já no destino
    }

    void OnIslandUp(object sender, MouseButtonEventArgs e)
    {
        bool click = _mouseDown; _mouseDown = false;
        if (_swiped) { _swiped = false; return; }
        if (!click || (e.GetPosition(this) - _downPos).Length > 12) return;
        if (_st == St.Collapsed && S.ExpandOnClick) Expand();
        else if (_st == St.Banner) FollowBanner();
    }

    /// <summary>O balão foi clicado: leva ao que ele anuncia.</summary>
    internal void FollowBanner()
    {
        if (Replying) return;       // clicar no cartão não joga fora o que está sendo escrito
        _bannerT.Stop();
        if (_bannerItem?.Action == "news") OpenNews();
        else if (_bannerItem?.Action == "welcome") { ShowPage("home", false); Expand(); }
        else if (_bannerItem?.Action == "update") { SetState(St.Collapsed); _ = Svc.Updates.InstallAsync(); }
        else { ShowPage(_bannerItem?.Action == "orb" ? "orb" : "inbox", false); Expand(); }
    }

    // ---------------- Gestos na ilha recolhida ----------------
    void OnIslandWheel(object sender, MouseWheelEventArgs e)
    {
        if (!GestureOk) return;
        e.Handled = true; _activity = DateTime.Now;
        var a = Svc.Audio;
        if (a.Muted && e.Delta > 0) a.Muted = false;
        float v = Math.Clamp(a.Volume + (float)(e.Delta / 120.0 * 0.03), 0f, 1f);
        a.Volume = v;
        string ico = a.Muted || v <= 0.001f ? "volume-off" : v < 0.5f ? "volume-low" : "volume";
        ShowHud(ico, v, $"{Math.Round(v * 100)}", null);
    }

    void OnIslandMiddle(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle || !GestureOk) return;
        e.Handled = true; _activity = DateTime.Now;
        if (!Svc.Media.HasSession) { ShowHud("music", null, "", "Nada tocando"); return; }
        bool willPlay = !Svc.Media.Playing;
        Svc.Media.PlayPause();
        ShowHud(willPlay ? "play" : "pause", null, "", willPlay ? "Reproduzindo" : "Pausado");
    }

    void DoSwipe(bool next)
    {
        if (next) Svc.Media.Next(); else Svc.Media.Prev();
        ShowHud(next ? "skip-forward" : "skip-back", null, "", next ? "Próxima faixa" : "Faixa anterior");
        if (S.Animations)
        {
            MotionEngine.Jump(_miniShift, TranslateTransform.XProperty, next ? -12 : 12);
            MotionEngine.To(_miniShift, TranslateTransform.XProperty, 0, Tz.Springs.Sheet);
        }
    }

    void ShowHud(string icon, double? frac, string text, string? label)
    {
        _hudIcon.Child = Ico.Make(icon, 15, Brushes.White, 1.9);
        bool bar = frac != null;
        _hudTrack.Visibility = _hudFill.Visibility = bar ? Visibility.Visible : Visibility.Collapsed;
        _hudLabel.Visibility = bar ? Visibility.Collapsed : Visibility.Visible;
        _hudLabel.Text = label ?? ""; _hudText.Text = text;
        _hudFill.Background = _accent;
        _hudFrac = frac ?? 0; UpdateHudFill(_hud.Opacity <= 0.01);
        FadeHud(true);
        _hudT.Stop(); _hudT.Start();
    }

    /// <summary>Preenchimento por escala (sem passo de layout): no giro da roda a mola retargeta e a barra acompanha amortecida.</summary>
    void UpdateHudFill(bool snap = false)
    {
        double track = _hudBar.ActualWidth;
        if (track <= 0) return;
        if (double.IsNaN(_hudFill.Width) || Math.Abs(_hudFill.Width - track) > 0.5) _hudFill.Width = track;
        double s = Math.Max(4 / track, Math.Clamp(_hudFrac, 0, 1));
        if (snap || !S.Animations) MotionEngine.Jump(_hudScale, ScaleTransform.ScaleXProperty, s);
        else MotionEngine.To(_hudScale, ScaleTransform.ScaleXProperty, s, Tz.Springs.Sheet);
    }

    void FadeHud(bool on)
    {
        if (on) StopBlink();
        _hud.IsHitTestVisible = false;
        if (!S.Animations) MotionEngine.Jump(_hud, UIElement.OpacityProperty, on ? 1 : 0);
        else MotionEngine.To(_hud, UIElement.OpacityProperty, on ? 1 : 0, on ? Tz.Springs.Fade.With(2, 1.4) : Tz.Springs.Fade);
    }

    // ---------------- Cor dinâmica da capa ----------------
    void ApplyAccent()
    {
        var c = S.DynamicCoverColor ? Svc.Media.Accent : Colors.White;
        if (c == _accentTarget) return;
        _accentTarget = c;
        if (S.Animations) MotionEngine.ToColor(_accent, SolidColorBrush.ColorProperty, c, 600);
        else MotionEngine.SetColor(_accent, SolidColorBrush.ColorProperty, c);
    }

    void ArmCollapse()
    {
        _collapseT.Stop();
        if (S.PinIsland) return;             // ilha fixa: só recolhe quando o usuário soltar
        if (S.CollapseDelayMs <= 0 && !KeepOpen && !CursorOnIsland()) { Collapse(); return; }
        _collapseT.Interval = TimeSpan.FromMilliseconds(Math.Max(30, S.CollapseDelayMs));
        _collapseT.Start();
    }

    /// <summary>
    /// O ponteiro está sobre a ilha AGORA? Lido do cursor (GetCursorPos) e da mesma silhueta da região, em vez de
    /// confiar no estado de mouse do WPF: depois que a região passou a recortar só a pílula, o MouseLeave pode não
    /// ser entregue e o WPF ficava com IsMouseOver preso em true — a ilha abria e não se recolhia mais.
    /// </summary>
    bool CursorOnIsland()
    {
        if (!IsVisible) return false;
        if (!Native.GetCursorPos(out var pt)) return _island.IsMouseOver;
        var p = PointFromScreen(new Point(pt.X, pt.Y));
        double w = Math.Max(1, _w.Value), h = Math.Max(1, _h.Value), left = BodyLeft(w), top = _island.Margin.Top;
        double rb = Math.Clamp(_r.Value, 0, Math.Min(w, h) / 2);
        bool inside = Floating
            ? InsideSilhouette(p.X - left, p.Y - top, w, h, rb)
            : InsideNotch(p.X - left, p.Y - top, w, h, Math.Min(11, Math.Max(0, h * 0.3)), rb);
        if (_railClick is Point clicked)
        {
            if ((p - clicked).LengthSquared < 4) return true;
            _railClick = null;
        }
        return inside || OnRail(p) || OnTray(p);            // a barra e o painel também são "ilha" para o ponteiro
    }

    /// <summary>
    /// O ponteiro está sobre a cápsula da barra? Mesmo retângulo para o teste de clique (WM_NCHITTEST) e para o
    /// vigia do cursor, no lugar onde a cápsula é desenhada (<see cref="RailLeft"/>, <see cref="RailTop"/>).
    /// </summary>
    bool OnRail(Point p)
        => RailOn && InsideSilhouette(p.X - RailLeft - _railShift.X, p.Y - RailTop - _railShift.Y, RailW, RailDip, RailRadius);

    // Distância (DIP) em que o rosto já está quase todo virado: perto dos olhos o giro acompanha o ponteiro, e no
    // canto oposto da ilha aberta ele já chegou ao máximo.
    const double GazeReach = 90;

    /// <summary>Vira o rosto dos olhos da ilha aberta para o ponto <paramref name="p"/> (coordenadas de _exp).</summary>
    void FollowPointer(Point p)
    {
        if (!ShowTopEyes || _st != St.Expanded || !S.Animate || Game.QuietAnimations || _asleep || RenderOnly) return;
        GreetOnEyeHover(p);
        var face = _topEyes.TranslatePoint(new Point(_topEyes.ActualWidth / 2, _topEyes.ActualHeight / 2), _exp);
        var (x, y) = EyeBall.Aim(p.X - face.X, p.Y - face.Y, GazeReach);
        // Alvo igual não acorda o relógio (MouseMove e o vigia repetem a mesma posição).
        if (Math.Abs(x - _lookX.Target) < .001 && Math.Abs(y - _lookY.Target) < .001) return;
        _lookMovedAt = Environment.TickCount64;
        _lookX.To(x, 0, Tz.Springs.Gaze);
        _lookY.To(y, 0, Tz.Springs.Gaze);
        _gazeLoop.Kick();
    }

    void ResetGaze()
    {
        _overEyes = false;
        _gazeLoop.Stop();
        _lookX.Snap(0);
        _lookY.Snap(0);
        _lookMovedAt = _nextLid = 0;
        CancelLid();
        PaintTopEyes();
    }

    /// <summary>
    /// Vigia do recolhimento: roda a cada 200 ms ENQUANTO a ilha está aberta e olha o cursor de verdade. Assim o
    /// "mouse saiu" não depende de MouseLeave nem de MouseEnter: com a janela recortada na silhueta esses eventos
    /// podem não chegar (ou chegar fora de ordem e cancelar o recolhimento já armado).
    /// </summary>
    void WatchCursor()
    {
        if (_st != St.Expanded) { _hereT.Stop(); return; }
        // Reutiliza a vigilância da ilha para seguir o ponteiro também fora da janela.
        if (IsVisible && ShowTopEyes && !_exp.IsMouseOver && Native.GetCursorPos(out var pt))
            FollowPointer(_exp.PointFromScreen(new Point(pt.X, pt.Y)));
        TryLid();
        if (S.PinIsland) { _wasHovered = false; return; }
        if (CursorOnIsland()) { _wasHovered = true; _editAway = 0; return; }
        // Edição aberta pelo mouse: a ilha não tem o foco, então ir para outro app não chega aqui como evento.
        if (!IsActive && CurrentPage() is HomePage { Editing: true } editing)
        {
            long now = Environment.TickCount64;
            if (_editAway == 0) _editAway = now;
            if (now - _editAway >= EditAwayMs) { editing.FinishEdit(); RestAfterHomeEdit(editing); }
            return;
        }
        _editAway = 0;
        // "Em uso" (digitação, arrasto, menu) não arma nada: este vigia rearma sozinho quando o motivo acaba.
        if (_wasHovered && !KeepOpen && !_collapseT.IsEnabled) ArmCollapse();
    }

    /// <summary>
    /// Digitação em curso num campo de texto DESTA janela. O foco global não serve: o campo de outra janela
    /// (Configurações) deixaria a ilha presa aberta. E o foco de teclado da janela inteira também não serve: com
    /// WS_EX_NOACTIVATE o botão clicado fica com o foco para sempre e a ilha nunca se recolhia.
    /// </summary>
    bool TypingInIsland()
    {
        var tb = TextBoxOf(Keyboard.FocusedElement) ?? TextBoxOf(FocusManager.GetFocusedElement(this));
        return tb != null && FindParent<Window>(tb) == this;
    }

    /// <summary>
    /// "Ainda estou em uso": campo de texto focado, modo de edição do layout, cartão na mão, menu aberto ou
    /// captura de mouse (arrastar o volume na página de ambiente).
    /// </summary>
    bool KeepOpen => _edit || CurrentPage()?.KeepOpen == true || TypingInIsland() || _held != null
                     || _island.ContextMenu?.IsOpen == true || Mouse.Captured != null;

    void OnCollapseTick(object? s, EventArgs e)
    {
        _collapseT.Stop();
        if (_st != St.Expanded || S.PinIsland) return;
        if (KeepOpen) return;                  // o vigia do cursor rearma quando o uso terminar
        if (!CursorOnIsland()) { Collapse(); return; }
        // mouse parado em cima: só recolhe por inatividade, se isso estiver ligado
        double lim = S.IdleCollapseSeconds;
        if (lim > 0 && (DateTime.Now - _activity).TotalSeconds >= lim) { Collapse(); return; }
        _collapseT.Interval = TimeSpan.FromSeconds(1); _collapseT.Start();
    }

    // ---------------- Banner alert ----------------
    InboxItem? _bannerItem;
    bool _bannerHeld;               // mouse segurando o balão; vale também com as animações desligadas
    DateTime _bannerEnd;            // fim previsto sem o mouse
    DateTime _bannerHoldUntil;      // hora em que o balão sai mesmo se o cursor continuar em cima
    internal void ShowBanner(InboxItem it)
    {
        // Um aviso qualquer não toma o lugar do Orb no meio de um pedido: ele está nos Avisos. O importante passa.
        if (it.Action != "orb" && !it.Important && _orbStuck && _st == St.Banner && OrbOn) return;
        if (KeepReply(it)) return;
        _bannerItem = it;
        bool ear = FillOrb(it);
        if (!ear) _banner.Fill(it);
        _orbStuck = ear;
        if (_st == St.Expanded || Visibility != Visibility.Visible) return;
        bool open = _st == St.Banner;
        SetState(St.Banner, open && Math.Abs(_h.Target - BannerHeight) > .5 && !S.Animate);
        if (open) FitBanner();
        _banner.Stop();          // uma contagem anterior não vale para este aviso
        if (ear)
        {
            // Quem tira este balão é o fim da escuta (OnOrbMood), não o relógio nem o mouse.
            _bannerT.Stop();
            _bannerHeld = false;
            _bannerHoldUntil = _bannerEnd = DateTime.MinValue;
            return;
        }
        if (LiveBanner) _banner.Play(!open);
        double dur = it.Important ? S.BannerSeconds + 3 : S.BannerSeconds;
        if (it.Action is "news" or "welcome") dur = Math.Max(dur, 10);       // sai uma vez só: dá tempo de ver e clicar
        if (it.Reply.Length > 0) dur = Math.Max(dur, AskSeconds);       // é uma pergunta: dá tempo de ler e decidir
        if (it.Action == "orb") dur = Math.Max(dur, 2 + it.Text.Length / 15.0);      // dá tempo de ler a resposta
        _bannerT.Interval = TimeSpan.FromSeconds(dur);
        _bannerHoldUntil = DateTime.Now.AddSeconds(dur * 3);   // teto: nem sob o cursor passa disto
        _bannerT.Stop(); _bannerT.Start();
        _bannerHeld = false;
        _bannerEnd = DateTime.Now.AddSeconds(dur);
        if (LiveBanner) _banner.Countdown(dur);
        if (!RenderOnly && CursorOnIsland()) HoldBanner();     // nasceu embaixo do mouse: não haverá MouseEnter
    }

    /// <summary>O texto mudou de tamanho com o balão já aberto: a forma acompanha.</summary>
    void FitBanner()
    {
        if (_st != St.Banner || Math.Abs(_h.Target - BannerHeight) <= .5) return;
        if (!S.Animate) { SetState(St.Banner, true); return; }
        ResizeCanvas();
        _h.To(BannerHeight);
        UpdateHeaderFrost();
        _loop.Kick();
    }

    bool LiveBanner => S.Animate && (!RenderOnly || StressTransitions);

    /// <summary>Mouse em cima: o balão espera (até o teto) e volta a olhar se o mouse ainda está ali. Não depende do MouseLeave.</summary>
    void HoldBanner()
    {
        _bannerHeld = true;
        if (LiveBanner) _banner.Hold();
        _bannerT.Stop();
        _bannerT.Interval = TimeSpan.FromMilliseconds(250);
        _bannerT.Start();
    }

    /// <summary>Folha de quadros: monta o aviso e anda a entrada (e a saída, depois de <paramref name="leave"/>) à mão até <paramref name="t"/>.</summary>
    internal void ShotBanner(InboxItem it, double t, double left = 1, double leave = double.MaxValue)
    {
        SetState(St.Collapsed, true);
        _bannerItem = it;
        _banner.Fill(it);
        SetState(St.Banner);
        _banner.Stop();
        _banner.Play(true);
        const double dt = 1 / 120d;
        double now = 0;
        for (; now < Math.Min(t, leave) - 1e-9; now += dt) { Walk(); _banner.Seek(now + dt); }
        _banner.ShotLeft(left);
        if (leave < t)
        {
            SetState(St.Collapsed);
            for (; now < t - 1e-9; now += dt) Walk();
        }
        _loop.Stop();
        MotionHost.Detach(_banner);

        void Walk()
        {
            foreach (var s in new[] { _w, _h, _r, _miniO, _bannerO, _expO, _expS, _expY }) s.Step(dt);
            Frame();
        }
    }

    // ---------------- Pílula recolhida: horário + faixa ao vivo ----------------
    public void RefreshMini()
    {
        // Com a ilha ABERTA a pílula está em opacidade 0: recalcular a faixa ao vivo ali é trabalho para ninguém ver
        // (o relógio do foco chama isto 4×/s e cada evento de mídia também). Quem volta ao recolhido chama
        // RefreshMini no fim do SetState, então a pílula nunca aparece com dado velho.
        if (_st == St.Expanded || !CanPollPages) return;
        // Os eventos de mídia chegam de tarefas assíncronas sem "await": uma exceção aqui sumiria sem deixar rastro. Por isso o log.
        try { UpdateClock(); UpdateLive(); }
        catch (Exception e) { Log.Write(e); }
        ScheduleTick();          // a faixa ao vivo pode ter mudado: 1 s para quem conta segundos, senão a virada do minuto
    }

    /// <summary>Horário atual (hora e minuto) no centro da pílula. Só troca o texto quando o minuto vira.</summary>
    void UpdateClock()
    {
        string t = DateTime.Now.ToString("HH:mm");
        if (t == _miniClockText) return;
        _miniClockText = t;
        _miniClock.Text = t;
    }

    // O módulo Mídia controla só a página e o ícone da barra. A pílula recolhida mostra capa e espectro sempre
    // que houver música tocando, mesmo com o módulo desligado.
    static bool MediaPlaying() => Svc.Media.ShowInPill;

    /// <summary>Decide o que a ilha recolhida mostra (compromisso, mídia, timer, download ou combinação) e reorganiza a faixa quando isso muda.</summary>
    void UpdateLive()
    {
        bool media = MediaPlaying();
        var info = S.IsOn("focus") ? Svc.Focus.Primary() : null;
        bool timer = info != null;
        var ag = AgendaNow();
        var dm = Svc.Downloads;
        bool dl = S.ShowDownloadProgress && S.WatchDownloads && (dm.Active || dm.JustFinished);
        var mode = PickLive(ag != null, media, timer, dl);
        UpdateAgenda(ag);
        if (ag != null) TellAgenda(ag.Value.ev, mode);
        UpdateDownload(dl);

        if (mode is Live.Media or Live.Both) UpdateLiveArt();
        _miniEq.Playing = media;
        bool animateEdge = S.Animate && !RenderOnly;
        if (info == null) _edge.Clear(animateEdge);
        else
        {
            double seconds = info.Kind switch
            {
                LiveKind.Timer => Svc.Focus.Timer.Total.TotalSeconds,
                LiveKind.Pomodoro => Svc.Focus.Pomo.Total.TotalSeconds,
                _ => 60
            };
            // O próprio Tick do foco atualiza a borda; o movimento entre tiques é dela.
            _edge.Set(info.Kind, EdgeValue(info.Kind), seconds, animateEdge, animateEdge && !Eco.Active && !Game.QuietAnimations);
        }
        if (timer)
        {
            if (_tText.Text != info!.Time) _tText.Text = info.Time;
            string ex = info.Extra > 0 ? "+" + info.Extra : "";
            if (_tExtra.Text != ex)
            {
                _tExtra.Text = ex;
                _tExtra.Visibility = ex.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        if (mode != _live)
        {
            var prev = _live; _live = mode;
            Log.Write($"ilha recolhida: {prev} -> {mode} (mídia: sessão={Svc.Media.HasSession} tocando={Svc.Media.Playing}; timer={(info == null ? "nenhum" : info.Kind.ToString())})");
            LayoutLive(mode);
            // Só a primeira passada (abertura, com a pílula ainda nascendo) salta; dali em diante a faixa entra e
            // sai animada. Sem isso a primeira faixa aparecia sem fade, e nos renders/"--shot" a opacidade ainda
            // estaria em 0 quando a imagem é capturada.
            bool first = !_liveReady;
            _liveReady = true;
            double o = mode == Live.None ? 0 : 1;
            if (first || !S.Animations)
                MotionEngine.Jump(_miniLive, UIElement.OpacityProperty, o);
            else if (prev == Live.None || mode == Live.None)
                MotionEngine.To(_miniLive, UIElement.OpacityProperty, o, Tz.Springs.Settle);
            else   // trocou de combinação: a faixa some e volta já reorganizada
            {
                MotionEngine.Jump(_miniLive, UIElement.OpacityProperty, 0);
                MotionEngine.To(_miniLive, UIElement.OpacityProperty, 1, Tz.Springs.Fade, 0.05);
            }
        }
        // A largura segue a faixa e os textos dela ("9" virando "10 min", título novo). Vale também no meio do
        // recolhimento: o SetState calcula a largura antes deste UpdateLive (o RefreshMini roda no fim dele), então
        // sem isto a pílula ficava na largura do estado anterior e cortava ícone e texto nas bordas.
        double before = _liveExtra;
        MeasureLiveWidth();
        if (_st == St.Collapsed && Math.Abs(_liveExtra - before) > 0.5)
        {
            if (S.Animations) { _w.To(CollapsedWidthNow, 0, 380, 24); _loop.Kick(); }
            else _w.Snap(CollapsedWidthNow);
        }
        SyncMiniSpectrum();
    }

    void SyncMiniSpectrum() =>
        _miniEq.Running = CanPollPages && _st == St.Collapsed && _live is Live.Media or Live.Both
            && Svc.Media.Playing && !Eco.Active && !Game.QuietAnimations;

    // ---------------- Próximo compromisso ----------------
    (CalEvent ev, TimeSpan left)? AgendaNow()
    {
        int m = S.AgendaAlertMinutes;
        if (m <= 0) return null;
        var now = DateTime.Now;
        var ev = Svc.Calendar.Between(now.AddMinutes(-1), now.AddMinutes(m)).Where(e => !e.AllDay && e.Start > now.AddSeconds(-60)).OrderBy(e => e.Start).FirstOrDefault();
        return ev == null ? null : (ev, ev.Start - now);
    }

    void UpdateAgenda((CalEvent ev, TimeSpan left)? ag)
    {
        if (ag == null) { _agendaKey = ""; return; }
        var (ev, left) = ag.Value;
        bool soon = left.TotalMinutes <= 5;
        string key = ev.Title + "|" + ev.Start.Ticks;
        if (key != _agendaKey || soon != _agendaSoon || _aIcon.Child == null)
        {
            _agendaKey = key; _agendaSoon = soon;
            _aIcon.Child = Ico.Make("calendar", 15, soon ? K.Orange : Brushes.White, 1.8);
            _aTitle.Text = string.IsNullOrWhiteSpace(ev.Title) ? "Compromisso" : ev.Title;   // inteiro: a pílula mede e alarga
            _aTime.Foreground = soon ? K.Orange : K.Dim;
        }
        _aTime.Text = left.TotalSeconds <= 0 ? "agora" : left.TotalMinutes > 5 ? $"em {Math.Ceiling(left.TotalMinutes)} min" : "em " + K.Fmt(TimeSpan.FromSeconds(Math.Ceiling(left.TotalSeconds)));
    }

    /// <summary>
    /// Com a pílula ocupada por música ou timer, o compromisso é avisado uma vez por banner. Vale mesmo no Não perturbar:
    /// é o alerta que o próprio usuário configurou, como o alarme do Timer.
    /// </summary>
    void TellAgenda(CalEvent ev, Live mode)
    {
        // À vista na própria pílula não conta como avisado: a música pode começar e tomar o lugar.
        if (mode == Live.Agenda || RenderOnly || _agendaTold == _agendaKey) return;
        _agendaTold = _agendaKey;
        string title = _aTitle.Text, text = $"Começa às {ev.Start:HH:mm}.";
        // Fora desta passada: o banner muda o estado da ilha, e aqui a faixa ainda está sendo montada.
        Dispatcher.InvokeAsync(() => Hub.Notify("Agenda", title, text, important: true, bypassDnd: true), DispatcherPriority.Background);
    }

    // ---------------- Download ao vivo ----------------
    void UpdateDownload(bool on)
    {
        var dm = Svc.Downloads;
        if (on && dm.Active)
        {
            if (_dIcon.Child == null) _dIcon.Child = Ico.Make("download", 15, Brushes.White, 1.9);
            string t = DownloadMonitor.FormatBytes(dm.TotalBytes) + (dm.TotalSpeed > 1024 ? " · " + DownloadMonitor.FormatSpeed(dm.TotalSpeed) : "");
            if (dm.Count > 1) t += $" +{dm.Count - 1}";
            if (_dText.Text != t) _dText.Text = t;
            if (!_dlRunning) StartDlBar();
        }
        else if (on && dm.JustFinished)
        {
            if (_dlRunning && !_dlFinishing) FinishDlBar();
        }
        else if (_dlRunning || _dlFinishing) StopDlBar();
    }

    double DlWidth => Math.Max(40, _mini.Width - 48);

    void StartDlBar()
    {
        _dlRunning = true; _dlFinishing = false;
        double w = DlWidth, seg = Math.Max(30, w * 0.38);
        MotionEngine.Jump(_dlScale, ScaleTransform.ScaleXProperty, seg / w);
        _dlFill.Background = _accent;                     // acompanha a cor da capa quando há música
        _dlSweep?.Stop();
        _dlSweep = MotionEngine.Wave(_dlShift, TranslateTransform.XProperty, t =>
        {
            double k = (t * 1000 % 1150) / 1150;           // varredura em laço, sem storyboard infinito
            return -seg + (w + seg) * (0.5 - 0.5 * Math.Cos(Math.PI * k));
        });
        if (S.Animations) MotionEngine.To(_dlBar, UIElement.OpacityProperty, 1, Tz.Springs.Fade);
        else MotionEngine.Jump(_dlBar, UIElement.OpacityProperty, 1);
    }

    /// <summary>O arquivo terminou de verdade: a barra enche até o fim (verde) e some.</summary>
    void FinishDlBar()
    {
        _dlFinishing = true;
        _dlSweep?.Stop(); _dlSweep = null;
        MotionEngine.Jump(_dlShift, TranslateTransform.XProperty, 0);
        _dlFill.Background = K.Green;
        if (S.Animations) MotionEngine.To(_dlScale, ScaleTransform.ScaleXProperty, 1, Tz.Springs.Sheet);
        else MotionEngine.Jump(_dlScale, ScaleTransform.ScaleXProperty, 1);
    }

    void StopDlBar()
    {
        _dlRunning = _dlFinishing = false;
        _dlSweep?.Stop(); _dlSweep = null;
        MotionEngine.To(_dlBar, UIElement.OpacityProperty, 0, Tz.Springs.Fade);
        MotionEngine.To(_dlScale, ScaleTransform.ScaleXProperty, 0, Tz.Springs.Fade, 0.1);
    }

    /// <summary>
    /// Slot da mídia na pílula recolhida: a capa da faixa (canto arredondado) e, quando não há capa, o ícone de
    /// música/vídeo. Desenha só quando o que está lá muda: a capa é comparada por referência (o serviço só cria uma
    /// nova na troca de faixa) e o ícone, pelo id. Nada é decodificado por quadro.
    /// </summary>
    void UpdateLiveArt()
    {
        var m = Svc.Media;
        if (m.Cover == null) m.PollCover();   // capa atrasada: o serviço decide o espaçamento das tentativas
        object art = (object?)m.Cover ?? (m.Platform != VideoPlatform.None ? Ico.PlatformIcon(m.Platform) : m.IsVideo ? "video" : "music");
        if (Equals(art, _liveArt)) return;
        bool animate = _liveArt != null && S.Animate && !RenderOnly;
        _liveArt = art;
        _mIcon.Child = m.Cover is { } cover ? CoverThumb(cover) : Ico.Make((string)art, 16, Brushes.White, 1.8);
        if (animate) Motion.SwapTrack(_mIcon);   // troca de faixa na pílula: a arte nova desliza e entra com fade
    }

    /// <summary>
    /// Miniatura da capa com canto arredondado e a proporção dela: música fica quadrada (22×22), vídeo 16:9 ganha
    /// um slot mais largo (39×22) sem cortar as laterais. A largura é limitada para uma capa ultrawide não empurrar
    /// a hora.
    /// </summary>
    static Border CoverThumb(BitmapImage cover)
    {
        // Na pílula baixa a capa encolhe junto; com 28 DIP ou mais é a de sempre. 54 de largura comporta 21:9.
        double H = PillArt(S.CollapsedHeight), maxW = 54 * H / 22;
        double w = Math.Round(Math.Clamp(H * MediaFit.Aspect(cover.PixelWidth, cover.PixelHeight), H, maxW));
        var host = new Border
        {
            Width = w, Height = H, Background = K.CardStrong, VerticalAlignment = VerticalAlignment.Center,
            Child = new Image { Source = cover, Stretch = Stretch.Uniform, SnapsToDevicePixels = false }
        };
        RenderOptions.SetBitmapScalingMode((Image)host.Child, BitmapScalingMode.HighQuality);
        return K.RoundClip(host, 7 * H / 22);
    }

    /// <summary>Altura da capa na pílula: 3 DIP de respiro em cima e embaixo, até o tamanho cheio.</summary>
    internal static double PillArt(double height) => Math.Clamp(height - 6, 8, 22);

    /// <summary>Peças da pílula que tinham altura fixa: abaixo de 28 DIP encolhem com ela.</summary>
    void FitPill()
    {
        double h = S.CollapsedHeight;
        if (_pillFor == h) return;
        _pillFor = h;
        _miniEq.Height = Math.Clamp(h - 9, 8, 15);
        _dlBar.Height = h < 28 ? 2 : 3;
        _dlBar.Margin = new Thickness(24, 0, 24, h < 28 ? 2 : 4);
        _liveArt = null;                 // a capa é refeita no tamanho novo pelo RefreshMini
    }
    double _pillFor = double.NaN;

    void LayoutLive(Live m)
    {
        _liveL.Children.Clear(); _liveR.Children.Clear();
        if (m is not (Live.Media or Live.Both))
        {
            _mIcon.Child = null;
            _liveArt = null;
        }
        bool both = m == Live.Both;
        // O horário ocupa o centro: a faixa ao vivo encosta nas bordas para não passar por baixo dos números.
        _liveL.Margin = m == Live.None ? new Thickness(18, 0, 0, 0) : new Thickness(10, 0, 0, 0);
        _liveR.Margin = m == Live.None ? new Thickness(0, 0, 18, 0) : new Thickness(0, 0, 10, 0);
        _miniEq.Margin = new Thickness(both ? 8 : 0, 0, 0, 0);
        if (m == Live.Media) { _liveL.Children.Add(_mIcon); _liveR.Children.Add(_miniEq); }
        else if (m == Live.Timer) AddTimer(_liveR);
        else if (m == Live.Agenda) { _liveL.Children.Add(_aIcon); _liveL.Children.Add(_aTitle); _liveR.Children.Add(_aTime); }
        else if (m == Live.Download) { _liveL.Children.Add(_dIcon); _liveR.Children.Add(_dText); }
        // Com os dois, a mídia fica inteira à esquerda (capa e espectro) e o tempo à direita.
        else if (both) { _liveL.Children.Add(_mIcon); _liveL.Children.Add(_miniEq); AddTimer(_liveR); }

        // O tempo fica sempre no canto direito, com mídia ou sozinho; o tipo e o andamento são da borda.
        void AddTimer(Panel side)
        {
            side.Children.Add(_tText);
            side.Children.Add(_tExtra);
        }
    }

    static double EdgeValue(LiveKind kind) => kind switch
    {
        LiveKind.Timer when Svc.Focus.Timer.Running => Svc.Focus.Timer.Progress,
        LiveKind.Pomodoro when Svc.Focus.Pomo.Running => Svc.Focus.Pomo.Progress,
        LiveKind.Stopwatch when Svc.Focus.Watch.Running => Svc.Focus.Watch.Elapsed.TotalSeconds / 60 % 1,   // a volta é o minuto
        _ => double.NaN
    };

    /// <summary>Fim natural de timer ou Pomodoro: clarão na borda, por cima do balão que abre.</summary>
    void FlashEdge()
    {
        if (_st != St.Expanded && !RenderOnly && S.Animate && IsVisible && S.IsOn("focus")) _edge.Finish();
    }

    /// <summary>Um tique por segundo para tudo que só precisa da ordem dos segundos.</summary>
    void OnSlowTick()
    {
        _tickT.Stop();
        ObserveEyeEvents();
        long now = Environment.TickCount64;
        if (now >= _nextBlink)
        {
            NextBlinkAt();
            if (S.EyesEnabled) StartScheduledMood();
        }
        // Perf.Sample faz um refresh do processo e duas leituras de GetGuiResources: só com o medidor na tela.
        // No --bench não é preciso: a rodada mede o intervalo inteiro e amostra uma vez, no fim (ArmRound).
        if (_statsOn) Perf.Sample();
        if (_st == St.Collapsed) RefreshMini();
        else ScheduleTick();
        MaybeDeepRest(now);
        if (_statsOn) UpdateStats();
    }

    // ---------------- Repouso profundo (Fase 7) ----------------
    internal const long DeepRestIdleMs = 45_000, DeepRestCooldownMs = 300_000;
    long _lastDeepRest = long.MinValue / 2;

    /// <summary>
    /// Regra pura do repouso profundo: só recolhida, assentada, sem edição/ página que exige ficar aberta e
    /// após 45 s sem uso; no máximo uma vez a cada 5 min. Não cria relógio novo: é conferida no tique lento.
    /// </summary>
    internal static bool ShouldDeepRest(bool collapsed, bool settled, bool edit, bool keepOpen, bool asleep,
        long idleMs, long sinceLastRestMs)
        => collapsed && settled && !edit && !keepOpen && !asleep
           && idleMs >= DeepRestIdleMs && sinceLastRestMs >= DeepRestCooldownMs;

    void MaybeDeepRest(long now)
    {
        long idle = (long)(DateTime.Now - _activity).TotalMilliseconds;
        long since = now - _lastDeepRest;
        if (!ShouldDeepRest(_st == St.Collapsed, _phase == Phase.Settled, _edit, KeepOpen, _asleep, idle, since)) return;
        DeepRest(now);
    }

    void DeepRest(long now)
    {
        _lastDeepRest = now;
        // Em repouso profundo nem as páginas preservadas por estado ficam: a próxima abertura reconstrói.
        try { DropHiddenPages(deepRest: true); } catch (Exception e) { Log.Write(e); }
        Svc.ReleaseRestCaches();
        // Coleta compactante fora do caminho de quadro: devolve ao SO o que as páginas/imagens soltas deixaram.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false, compacting: true);
        Log.Write("repouso profundo: caches de serviços liberados");
    }

    long _tickDue;
    int _tickCadence;
    bool _closed;

    // Eventos frequentes não devem adiar um tique já marcado. A tolerância cobre
    // a diferença de resolução entre o relógio de parede e o contador monotônico.
    internal static bool KeepTick(long remainingMs, long wantedMs, int previousCadence, int cadence)
        => previousCadence == cadence && remainingMs <= wantedMs + 20;

    void ScheduleTick()
    {
        if (!CanPollPages) { _tickT.Stop(); return; }
        bool fast = _statsOn || (_st == St.Collapsed &&
            (_live is Live.Timer or Live.Both or Live.Agenda or Live.Download
             || (_live == Live.Media && Svc.Media.WantsCoverRetry)));
        int cadence = fast ? (Eco.Active || Game.PauseServices ? 4000 : 1000) : 0;
        long now = Environment.TickCount64;
        long delay = cadence;
        if (cadence == 0)
        {
            var clock = DateTime.Now;
            delay = (60 - clock.Second) * 1000 - clock.Millisecond + 20;
        }
        delay = Math.Max(1, Math.Min(delay, _nextBlink - now));
        if (_tickT.IsEnabled && KeepTick(_tickDue - now, delay, _tickCadence, cadence)) return;
        _tickCadence = cadence;
        _tickDue = now + delay;
        _tickT.Interval = TimeSpan.FromMilliseconds(delay);
        _tickT.Start();
    }

    // ---------------- Medidor de quadro (Etapa 0) ----------------
    void ToggleStats()
    {
        _statsOn = !_statsOn;
        ScheduleTick();
        _statsBox.Visibility = _statsOn ? Visibility.Visible : Visibility.Collapsed;
        if (_statsOn) UpdateStats();
    }

    void UpdateStats() => _statsText.Text = MotionStats.Line();

    // ---------------- Fullscreen monitoring ----------------
    static readonly HashSet<string> ScreenshotApps = new(StringComparer.OrdinalIgnoreCase)
    {
        "ScreenClippingHost", "SnippingTool", "ScreenSketch", "ShareX", "Greenshot", "Lightshot", "flameshot",
        "PicPick", "Snagit32", "SnagitCapture", "SnagitEditor", "Screenpresso", "Gyazo", "GyazoReplay", "Monosnap"
    };

    static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"
    };

    bool IsForegroundFullscreen(out string app)
    {
        app = "";
        try
        {
            var h = Native.GetForegroundWindow();
            if (h == IntPtr.Zero || h == _hwnd || SettingsWindow.IsWindow(h)) return false;   // F11 nos Ajustes não é um jogo
            var sb = new System.Text.StringBuilder(64);
            Native.GetClassName(h, sb, 64);
            if (ShellClasses.Contains(sb.ToString())) return false;      // área de trabalho e barra de tarefas não contam
            if (!Native.GetWindowRect(h, out var r)) return false;
            var scr = System.Windows.Forms.Screen.FromHandle(h).Bounds;
            var mine = System.Windows.Forms.Screen.FromHandle(_hwnd).Bounds;
            if (scr != mine) return false;                                // tela cheia em outro monitor não esconde a ilha
            // Janela sem bordas que cobre o monitor inteiro tem a mesma caixa da tela cheia exclusiva.
            if (r.Left > scr.Left || r.Top > scr.Top || r.Right < scr.Right || r.Bottom < scr.Bottom) return false;
            app = Game.AppOf(h);
            return true;
        }
        catch { return false; }
    }

    IntPtr _fgHook, _minHook;
    Native.WinEventProc? _fgProc, _minProc;      // os delegados precisam viver enquanto os hooks existirem
    (IntPtr h, Native.RECT r) _behind;           // última janela em primeiro plano vista, para notar maximizar/restaurar

    /// <summary>
    /// O hook de EVENT_SYSTEM_FOREGROUND dá a resposta imediata quando a janela em primeiro plano muda; a varredura
    /// de 2 s cobre entrar/sair de tela cheia sem troca de janela (F11, jogo exclusivo).
    /// </summary>
    void HookForeground()
    {
        if (_fgHook != IntPtr.Zero) return;
        _fgProc = (_, _, _, _, _, _, _) => Dispatcher.InvokeAsync(CheckFullscreen, DispatcherPriority.Background);
        // EVENT_SYSTEM_MINIMIZESTART/END: minimizar uma janela que não está em primeiro plano não troca o foco.
        _minProc = (_, _, _, _, _, _, _) => Dispatcher.InvokeAsync(GlassBehindChanged, DispatcherPriority.Background);
        try
        {
            _fgHook = Native.SetWinEventHook(0x0003, 0x0003, IntPtr.Zero, _fgProc, 0, 0, 0x0002);    // OUTOFCONTEXT | SKIPOWNPROCESS
            _minHook = Native.SetWinEventHook(0x0016, 0x0017, IntPtr.Zero, _minProc, 0, 0, 0x0002);
        }
        catch (Exception e) { Log.Write(e); }
    }

    /// <summary>Outra janela em primeiro plano, ou a mesma em outro lugar/tamanho: a foto do vidro ficou velha.</summary>
    void WatchBehind()
    {
        if (!CanCaptureGlass) return;
        IntPtr h = Native.GetForegroundWindow();
        Native.GetWindowRect(h, out var r);
        if (_behind.h == h && _behind.r.Equals(r)) return;
        _behind = (h, r);
        GlassBehindChanged();
    }

    void CheckFullscreen()
    {
        if (_closed || _asleep) return;
        // Antes: SHQueryUserNotificationState com o estado 2 (BUSY), que dispara com o foco na área de trabalho e em outras janelas
        // grandes, fazendo a ilha sumir. Agora só conta tela cheia de verdade: janela em primeiro plano cobrindo o monitor da ilha
        // (ignorando desktop e barra de tarefas) ou os estados D3D/apresentação do Windows.
        if (RenderOnly) return;
        WatchBehind();
        bool fs = IsForegroundFullscreen(out string app);
        bool exclusive = false;
        try { if (Native.SHQueryUserNotificationState(out int st) == 0) { exclusive = st == 3; if (!fs) fs = st is 3 or 4; } } catch { }
        // Estado D3D/apresentação: a janela em primeiro plano não cobre o monitor, mas ainda é o app do jogo.
        if (fs && app.Length == 0) app = Game.ForegroundApp();
        // A camada de captura de tela (Win+Shift+S, Print Screen, ShareX...) cobre a tela inteira, mas não é um app em tela cheia:
        // a ilha deve continuar visível para sair no print.
        if (fs && ScreenshotApps.Contains(app)) { fs = false; app = ""; }
        switch (S.Fullscreen)
        {
            case FullscreenMode.Hide:
                _noExpand = fs;
                var want = fs ? Visibility.Hidden : Visibility.Visible;
                if (Visibility != want) Visibility = want;
                break;
            case FullscreenMode.NoExpand:
                _noExpand = fs; if (fs && _st == St.Expanded) Collapse(); break;
            default: _noExpand = false; break;
        }
        // Modo jogo depois do estado da ilha: ao sair do jogo, o resumo dos avisos segurados já encontra a ilha visível.
        Game.Evaluate(fs, app, fs && GameSense.Now(exclusive), S.Fullscreen == FullscreenMode.Hide);
        // A varredura fica ligada enquanto a ilha está acordada: entrar em tela cheia sem trocar de janela
        // (F11, jogo em tela cheia exclusiva) não dispara o hook de foreground, e antes a ilha só sumia no
        // próximo Alt+Tab. O hook continua dando a resposta imediata quando a janela em primeiro plano muda.
        // Com o modo jogo ligado ela também roda no modo "Normal" em tela cheia, para detectar o jogo.
        // E com o vidro, para notar a janela da frente sendo movida ou maximizada (WatchBehind).
        if (_asleep || (S.Fullscreen == FullscreenMode.Keep && !S.GameMode && !CanCaptureGlass)) _fsWatch.Stop();
        else if (!_fsWatch.IsEnabled) _fsWatch.Start();
    }

    // ---------------- Cometa ao abrir ----------------
    // Reversão: apague Core/Motion/CometIntro.cs, Ui/CometStage.cs, Ui/CometIntroWindow.cs, esta região e a opção CometIntro
    // (AppSettings/SettingsWindow e os tokens Tz.Comet/Tz.Springs.Comet); nada mais depende disso.

    /// <summary>Agenda o cometa de abertura: uma vez por sessão, com a opção ligada e animações permitidas.</summary>
    void StartCometIntro()
    {
        if (!CometIntro.Allowed(S, RenderOnly, Settings.Ephemeral, _cometPlayed, IsVisible)) return;
        _cometPlayed = true;
        _introOn = true;
        _island.Opacity = 0;                       // a pílula só aparece na batida
        Dispatcher.InvokeAsync(() => PlayCometIntro(), DispatcherPriority.ApplicationIdle);
    }

    void PlayCometIntro(bool force = false)
    {
        if (!_introOn) return;
        try
        {
            if (_hwnd != IntPtr.Zero && IsVisible)
            {
                var comet = new CometIntroWindow(_hwnd, _island.Margin.Top, CometSilhouette(), _introScale, force, ShowTopEyes);
                comet.Impact += OnCometImpact;
                comet.Done += OnCometDone;
                _cometIntro = comet;
                comet.Show();
                comet.Play();
                return;
            }
        }
        catch (Exception e) { Log.Write(e); }
        StopCometIntro();
    }

    /// <summary>Corpo da ilha recolhida, para a coroa de luz: no Clássico sem os ombros e com o topo reto na borda.</summary>
    CometShape CometSilhouette()
    {
        var (w, h, r) = Target(St.Collapsed);
        if (Floating)
        {
            double round = HitRegion.Radius(r, w, h);
            return new CometShape(w, h, round, round);
        }
        double ear = HitRegion.Ear(h), bottom = HitRegion.NotchBottom(r, w, h, ear);
        return new CometShape(Math.Max(1, w - 2 * ear), h, Detached ? bottom : 0, bottom);
    }

    /// <summary>A batida: a ilha nasce do ponto de impacto com a mola da intensidade atual.</summary>
    void OnCometImpact()
    {
        if (!_introOn) return;
        _introOn = false;
        // Jump descarta a velocidade de uma abertura anterior antes de a mola assumir.
        MotionEngine.Jump(_introScale, ScaleTransform.ScaleXProperty, CometIntro.IslandFrom(S.MotionIntensity));
        MotionEngine.Jump(_introScale, ScaleTransform.ScaleYProperty, CometIntro.IslandFromY(S.MotionIntensity));
        var spring = CometIntro.IslandSpring(S.MotionIntensity);
        SetIntroRoom(Math.Ceiling(Target(St.Collapsed).w / 2 * CometIntro.Overshoot(S.MotionIntensity)));
        MotionEngine.To(_introScale, ScaleTransform.ScaleXProperty, 1, spring, done: () => SetIntroRoom(0));
        MotionEngine.To(_introScale, ScaleTransform.ScaleYProperty, 1, CometIntro.IslandSpringY(S.MotionIntensity));
        MotionEngine.Jump(_island, UIElement.OpacityProperty, 0);
        MotionEngine.To(_island, UIElement.OpacityProperty, 1, Tz.Springs.CometFade);
        // Despertar: a ilha continua de onde a bolinha parou, de olhos fechados.
        if (ShowTopEyes) WakeEyes();
    }

    void OnCometDone()
    {
        if (_introOn) { _introOn = false; _island.Opacity = 1; _introScale.ScaleX = _introScale.ScaleY = 1; }
        if (_cometIntro is not { } comet) return;
        _cometIntro = null;
        comet.Impact -= OnCometImpact;
        comet.Done -= OnCometDone;
        try { comet.Close(); } catch (Exception e) { Log.Write(e); }
    }

    /// <summary>Botão "Pré-visualizar cometa" nas Configurações: recolhe a ilha e toca o cometa na hora, sem gravar nem gastar a abertura.</summary>
    void PreviewCometIntro()
    {
        if (RenderOnly || !IsVisible || !S.Animate) return;
        StopCometIntro();
        if (_st != St.Collapsed) SetState(St.Collapsed, true);
        _introOn = true;
        ResetCometIsland(0);
        PlayCometIntro(force: true);
    }

    /// <summary>Cancela o cometa (ilha fechada, escondida ou aberta antes da batida): a ilha aparece direto.</summary>
    void StopCometIntro()
    {
        if (!_introOn && _cometIntro == null) return;
        _introOn = false;
        ResetCometIsland(1);
        OnCometDone();
    }

    /// <summary>Ilha na escala natural e com a opacidade pedida, sem animação (nem velocidade) pendente.</summary>
    void ResetCometIsland(double opacity)
    {
        MotionEngine.Jump(_introScale, ScaleTransform.ScaleXProperty, 1);
        MotionEngine.Jump(_introScale, ScaleTransform.ScaleYProperty, 1);
        MotionEngine.Jump(_island, UIElement.OpacityProperty, opacity);
        SetIntroRoom(0);
    }

    /// <summary>Alarga a região de clique pela sobra do quique: uma troca na batida e outra no repouso, nunca por quadro.</summary>
    void SetIntroRoom(double room)
    {
        if (_introRoom == room) return;
        _introRoom = room;
        UpdateRegion();
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        if (ReferenceEquals(Instance, this)) Instance = null;
        _hereT.Stop(); _hoverT.Stop(); _collapseT.Stop();
        _scrollT.Stop(); _dwellT.Stop(); _bannerT.Stop(); _newsT.Stop();
        _previewT.Stop(); _hudT.Stop();
        EndCoverFlight();
        _glassLive.Stop();
        _glassBehind.Stop();
        _blurGen++;
        ResetGaze();
        StopBlink();
        StopCometIntro();
        FinishBond();
        _edge.Stop();
        _banner.Stop();
        _drop.Stop();
        DropTray();
        MotionEngine.Jump(_railLight, RailLight.GlintProperty, 1);
        _neck?.Close(); _neck = null;
        // O encerramento dos serviços já aguarda a câmera.
        if (_pageActive && CurrentPage() is { } page && page is not MirrorPage) PageHidden(_pageId ?? "", page);
        if (_pages.TryGetValue("mirror", out var mirrorPage) && mirrorPage is MirrorPage mirror)
            mirror.DisconnectAndCloseFullscreen();
        _pageActive = false;
        HideGuests();
        // SystemEvents, Settings, Hub e os serviços vivem mais que a janela: sem remover a inscrição eles
        // seguram esta instância viva e, numa segunda ilha, os dois tratadores respondem ao mesmo evento.
        try
        {
            Microsoft.Win32.SystemEvents.PowerModeChanged -= _onPower;
            Microsoft.Win32.SystemEvents.SessionSwitch -= _onSession;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= _onDisplay;
            Settings.ChangedKind -= OnSettingsChanged;
            Settings.PreviewAnimation -= _onPreview;
            Settings.PreviewComet -= _onCometPreview;
            Hub.Banner -= ShowBanner;
            DropOrb();
            Hub.Inbox.CollectionChanged -= _onInbox;
            Hub.HeldChanged -= _onRefresh;
            Eco.Changed -= _onEco;
            Game.Changed -= OnGameChanged;
            Svc.Media.Changed -= RefreshMini; Svc.Media.Changed -= ApplyAccent;
            K.Accent.Changed -= OnEyeAccent;
            Svc.Media.Changed -= OnEyeSignal;
            Svc.Battery.Changed -= OnEyeSignal;
            Svc.Downloads.Changed -= OnEyeSignal;
            Svc.Focus.Tick -= RefreshMini;
            Svc.Focus.Finished -= OnFocusFinished; Svc.Tasks.Completed -= OnTaskCompleted;
            Svc.Downloads.Changed -= _onRefresh; Svc.Calendar.Changed -= _onRefresh;
        }
        catch (Exception ex) { Log.Write(ex); }
        _tickT.Stop();
        _fsWatch.Stop();
        if (_fgHook != IntPtr.Zero) { try { Native.UnhookWinEvent(_fgHook); } catch { } _fgHook = IntPtr.Zero; _fgProc = null; }
        if (_minHook != IntPtr.Zero) { try { Native.UnhookWinEvent(_minHook); } catch { } _minHook = IntPtr.Zero; _minProc = null; }
        if (_hwnd != IntPtr.Zero)
        {
            for (int id = 1; id <= 6; id++) Native.UnregisterHotKey(_hwnd, id);   // 1/2 atalhos, 3 medidor, 4 paleta, 5 centralizar, 6 captura
            try { Native.RemoveClipboardFormatListener(_hwnd); } catch { }
            if (!RenderOnly) Hotkeys.Clear();
        }
        try { _shadowWin?.Close(); } catch { }
        _shadowWin = null;
        _shadowHwnd = IntPtr.Zero;
        base.OnClosed(e);
    }
}
