using System.Windows.Automation;
using Windows.Media;

namespace TzIsland;

/// <summary>
/// Início: grade de widgets no estilo "Minimal" (preto, cartões finos, números grandes).
/// Linha 1: Sistema + Relógio · Linha 2: Tocando agora + Bateria · Linha 3: Som, Clima e Agenda (role para ver).
/// </summary>
public sealed class HomePage : PageBase, ICardPage
{
    public string PageId => "home";
    public CardBoard Board { get; }
    public ScrollViewer? Scroller { get; private set; }
    public void Relayout(bool animate = false, bool force = false) => Board.Layout(CardCatalog.For(PageId), animate, force);
    public override IEnumerable<FrameworkElement> RevealTargets =>
        Root.Children.OfType<StackPanel>().Cast<FrameworkElement>().Concat(Board.Cards.Select(c => (FrameworkElement)c.Holder));
    static readonly CultureInfo Pt = new("pt-BR");
    readonly SysStats _sys = new();

    // Sistema: anéis grandes (a referência põe três anéis de 74 px com o ícone no topo e o % logo abaixo)
    readonly RingGauge _cpu = new() { Width = 74, Height = 74, PercentOffsetY = 8 },
                      _ram = new() { Width = 74, Height = 74, PercentOffsetY = 8 },
                      _disk = new() { Width = 74, Height = 74, PercentOffsetY = 8 };
    // Relógio: a hora é o maior elemento da tela; a data vira uma única linha em caixa alta
    // Relógio grande em peso normal: a referência é fina comparada ao SemiBold, mas não a ponto do Light
    // (medido lado a lado: Light saía mais magro que a hora dela).
    // Tamanho do relógio em DIP: a largura mínima da coluna dele é medida com este mesmo número.
    // 60 (era 56): o cartão perdeu a faixa da marca e a altura que ela usava agora é da hora — um degrau só.
    const double ClockSize = 60;
    // A data não encurta: com o ano fora, "SEGUNDA-FEIRA · 30 SETEMBRO" cabe na coluna do relógio em 760 DIP.
    const double DateSize = 10;
    // Respiro da TINTA: baseline da hora/grau → topo da data/clima. 9 px a 125% (o mesmo vão que ele aprovou
    // no relógio expandido). A linha do grid entre as duas tintas tem exatamente este valor.
    public const double InkGap = 7.2;
    // O bloco do relógio (hora + data) anda alguns DIP para a esquerda dentro do grupo centralizado; o clima e o
    // divisor ficam onde estão. Em palco estreito o deslocamento encolhe para não encostar na borda.
    const double ClockShift = 12;
    // Título do player: no máximo 2 linhas; a terceira sai com reticências em vez de empurrar o card.
    const double TitleLine = 17, TitleLines = 2;
    // Largura da capa do player. A altura vem da proporção da arte (ver OnMedia), nunca do card.
    const double ArtW = 168;
    readonly TextBlock _time = K.Num("", ClockSize).Weight(FontWeights.Normal), _when = K.T("", DateSize, K.Label);
    // Tocando agora
    readonly Image _cover = new() { Stretch = Stretch.UniformToFill };
    readonly Grid _artHost = new();
    readonly Border _artIcon = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    readonly TextBlock _title = K.T("Nada tocando", 16, K.Fg, true), _artist = K.T("", 12, K.Faint), _cur = K.T("0:00", 10.5, K.Dim), _durT = K.T("", 10.5, K.Label);
    // Espectro do cartão: as mesmas barras da pílula recolhida (lime, grossas e sem esmaecer), no comprimento que a
    // linha do cartão pede.
    readonly EqBars _npEq = new(40) { BarWidth = 2.6, Gap = 2.4, Height = 16, Fill = K.Accent };
    // Altura final (14) é ajustada no construtor, junto do resto da barra de progresso.
    // Sem o ponto branco: a barra é só de leitura, e o ponto sugeria que dá para arrastar até o tempo (não dá).
    readonly PillSlider _prog = new PillSlider { ReadOnly = true, Fill = K.AccentGradient }.Named("Progresso da música");
    readonly Button _play;
    // Bateria
    readonly TextBlock _batNum = K.Num("", 42), _batSub = K.T("", 11, K.Faint);
    readonly BatteryGlyph _batGlyph = new() { Width = 54, Height = 28, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
    // Som
    readonly PillSlider _vol = new PillSlider { Fill = K.AccentGradient, Height = 16 }.Named("Volume"), _bri = new PillSlider { Fill = K.AccentGradient, Height = 16 }.Named("Brilho");
    readonly TextBlock _volNum = K.Num("", 11.5, K.Fg), _briNum = K.Num("", 11.5, K.Fg);
    // Rodapé do card Controles: Bluetooth e saída de áudio (dados reais dos mesmos serviços da página Sistema).
    readonly TextBlock _btFoot = K.T("Bluetooth", 11, K.Fg), _btState = K.T("", 10.5, K.Faint);
    readonly TextBlock _outFoot = K.T("Saída", 11, K.Fg), _outState = K.T("", 10.5, K.Faint);
    // Relógio + clima: colunas do tamanho da TINTA e grupo centralizado no palco (ver FitClock).
    readonly Grid _clockCol = new(), _wxTop = new(), _wxCol = new(), _clockGroup = new();
    // Cada texto mora num Canvas do tamanho EXATO da tinta: o Canvas mede o filho sem limite (o TextBlock não
    // encolhe nem recorta) e o desenho é posicionado pelo canto da tinta, não pela caixa do TextBlock.
    readonly Canvas _timeCanvas = new(), _dateCanvas = new(), _iconCanvas = new(), _tempCanvas = new(), _labelCanvas = new();
    readonly Border _wxDivider = new() { Width = 1, Height = 76, Background = K.Hex("#1AFFFFFF"), VerticalAlignment = VerticalAlignment.Center };
    IconHost _wxIcon = Ico.Make("cloud", 38, K.Faint, 1.5);
    Border? _clockStage;              // palco interno: a medida da área útil sai dele
    Rect _inkTime, _inkDate, _inkTemp, _inkLabel, _inkIcon;
    string _fitKey = "";
    double _dateSize0;                // grau cheio da data (o FitClock reduz um degrau de cada vez quando não cabe)
    bool _shotWx;                     // --wx: o dado falso do harness manda, o serviço não sobrescreve
    bool _shotDate;                   // --clockdate: data fixa no PNG (a mais longa do ano, para provar que cabe)
    readonly Button _mute;
    // Linha COMPLETA do Brilho (realce + conteúdo), montada pelo mesmo ControlRow do Volume.
    readonly Grid _briRow;
    readonly StackPanel _ctlBlock;
    // Clima / Agenda
    readonly TextBlock _temp = K.Num("", 50), _wLabel = K.T("", 11.5, K.Label), _wDays = K.T("", 11, K.Label);
    readonly TextBlock _next = K.T("", 12.5, K.Fg, true), _nextSub = K.T("", 11, K.Label);
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromSeconds(1) };
    int _tick;

    static TextBlock Wrap(TextBlock t) { t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.CharacterEllipsis; return t; }

    // Badge circular do ícone na faixa de dispositivos (a referência põe o ícone num disco de vidro).
    static readonly Brush GlassDot = K.Hex("#16FFFFFF");

    static UIElement RingWithCaption(RingGauge r, string caption, string icon)
    {
        // Anel com o ícone da métrica no topo e o percentual logo abaixo, como na referência.
        var ring = new Grid { Width = 74, Height = 74, HorizontalAlignment = HorizontalAlignment.Center };
        ring.Children.Add(r);
        var ic = Ico.Make(icon, 15, K.Faint, 1.6);
        ic.HorizontalAlignment = HorizontalAlignment.Center; ic.VerticalAlignment = VerticalAlignment.Top;
        ic.Margin = new Thickness(0, 14, 0, 0);
        ring.Children.Add(ic);
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        sp.Children.Add(ring);
        var c = K.Cap(K.Spaced(caption.ToUpper(Pt)), 10.5, K.Faint);
        c.HorizontalAlignment = HorizontalAlignment.Center; c.Margin = new Thickness(0, 8, 0, 0);
        sp.Children.Add(c);
        return sp;
    }

    /// <summary>
    /// Medidas de tinta já feitas, por texto + grau. A medida abaixo é cara (render 4× + varredura de pixels) e a
    /// mesma tinta se repete: o FitClock roda a cada mudança de largura do palco, e o morph de abrir a ilha passa por
    /// dezenas de larguras. Com a memória, só a primeira medida de cada texto é paga. O teto evita crescer sem fim
    /// com os minutos que passam.
    /// </summary>
    static readonly Dictionary<string, Rect> InkCache = new();

    /// <summary>
    /// Caixa da TINTA de um TextBlock: a do desenho dos glifos, não a do TextBlock. O DesiredSize inclui a folga
    /// lateral do Inter, e era ela que deslocava o grupo. Mede com o mesmo motor de texto do app (um TextBlock
    /// gêmeo renderizado em 4× e varrido por alfa), então algarismos tabulares e tracking entram na conta.
    /// </summary>
    static Rect InkOf(TextBlock tb)
    {
        // Texto e grau bastam: família, peso e alinhamento dos algarismos vêm do construtor e não mudam aqui (o
        // único campo que a página altera em tempo de execução é o tamanho da data, ver FitClock).
        string key = tb.Text + "\u0001" + tb.FontSize.ToString("0.###", CultureInfo.InvariantCulture);
        if (InkCache.TryGetValue(key, out var hit)) return hit;
        var ink = MeasureInk(tb);
        if (InkCache.Count > 128) InkCache.Clear();
        InkCache[key] = ink;
        return ink;
    }

    static Rect MeasureInk(TextBlock tb)
    {
        var probe = new TextBlock
        {
            Text = tb.Text, FontFamily = tb.FontFamily, FontSize = tb.FontSize, FontWeight = tb.FontWeight,
            FontStyle = tb.FontStyle, FontStretch = tb.FontStretch, Foreground = Brushes.White,
            TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.None,
            LineHeight = tb.LineHeight, LineStackingStrategy = tb.LineStackingStrategy, UseLayoutRounding = false
        };
        System.Windows.Documents.Typography.SetNumeralAlignment(probe, System.Windows.Documents.Typography.GetNumeralAlignment(tb));
        probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var d = probe.DesiredSize;
        if (d.Width < 1 || d.Height < 1) return Rect.Empty;
        const double S = 4;         // 4×: a borda da tinta sai com 0,25 DIP de resolução
        const double Pad = 6;
        double w = d.Width + Pad * 2, h = d.Height + Pad * 2;
        var host = new Border { Width = w, Height = h, Background = Brushes.Transparent, Child = probe, Padding = new Thickness(Pad) };
        host.Measure(new Size(w, h)); host.Arrange(new Rect(0, 0, w, h)); host.UpdateLayout();
        int pw = (int)Math.Ceiling(w * S), ph = (int)Math.Ceiling(h * S);
        var rtb = new RenderTargetBitmap(pw, ph, 96 * S, 96 * S, PixelFormats.Pbgra32);
        rtb.Render(host);
        var px = new byte[pw * ph * 4];
        rtb.CopyPixels(px, pw * 4, 0);
        int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
        for (int y = 0; y < ph; y++)
            for (int x = 0; x < pw; x++)
                if (px[(y * pw + x) * 4 + 3] >= 40)
                {
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
        if (maxX < 0) return Rect.Empty;
        return new Rect(minX / S - Pad, minY / S - Pad, (maxX - minX + 1) / S, (maxY - minY + 1) / S);
    }

    /// <summary>Encosta a TINTA de um elemento no canto superior esquerdo da célula dele (a célula tem o tamanho da tinta).</summary>
    static void Place(Canvas c, FrameworkElement el, Rect ink, double dx = 0, double dy = 0)
    {
        c.Width = Math.Max(0, ink.Width); c.Height = Math.Max(0, ink.Height);
        c.ClipToBounds = false;
        Canvas.SetLeft(el, -ink.X + dx);
        Canvas.SetTop(el, -ink.Y + dy);
    }

    /// <summary>
    /// Dimensiona as duas colunas do cartão pela tinta e centraliza o grupo no palco. Cada coluna tem exatamente a
    /// largura da própria tinta, então o grupo é o bloco de tinta: os vãos laterais saem iguais por construção.
    /// A folga entre as colunas cede primeiro quando a área útil é pequena; a tinta nunca é cortada.
    /// </summary>
    void FitClock()
    {
        if (_clockStage == null) return;
        string key = _time.Text + "|" + _when.Text + "|" + _temp.Text + "|" + _wLabel.Text + "|" + _clockStage.ActualWidth.ToString("0.##");
        if (key == _fitKey) return;
        _fitKey = key;
        if (_dateSize0 > 0 && _when.FontSize != _dateSize0) _when.FontSize = _dateSize0;   // a data volta ao grau cheio quando cabe

        static Rect Safe(Rect r) => r.IsEmpty ? new Rect(0, 0, 0, 0) : r;
        _inkTime = Safe(InkOf(_time)); _inkDate = Safe(InkOf(_when));
        _inkTemp = Safe(InkOf(_temp)); _inkLabel = Safe(InkOf(_wLabel));
        _inkIcon = Safe(_wxIcon.InkBox());
        double cw = Math.Max(_inkTime.Width, _inkDate.Width);
        double rowIcon = Math.Max(_inkIcon.Height, _inkTemp.Height);
        double wxTopW = _inkIcon.Width + 8 + _inkTemp.Width;
        double wxW = Math.Max(wxTopW, _inkLabel.Width);

        // Área útil do palco. Se as duas tintas não couberem, quem cede é o GRAU DA DATA, um degrau por vez, até
        // caber com a folga mínima entre as colunas: o texto nunca é cortado nem sai do centro (a data mais longa do
        // ano — "SEGUNDA-FEIRA · 30 SETEMBRO" — media 220 DIP e estourava o cartão de 403).
        double avail = _clockStage.ActualWidth - _clockStage.BorderThickness.Left - _clockStage.BorderThickness.Right
                       - _clockStage.Padding.Left - _clockStage.Padding.Right;
        const double MinGap = 4, OuterMin = 4;   // no mínimo 4 DIP de respiro do palco em cada lado
        if (avail > 1)
            while (_when.FontSize > 8.5 && cw + 2 * MinGap + 1 + wxW > avail - 2 * OuterMin)
            {
                _when.FontSize = Math.Max(8.5, _when.FontSize - 1.5);
                _inkDate = Safe(InkOf(_when));
                cw = Math.Max(_inkTime.Width, _inkDate.Width);
            }

        // Cada tinta ganha a mesma folga nos dois lados da célula dela (a célula tem a largura da tinta mais
        // larga do par): a hora e a data compartilham o mesmo eixo, o clima fica centrado no bloco dele.
        // O bloco do relógio sai ClockShift para a esquerda; o divisor e o clima não se movem.
        double shift = avail > 1
            ? Math.Clamp((avail - 2 * OuterMin - cw - 2 * MinGap - 1 - wxW) / 2, 0, ClockShift)
            : ClockShift;
        Place(_timeCanvas, _time, _inkTime, (cw - _inkTime.Width) / 2 - shift);
        Place(_dateCanvas, _when, _inkDate, (cw - _inkDate.Width) / 2 - shift);
        Place(_tempCanvas, _temp, _inkTemp); Place(_labelCanvas, _wLabel, _inkLabel, (wxW - _inkLabel.Width) / 2);
        _iconCanvas.Margin = new Thickness(0, (rowIcon - _inkIcon.Height) / 2, 0, 0);
        Place(_iconCanvas, _wxIcon, _inkIcon);

        _clockCol.ColumnDefinitions[0].Width = new GridLength(cw);
        _clockCol.RowDefinitions[0].Height = new GridLength(_inkTime.Height);
        _clockCol.RowDefinitions[1].Height = new GridLength(InkGap);
        _clockCol.RowDefinitions[2].Height = new GridLength(_inkDate.Height);

        _wxTop.ColumnDefinitions[0].Width = new GridLength(_inkIcon.Width);
        _wxTop.ColumnDefinitions[1].Width = new GridLength(8);
        _wxTop.ColumnDefinitions[2].Width = new GridLength(_inkTemp.Width);
        _wxTop.RowDefinitions[0].Height = new GridLength(rowIcon);
        _wxCol.ColumnDefinitions[0].Width = new GridLength(wxW);
        _wxCol.RowDefinitions[0].Height = new GridLength(rowIcon);
        _wxCol.RowDefinitions[1].Height = new GridLength(InkGap);
        _wxCol.RowDefinitions[2].Height = new GridLength(_inkLabel.Height);

        // A folga entre as colunas cresce até 10 DIP e o resto fica de respiro nas bordas do palco (nunca menos
        // de OuterMin de cada lado).
        double gap = 10;
        if (avail > 1) gap = Math.Clamp((avail - 2 * OuterMin - cw - wxW - 1) / 2, MinGap, 10);
        _clockGroup.ColumnDefinitions[0].Width = new GridLength(cw);
        _clockGroup.ColumnDefinitions[1].Width = new GridLength(gap);
        _clockGroup.ColumnDefinitions[3].Width = new GridLength(gap);
        _clockGroup.ColumnDefinitions[4].Width = new GridLength(wxW);
    }

    /// <summary>Data por extenso, sem o ano: "QUINTA-FEIRA · 10 DEZ". O ano era o que estourava a coluna.</summary>
    static string DayLine(DateTime d)
    {
        var day = d.ToString("dd MMM", Pt).Replace(".", "").ToUpper(Pt).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return K.Spaced(d.ToString("dddd", Pt).ToUpper(Pt)) + "  ·  " + string.Join("   ", day.Select(K.Spaced));
    }

    // Cartões do Início, na ordem escolhida pelo usuário (Configurações > Módulos > Cartões da página Início).
    readonly Border _clockCard, _npCard, _artBox, _sndCard, _devBar;
    readonly CardHolder _npHolder;   // onde o aviso de boas-vindas aparece enquanto o player está vazio
    Border? _welcome;   // cartão de primeira execução
    readonly StackPanel _body = new();

    public HomePage()
    {
        // ---- Composição da referência: duas colunas (a esquerda mais larga), sem cabeçalho de página. O cartão do
        // relógio não tem faixa de marca: o palco ocupa o cartão inteiro. As duas primeiras linhas fecham a altura da ilha; o que vem depois
        // (Bateria, Agenda) continua abaixo, na rolagem.
        Board = new CardBoard(2, new[] { "1.34*", "1*" }, r => r == 0 ? 182 : 206, false, K.Gap);

        // ---- SISTEMA (topo da coluna direita)
        var sysRow = new UniformGrid3();
        sysRow.Add(RingWithCaption(_cpu, "CPU", "cpu")); sysRow.Add(RingWithCaption(_ram, "RAM", "memory")); sysRow.Add(RingWithCaption(_disk, "Disco", "hard-drive"));
        var sysCard = Card("monitor", "Sistema", sysRow.Host, () => IslandWindow.Instance?.OpenPage("system"));
        sysRow.Host.VerticalAlignment = VerticalAlignment.Center;

        // ---- RELÓGIO + CLIMA: um cartão só, com um palco interno (como na referência). O grupo inteiro é medido
        // pela TINTA das duas colunas e centralizado no palco: a folga lateral do Inter não entra na conta, então
        // a hora não boia à esquerda nem o clima encosta na borda direita. Ver FitClock/InkOf.
        // Nem a hora nem a data encurtam: sem reticências e sem recorte. As duas colunas têm exatamente a largura
        // da própria tinta, então o grupo cabe sem cortar nada.
        _dateSize0 = _when.FontSize;
        _time.TextTrimming = TextTrimming.None;
        _when.TextWrapping = TextWrapping.NoWrap; _when.TextTrimming = TextTrimming.None;
        _temp.TextTrimming = TextTrimming.None; _wLabel.TextTrimming = TextTrimming.None;
        foreach (var cv in new[] { _timeCanvas, _dateCanvas, _iconCanvas, _tempCanvas, _labelCanvas })
        {
            cv.HorizontalAlignment = HorizontalAlignment.Left;
            cv.VerticalAlignment = VerticalAlignment.Top;
            cv.ClipToBounds = false;
        }
        _timeCanvas.Children.Add(_time);
        _dateCanvas.Children.Add(_when);
        _clockCol.Children.Add(_timeCanvas.At(row: 0));
        _clockCol.Children.Add(_dateCanvas.At(row: 2));
        for (int i = 0; i < 3; i++) _clockCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0) });
        _clockCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });

        _iconCanvas.Children.Add(_wxIcon);
        _tempCanvas.Children.Add(_temp);
        _labelCanvas.Children.Add(_wLabel);
        _wxTop.Children.Add(_iconCanvas.At(col: 0));
        _wxTop.Children.Add(_tempCanvas.At(col: 2));
        for (int i = 0; i < 3; i++) _wxTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
        _wxTop.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0) });
        _wxTop.HorizontalAlignment = HorizontalAlignment.Center;

        _wxCol.Children.Add(_wxTop.At(row: 0));
        _wxCol.Children.Add(_labelCanvas.At(row: 2));
        for (int i = 0; i < 3; i++) _wxCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0) });
        _wxCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });

        _clockGroup.Children.Add(_clockCol.At(col: 0));
        _clockGroup.Children.Add(_wxDivider.At(col: 2));
        _clockGroup.Children.Add(_wxCol.At(col: 4));
        foreach (double w in new[] { 0.0, 10, 1, 10, 0 })
            _clockGroup.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
        _clockGroup.HorizontalAlignment = HorizontalAlignment.Center;
        _clockGroup.VerticalAlignment = VerticalAlignment.Center;
        // Sem arredondamento de layout no grupo: centralizar por pixel inteiro jogava o bloco 1 px para um lado
        // (a sobra da largura era ímpar). O grupo é posicionado em DIP fracionário e os vãos saem iguais.
        _clockGroup.UseLayoutRounding = false;
        _clockCol.VerticalAlignment = VerticalAlignment.Center;
        _wxCol.VerticalAlignment = VerticalAlignment.Center;

        // O palco da referência mede o MESMO tom do cartão (#171716 sobre #171717): quem o separa é a hairline,
        // não um preenchimento mais claro. Antes ele era um retângulo visivelmente mais claro dentro do cartão.
        var stage = new Border
        {
            Background = Brushes.Transparent, BorderBrush = K.Stroke, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20), Padding = new Thickness(14, 10, 14, 10), Child = _clockGroup
        };
        _clockStage = stage;

        // Sem a faixa da marca: o palco é o cartão inteiro e a altura que o cabeçalho usava fica com a hora e a data.
        _clockCard = FK.Card(stage);   // respiro padrão do kit
        // A área útil muda com o tamanho da ilha: a folga das duas colunas é recalculada aqui, não no olho.
        stage.SizeChanged += (_, _) => FitClock();
        FitClock();

        // ---- TOCANDO AGORA
        // Capa à esquerda (alinhada com a faixa de tempo); TODO o resto na coluna da direita: título, espectro,
        // a linha "01:42 ──●── 05:00" e as cinco ações, distribuídas por igual na largura dessa coluna.
        _play = FK.RoundButton("\uE768", "Reproduzir/Pausar", () => Svc.Media.PlayPause(), 38, K.Hex("#26FFFFFF"), K.White, 14);
        _artIcon.Child = Ico.Make("music", 38, K.Muted, 1.2);
        _artHost.Children.Add(_artIcon);
        _artHost.Children.Add(_cover);
        var np = K.Cols("auto", "*");
        // Capa: largura fixa e altura pela proporção da arte (ver OnMedia), centrada. Nunca estica no eixo vertical
        // do card: era isso que a transformava num retângulo enorme e ditava a altura da linha.
        _artBox = new Border
        {
            Width = ArtW, Height = ArtW, CornerRadius = new CornerRadius(16), Background = K.CardStrong,
            VerticalAlignment = VerticalAlignment.Center, Child = _artHost
        };
        K.RoundClip(_artBox, 15);
        np.Children.Add(_artBox);

        var info = K.Rows("auto", "*", "auto", "auto");
        info.Margin = new Thickness(18, 0, 0, 0);
        var head = new StackPanel();
        // Título como na referência: caixa alta com tracking e entrelinha apertada (o texto real do produto,
        // só a apresentação muda). Subtítulo no cinza medido na imagem (#ABABAB → K.Dim).
        _title.TextWrapping = TextWrapping.Wrap;
        _title.LineHeight = TitleLine; _title.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        _title.MaxHeight = TitleLine * TitleLines;   // 2 linhas: o resto sai com reticências
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _title.Foreground = K.Fg;
        _artist.Foreground = K.Dim;
        head.Children.Add(_title);
        head.Children.Add(_artist.M(0, 4, 0, 0));
        head.Children.Add(_npEq.M(0, 8, 0, 0));
        info.Children.Add(head);

        var progRow = K.Cols("auto", "*", "auto");
        _cur.FontFamily = K.FontMedium; _durT.FontFamily = K.FontMedium;
        progRow.Children.Add(_cur.Vc());
        _prog.Height = 14;
        progRow.Children.Add(_prog.At(col: 1).Vc().M(10, 0, 10, 0));
        progRow.Children.Add(_durT.At(col: 2).Vc());
        info.Children.Add(progRow.At(row: 2));

        // Colunas iguais nas pontas e uma coluna AUTO para o play: com cinco colunas `*` a do meio ficava mais
        // estreita que os 38 px do botão e o canto direito dele era cortado pela célula.
        var ctl = new Grid();
        foreach (double width in new[] { 1, 1, 0, 1, 1 })
            ctl.ColumnDefinitions.Add(width == 0 ? new ColumnDefinition { Width = GridLength.Auto } : new ColumnDefinition());
        var actions = new UIElement[]
        {
            K.IconBtn("\uE8B1", "Aleatório", () => Svc.Media.ToggleShuffle(), 13, 30, 28, K.Muted),
            K.IconBtn("\uE892", "Anterior", () => Svc.Media.Prev(), 13, 30, 28, K.Fg),
            _play,
            K.IconBtn("\uE893", "Próxima", () => Svc.Media.Next(), 13, 30, 28, K.Fg),
            K.IconBtn("\uE8EE", "Repetir", () => Svc.Media.CycleRepeat(), 13, 30, 28, K.Muted)
        };
        for (int i = 0; i < actions.Length; i++)
        {
            var a = (FrameworkElement)actions[i];
            a.HorizontalAlignment = HorizontalAlignment.Center; a.VerticalAlignment = VerticalAlignment.Center;
            ctl.Children.Add(a.At(col: i));
        }
        ctl.Margin = new Thickness(0, K.Gap, 0, 2);
        info.Children.Add(ctl.At(row: 3));
        np.Children.Add(info.At(col: 1));
        // Sem o halo do material: a capa opaca cobre metade dele e a metade visível caía exatamente atrás do
        // título, virando o retângulo acinzentado que aparecia no texto.
        _npCard = FK.Card(np, K.Radius, glow: false);

        // ---- BATERIA: número, legenda e ícone formam UM grupo centrado na altura que sobra abaixo do cabeçalho.
        // A barra de nível saiu (o card é leitura, não gráfico) e, sem ela, o grupo é o próprio conteúdo — assim ele
        // preenche a altura do cartão em vez de sobrar um vão morto embaixo.
        var batHead = K.Cols("*", "auto");
        var batText = new StackPanel();
        batText.Children.Add(_batNum);
        batText.Children.Add(_batSub.M(0, 2, 0, 0));
        batHead.Children.Add(batText);
        batHead.Children.Add(_batGlyph.At(col: 1).Vc());
        batHead.VerticalAlignment = VerticalAlignment.Center;
        var bat = new Grid();
        bat.Children.Add(batHead);
        var batCard = Card("battery", "Bateria", bat);

        // ---- SOM E LUZ (linha 2, à direita): sliders lime com o percentual à mostra
        // Ícone desenhado (o glifo \uE767 saía como um quadrado com X quando a fonte não tinha o desenho).
        _mute = new Button
        {
            Style = K.Ghost, Width = 24, Height = 24, Tag = new CornerRadius(12), ToolTip = "Silenciar",
            Content = Ico.Make("volume", 13, K.Faint)
        };
        FK.Focusable(_mute, "Silenciar");
        Interaction.Press(_mute);
        _mute.Click += (_, _) => { Svc.Audio.Muted = !Svc.Audio.Muted; SyncVol(); };
        // Duas faixas: o bloco de controles centralizado no espaço que sobra e as pílulas de dispositivo na base.
        // Antes as linhas eram auto/auto/* e TODO o excedente virava um vão único acima de Bluetooth/Headset. Com o
        // bloco centrado, a sobra se reparte em cima e embaixo e o card preenche de forma uniforme.
        var snd = K.Rows("*", "auto");
        var volRow = ControlRow(_mute, "Volume", _vol, _volNum);
        // Brilho: o MESMO ControlRow do Volume — mesma linha, mesmo realce, mesmo caminho de mouse e clique.
        // O vão entre as duas linhas mora na célula do grid, não no conteúdo: dentro do conteúdo ele entrava na
        // caixa do realce e o Brilho ganhava 10 DIP só em cima (era essa a diferença que aparecia no hover).
        _briRow = ControlRow(Ico.Make("sun", 14, K.Faint, 1.7), "Brilho", _bri, _briNum);
        _briRow.Margin = new Thickness(0, 10, 0, 0);
        _briRow.Visibility = Visibility.Collapsed;
        _ctlBlock = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _ctlBlock.Children.Add(volRow);
        _ctlBlock.Children.Add(_briRow);
        snd.Children.Add(_ctlBlock);
        _devBar = DeviceBar();
        snd.Children.Add(_devBar.At(row: 1));
        _sndCard = Card("sliders", "Controles", snd, () => IslandWindow.Instance?.OpenPage("system"));
        _vol.Changed += v => { Svc.Audio.Volume = (float)v; _volNum.Text = $"{Math.Round(v * 100)}%"; if (Svc.Audio.Muted && v > 0) Svc.Audio.Muted = false; };
        _bri.Changed += v =>
        {
            _briNum.Text = $"{Math.Round(v * 100)}%";
            var d = Svc.Brightness.Devices.FirstOrDefault();
            if (d != null) Svc.Brightness.SetBrightness(d, (uint)(d.Min + v * (d.Max - d.Min)));
        };

        // ---- AGENDA: o próximo compromisso ocupa o cartão e a data fica ancorada na base, com marcador lime.
        _next.FontSize = 15; _next.LineHeight = 19; _next.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        _nextSub.FontSize = 11.5;
        var agFoot = K.Cols("auto", "*");
        agFoot.Children.Add(new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Background = K.Accent, VerticalAlignment = VerticalAlignment.Center });
        agFoot.Children.Add(Wrap(_nextSub).At(col: 1).Vc().M(9, 0, 0, 0));
        var agText = K.Rows("auto", "*", "auto");
        agText.Children.Add(Wrap(_next));
        agText.Children.Add(agFoot.At(row: 2));
        agText.Margin = new Thickness(0, 8, 0, 0);
        var agRows = K.Rows("auto", "*");
        agRows.Children.Add(FK.Header(Ico.Make("calendar", 13, K.Faint, 1.8), "Agenda"));
        agRows.Children.Add(agText.At(row: 1));
        // Ícone grande e apagado como marca-d'água: centralizado no cartão inteiro (não encostado na borda direita),
        // na faixa vazia entre o compromisso e o rodapé.
        var agIcon = Ico.Make("calendar", 40, K.Faint, 1.1);
        agIcon.Opacity = 0.5;
        agIcon.HorizontalAlignment = HorizontalAlignment.Center;
        agIcon.VerticalAlignment = VerticalAlignment.Center;
        agIcon.IsHitTestVisible = false;
        var ag = new Grid();
        ag.Children.Add(agRows);
        ag.Children.Add(agIcon);
        var agCard = FK.Card(ag);

        // Os ids seguem os de HomeWidgets ("home." + id). A ordem e a visibilidade vêm de CardCatalog.For("home").
        _ = new MovableCard("home.system", "Sistema", sysCard);
        _ = new MovableCard("home.clock", "Relógio e clima", _clockCard);
        _npHolder = new MovableCard("home.nowplaying", "Tocando agora", _npCard).Holder;
        _ = new MovableCard("home.battery", "Bateria", batCard);
        _ = new MovableCard("home.sound", "Controles", _sndCard);
        _ = new MovableCard("home.agenda", "Agenda", agCard);

        // Boas-vindas: enquanto não houver sessão de mídia, o aviso ocupa o cartão do player (que está vazio) em vez
        // de entrar acima da grade. Acima da grade ele somava ~100 DIP e empurrava "Tocando agora" para fora da
        // altura da ilha. Ver SyncWelcome.
        _body.Children.Add(Board.Host);
        if (!Settings.Current.WelcomeDone) _npHolder.Children.Add(WelcomeCard());
        var scroll = K.Scroll(_body);
        Scroller = scroll;
        Root.Children.Add(scroll.At(row: 1));
        _t.Tick += (_, _) => Tick();
        _stripT.Tick += (_, _) => { _stripT.Stop(); _ = LoadDeviceStripAsync(); };
        Settings.Changed += OnSettingsChanged;
    }

    /// <summary>
    /// Primeira execução: as quatro coisas que ninguém descobre sozinho. O "Entendi" grava
    /// Settings.WelcomeDone e o cartão não volta.
    /// </summary>
    Border WelcomeCard()
    {
        var g = K.Rows("auto", "auto");
        var head = K.Cols("*", "auto");
        head.Children.Add(FK.Header(Ico.Make("home", 12, K.Label, 1.9), "Bem-vindo ao TzIsland"));
        head.Children.Add(K.TextBtn("Entendi", () =>
        {
            Settings.Current.WelcomeDone = true;
            Settings.Save();
            if (_welcome != null) _welcome.Visibility = Visibility.Collapsed;
        }).At(col: 1));
        g.Children.Add(head);

        var tips = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        void Tip(string text)
        {
            var t = K.T(text, 11.5, K.Dim);
            t.TextWrapping = TextWrapping.Wrap;
            tips.Children.Add(t.M(0, 0, 0, 4));
        }
        Tip("Clique na ilha para abrir.");
        Tip("Ctrl + K abre a paleta de comandos.");
        Tip("Role o mouse sobre a pílula recolhida para mudar o volume.");
        Tip("A engrenagem na ilha (ou o ícone perto do relógio) abre as Configurações.");
        g.Children.Add(tips.At(row: 1));

        // Mesmo raio e mesmo respiro do cartão que ele cobre: é um estado do cartão, não outro cartão.
        _welcome = FK.Card(g);
        _welcome.Padding = new Thickness(16, 12, 16, 12);
        _welcome.Margin = new Thickness(0);
        return _welcome;
    }

    /// <summary>Faixa inferior do card Controles: um bloco só com Bluetooth e saída de áudio, dividido por um traço
    /// curto (a referência troca as duas pílulas por esta faixa). Cada metade abre a página Sistema.</summary>
    Border DeviceBar()
    {
        // Duas metades iguais, cada célula centralizada no próprio quinhão (ícone + texto formam um bloco só,
        // com o mesmo respiro dos dois lados). A coluna do fio tem 12 DIP (o traço fica centrado): sem essa
        // folga, os realces das duas células se encontravam no meio e cobriam o divisor no estado de hover.
        var g = K.Cols("1*", "12", "1*");
        g.Children.Add(DeviceCell("bluetooth", _btFoot, _btState, "Bluetooth · abrir Sistema"));
        g.Children.Add(new Border { Width = 1, Height = 26, Background = K.Hex("#14FFFFFF"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }.At(col: 1));
        g.Children.Add(DeviceCell("headphones", _outFoot, _outState, "Saída de áudio · abrir Sistema").At(col: 2));
        return new Border
        {
            // O respiro do hover mora DENTRO de cada célula (DeviceCell): aqui só fica a folga entre o realce e a
            // borda arredondada do bloco, para ele nunca encostar no canto nem estourar o cartão.
            Background = K.Inset, CornerRadius = new CornerRadius(14), Padding = new Thickness(11, 4, 11, 4),
            Child = g, VerticalAlignment = VerticalAlignment.Bottom
        };
    }

    /// <summary>Célula da faixa: ícone + nome do aparelho e o estado real logo abaixo. Abre a página Sistema.</summary>
    static Grid DeviceCell(string icon, TextBlock name, TextBlock state, string tip)
    {
        var g = K.Cols("auto", "*");
        var ic = Ico.Make(icon, 15, K.Dim, 1.7);
        ic.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(new Border
        {
            Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = GlassDot,
            Child = ic, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0)
        });
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        // O disco do ícone come 9 DIP: o texto cede o que basta para a pílula não invadir a outra metade.
        // 76 DIP: com 86 o conteúdo estourava a metade do bloco e os realces de hover se cruzavam no meio.
        name.MaxWidth = 76; state.MaxWidth = 76;
        name.TextTrimming = TextTrimming.CharacterEllipsis; state.TextTrimming = TextTrimming.CharacterEllipsis;
        // Estado vazio não reserva linha: com a linha em branco o nome subia e ficava com o dobro do respiro
        // embaixo (a leitura no PNG media 3 px em cima e 23 embaixo).
        state.Visibility = string.IsNullOrWhiteSpace(state.Text) ? Visibility.Collapsed : Visibility.Visible;
        sp.Children.Add(name); sp.Children.Add(state.M(0, 1, 0, 0));
        g.Children.Add(sp.At(col: 1));
        var b = new Button
        {
            // O realce não é o fundo do próprio botão: é a camada de trás (hl), que cresce 3 DIP de cada lado
            // SEM mexer no conteúdo.
            Style = K.Fill, Content = g, Padding = new Thickness(0), Tag = new CornerRadius(12),
            Background = Brushes.Transparent, ToolTip = tip, Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(b, tip);
        Interaction.Press(b);
        b.Click += (_, _) => IslandWindow.Instance?.OpenPage("system");
        // O realce embrulha o botão e fica centralizado na metade: o conjunto não estica até o divisor.
        var hl = new Border
        {
            Background = Brushes.Transparent, CornerRadius = new CornerRadius(12),
            Margin = HoverInset, Child = b,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        var cell = new Grid { Background = Brushes.Transparent };
        cell.Children.Add(hl);
        cell.MouseEnter += (_, _) => hl.Background = K.RowHover;
        cell.MouseLeave += (_, _) => hl.Background = Brushes.Transparent;
        if (Shot.ForcedHover) hl.Background = K.RowHover;   // --shot --hover: estado de mouse no PNG
        return cell;
    }

    /// <summary>
    /// Faixa de aparelhos: leitura cara (rádio Bluetooth, sessões de áudio, saídas, ícone de cada app) e síncrona no
    /// thread da interface quando o Mixer.Refresh roda. Feita dentro do Shown, ela ocupava os primeiros quadros do
    /// morph de abrir. Os valores não precisam do primeiro quadro: entram um pouco depois de a forma assentar.
    /// </summary>
    readonly DispatcherTimer _stripT = new() { Interval = TimeSpan.FromMilliseconds(650) };

    /// <summary>Lê Bluetooth e saída de áudio uma vez ao abrir a página (nada é varrido a cada segundo).</summary>
    async Task LoadDeviceStripAsync()
    {
        try
        {
            await Svc.Bluetooth.RefreshAsync();
            var b = Svc.Bluetooth;
            var dev = b.RadioOn == true ? b.Devices.FirstOrDefault() : null;
            _btFoot.Text = dev?.Name ?? (b.RadioOn == true ? "Bluetooth" : "Bluetooth");
            _btState.Text = b.RadioOn == true
                ? dev != null ? (dev.Battery is int pct ? $"Conectado · {pct}%" : "Conectado") : "Sem dispositivos"
                : b.RadioOn == false ? "Desligado" : "Indisponível";
            Svc.Mixer.Refresh(devices: true);
            var outName = Svc.Mixer.DeviceName;
            // "Alto-falantes (Realtek(R) Audio)" não cabe no quinhão: a célula mostra o nome antes do parêntese
            // (a descrição completa continua no tooltip).
            int par = outName.IndexOf(" (", StringComparison.Ordinal);
            _outFoot.Text = Svc.Mixer.HasDevice && outName.Length > 0 ? (par > 2 ? outName[..par] : outName) : "Saída";
            _outFoot.ToolTip = outName;
            var def = Svc.Mixer.Devices.FirstOrDefault(d => d.IsDefault);
            _outState.Text = Svc.Mixer.HasDevice ? (def != null ? "Padrão" : "Ativa") : "Sem saída";
        }
        catch (Exception e) { Log.Write(e); }
    }

    // Geometria do realce de linha: UM conjunto de números para Volume, Brilho e as células de aparelho.
    // A linha cresce RowBreath em cima/embaixo; o realce cresce 3 DIP por lado a partir dela.
    static readonly Thickness HoverInset = new(-3, -3, -3, -3);
    const double HoverRadius = 10, RowBreath = 5;
    // Altura única da linha. Sem ela, a linha do Volume media 24,4 (o botão de mudo tem 24) e a do Brilho 16,4
    // (só o slider): mesmo com o mesmo realce, as pílulas de hover saíam com 8 DIP de diferença.
    const double RowHeight = 26;

    /// <summary>Realce de mouse de uma linha inteira: camada própria atrás do conteúdo. A linha (o padrão) fica
    /// 5 DIP mais alta em cima e embaixo e o realce cresce só 3 DIP por lado — antes ele ia 8 DIP para fora nas
    /// laterais e virava uma pílula maior que a própria linha, quase encostando na borda do cartão.</summary>
    static Grid HoverRow(UIElement content)
    {
        var hl = new Border
        {
            // O Tag é o que o --dump lê para provar qual camada desenhou o realce (e com que geometria).
            Background = Brushes.Transparent, CornerRadius = new CornerRadius(HoverRadius),
            Margin = HoverInset, IsHitTestVisible = false, Tag = "hover-row"
        };
        var g = new Grid { Background = Brushes.Transparent, Margin = new Thickness(0, RowBreath, 0, RowBreath) };
        g.Children.Add(hl);
        g.Children.Add(content);
        g.MouseEnter += (_, _) => hl.Background = K.RowHover;
        g.MouseLeave += (_, _) => hl.Background = Brushes.Transparent;
        // --shot --hover: estado de mouse no PNG. A linha escondida (Brilho sem monitor) não pinta realce — era
        // dela a tira solta que aparecia embaixo do Volume nos renders.
        if (Shot.ForcedHover && content.Visibility == Visibility.Visible) hl.Background = K.RowHover;
        return g;
    }

    /// <summary>Linha de controle COMPLETA: a linha (LevelRow) e o realce de mouse (HoverRow) montados pelo mesmo
    /// caminho. Volume e Brilho chamam esta função — não existem duas construções que possam divergir.</summary>
    static Grid ControlRow(UIElement icon, string label, PillSlider s, TextBlock num)
        => HoverRow(LevelRow(icon, label, s, num));

    /// <summary>Linha de controle: ícone, rótulo, slider e o percentual (mesma coluna em todas as linhas).</summary>
    static Grid LevelRow(UIElement icon, string label, PillSlider s, TextBlock num)
    {
        var g = K.Cols("22", "auto", "*", "38");
        g.MinHeight = RowHeight;
        ((FrameworkElement)icon).VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(icon);
        // Rótulo em cinza e sem negrito, como na referência: o valor em branco é quem carrega o peso.
        g.Children.Add(K.T(label, 12, K.Dim).At(col: 1).Vc().M(8, 0, 8, 0));
        g.Children.Add(s.At(col: 2).Vc());
        num.HorizontalAlignment = HorizontalAlignment.Right;
        g.Children.Add(num.At(col: 3).Vc());
        return g;
    }

    /// <summary>Linha com 3 itens igualmente espaçados.</summary>
    sealed class UniformGrid3
    {
        public readonly Grid Host = new();
        int _n;
        public void Add(UIElement e) { Host.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(e, _n++); Host.Children.Add(e); }
    }

    static Border Card(string glyph, string title, UIElement body, Action? open = null)
    {
        var g = K.Rows("auto", "*");
        if (open == null)
            g.Children.Add(FK.Header(Ico.Make(glyph, 13, K.Faint, 1.8), title));
        else
        {
            // Cabeçalho com o chevron da referência: leva à página correspondente.
            var head = K.Cols("*", "auto");
            head.Children.Add(FK.Header(Ico.Make(glyph, 13, K.Faint, 1.8), title));
            head.Children.Add(MoreBtn(open).At(col: 1).Vc());
            g.Children.Add(head);
        }
        g.Children.Add(body.At(row: 1));
        // Conteúdo logo abaixo do título (antes ficava centralizado e se afastava quando a linha esticava).
        var fe = (FrameworkElement)body;
        fe.Margin = new Thickness(0, 8, 0, 0);
        if (body is StackPanel) fe.VerticalAlignment = VerticalAlignment.Top;
        // Halo de topo, raio e respiro vêm do FK.Card: um material só para o app inteiro.
        return FK.Card(g);
    }

    /// <summary>"›" discreto no canto do painel (mesmo que o card inteiro já é arrastável — o clique é só do botão).</summary>
    static Button MoreBtn(Action click)
    {
        var b = new Button
        {
            Style = K.Ghost, Width = 26, Height = 22, Tag = new CornerRadius(11), Cursor = Cursors.Hand,
            Content = Ico.Make("chevron-right", 14, K.Faint, 1.7), ToolTip = "Abrir Sistema"
        };
        AutomationProperties.SetName(b, "Abrir Sistema");
        Interaction.Press(b);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Medida do cartão para o harness --shot: os vãos da TINTA contra a área útil do palco, em DIP.</summary>
    public string ShotClockReport(FrameworkElement root)
    {
        if (_clockStage == null) return "clock: n/a";
        try
        {
            var s = _clockStage.TransformToAncestor(root).TransformBounds(new Rect(0, 0, _clockStage.ActualWidth, _clockStage.ActualHeight));
            double inL = s.Left + _clockStage.BorderThickness.Left + _clockStage.Padding.Left;
            double inR = s.Right - _clockStage.BorderThickness.Right - _clockStage.Padding.Right;
            double inT = s.Top + _clockStage.BorderThickness.Top + _clockStage.Padding.Top;
            double inB = s.Bottom - _clockStage.BorderThickness.Bottom - _clockStage.Padding.Bottom;
            var gp = _clockGroup.TranslatePoint(new Point(0, 0), root);
            var cp = _clockCol.TranslatePoint(new Point(0, 0), _clockGroup);
            var wp = _wxCol.TranslatePoint(new Point(0, 0), _clockGroup);
            double cw = _clockGroup.ColumnDefinitions[0].Width.Value;
            double gap = _clockGroup.ColumnDefinitions[1].Width.Value;
            double wxW = _clockGroup.ColumnDefinitions[4].Width.Value;
            double groupL = gp.X, groupR = gp.X + cw + 2 * gap + 1 + wxW;
            double clockTop = gp.Y + cp.Y, clockBot = clockTop + _inkTime.Height + InkGap + _inkDate.Height;
            double topW = _inkIcon.Width + 8 + _inkTemp.Width, rowIcon = Math.Max(_inkIcon.Height, _inkTemp.Height);
            double vGapData = _clockCol.RowDefinitions[1].Height.Value, vGapWx = _wxCol.RowDefinitions[1].Height.Value;
            double tempDrop = rowIcon - _inkTemp.Height;
            double wxL = gp.X + wp.X + Math.Min((wxW - topW) / 2, (wxW - _inkLabel.Width) / 2);
            double wxR = gp.X + wp.X + Math.Max((wxW + topW) / 2, (wxW + _inkLabel.Width) / 2);
            double wxT = gp.Y + wp.Y, wxB = wxT + rowIcon + InkGap + _inkLabel.Height;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string N(double v) => v.ToString("0.##", inv);
            Log.Write($"clockrect: use {N(inL)};{N(inT)};{N(inR - inL)};{N(inB - inT)} grupo {N(groupL)};{N(gp.Y)};{N(groupR - groupL)};{N(clockBot - gp.Y)} clima {N(wxL)};{N(wxT)};{N(wxR - wxL)};{N(wxB - wxT)}");
            return $"clock: use {inR - inL:0.#}x{inB - inT:0.#} gap {gap:0.#} " +
                   $"| grupo L{groupL - inL:0.00} R{inR - groupR:0.00} T{clockTop - inT:0.00} B{inB - clockBot:0.00} " +
                   $"| hora {_inkTime.Width:0.#}w centro +{(cw - _inkTime.Width) / 2:0.00}/+{(cw - _inkTime.Width) / 2:0.00} " +
                   $"| data {_inkDate.Width:0.#}w +{(cw - _inkDate.Width) / 2:0.00}/+{(cw - _inkDate.Width) / 2:0.00} " +
                   $"| clima {wxR - wxL:0.#}w T{wxT - inT:0.00} B{inB - wxB:0.00} fonte {_when.FontSize:0.#}/{_dateSize0:0.#} " +
                   $"| coluna {cw:0.#}+{2 * gap + 1:0.#}+{wxW:0.#} " +
                   $"| vaos data {vGapData:0.##} clima {tempDrop + vGapWx:0.##} (linha {vGapWx:0.##} icone {_inkIcon.Height:0.##} temp {_inkTemp.Height:0.##}) " +
                   $"| geo grupo {_clockGroup.ActualWidth:0.#}x{_clockGroup.ActualHeight:0.#} oy {cp.Y:0.##}/{wp.Y:0.##} col {_clockCol.ActualHeight:0.#}/{_wxCol.ActualHeight:0.#} ink {_inkTime.Height:0.#}/{_inkDate.Height:0.#}/{_inkTemp.Height:0.#}/{_inkLabel.Height:0.#}";
        }
        catch (Exception e) { Log.Write(e); return "clock: erro"; }
    }

    /// <summary>Medida do cartão para o harness: alturas reais do player e dos controles, a capa, o título e o
    /// vão que sobra acima da faixa de aparelhos. <paramref name="ok"/> reprova o fixture quando uma das três
    /// regras da correção volta atrás: capa 16:9, título em 2 linhas e nada de vão grande acima da faixa.</summary>
    public string ShotRowReport(FrameworkElement root, out bool ok)
    {
        ok = false;
        try
        {
            Rect B(FrameworkElement fe) => fe.TransformToAncestor(root)
                .TransformBounds(new Rect(0, 0, fe.ActualWidth, fe.ActualHeight));
            var np = B(_npCard); var snd = B(_sndCard); var art = B(_artBox); var title = B(_title); var dev = B(_devBar);
            double lines = title.Height / TitleLine;
            double gap = dev.Top - B(_ctlBlock).Bottom;
            ok = art.Width == ArtW && art.Height is > 0 and <= ArtW * 9 / 16.0 + 0.6
                 && lines <= TitleLines + 0.01 && gap <= 16;
            var inv = CultureInfo.InvariantCulture;
            string N(double v) => v.ToString("0.#", inv);
            return $"linha: player {N(np.Height)} controles {N(snd.Height)} | capa {N(art.Width)}x{N(art.Height)} " +
                   $"| titulo {N(lines)} linhas | vao acima da faixa {N(gap)}";
        }
        catch (Exception e) { Log.Write(e); return "linha: erro"; }
    }

    /// <summary>Data fixa só para o harness (--clockdate): prova a data mais longa do ano no cartão.</summary>
    public void ShotDate(DateTime d)
    {
        _shotDate = true;
        _when.Text = DayLine(d);
        FitClock();
    }

    /// <summary>Harness: reaplica o estado de mídia que o fixture acabou de injetar. Sem esta chamada o cartão
    /// podia ser fotografado com o texto que sobrou de um evento anterior.</summary>
    public void ShotMedia() => OnMedia();

    /// <summary>Brilho ligado só para o harness: a máquina do CI não tem monitor com controle de brilho, e sem esta
    /// linha o cartão Controles mediria só a faixa do Volume — o vão que ele mostra não seria o real.</summary>
    public void ShotBrightness()
    {
        _briRow.Visibility = Visibility.Visible;
        _bri.Value = 1; _briNum.Text = "100%";
    }

    /// <summary>Clima falso só para o harness (--wx): as mesmas caixas que o dado real preenche.</summary>
    public void ShotWeather(double temp, string label, string icon = "cloud")
    {
        _shotWx = true;
        _temp.Text = $"{Math.Round(temp)}°";
        _wLabel.Text = label;
        _iconCanvas.Children.Clear();
        _iconCanvas.Children.Add(_wxIcon = Ico.Make(icon, 38, K.Faint, 1.5));
        FitClock();
    }

    void OnSettingsChanged()
    {
        Root.Dispatcher.InvokeAsync(() => { Relayout(); SyncWelcome(Svc.Media.HasSession); }, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// O aviso de boas-vindas mora no cartão do player enquanto ele está vazio. Com mídia tocando ele sai da frente
    /// (o cartão passa a mostrar capa, título e espectro) e volta quando a sessão acaba — até o "Entendi" gravar
    /// Settings.WelcomeDone. Se o cartão do player não estiver na grade (módulo desligado), ele volta para o fluxo.
    /// </summary>
    void SyncWelcome(bool playing)
    {
        if (_welcome == null) return;
        bool inBoard = Board.Contains(_npHolder);
        var target = inBoard ? (Panel)_npHolder : _body;
        if (!ReferenceEquals(_welcome.Parent, target)) target.Children.Add(_welcome);
        bool show = !Settings.Current.WelcomeDone && !(inBoard && playing);
        _welcome.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        // O cartão do player sai enquanto o aviso ocupa o lugar: dois cartões translúcidos empilhados deixavam o
        // conteúdo de baixo aparecendo por cima do texto das dicas.
        _npCard.Visibility = show && inBoard ? Visibility.Collapsed : Visibility.Visible;
    }

    public override void Shown()
    {
        Relayout();
        SyncWelcome(Svc.Media.HasSession);
        Svc.Media.Changed += OnMedia; Svc.Weather.Changed += OnWeather; Svc.Battery.Changed += OnBattery; Svc.Calendar.Changed += OnNext; Svc.Audio.VolumeChanged += SyncVol;
        OnMedia(); OnWeather(); OnBattery(); OnNext(); SyncVol(); _tick = 0; Tick();
        _t.Start();
        _ = LoadBrightnessAsync();
        // Fora do caminho da abertura: ver _stripT.
        _stripT.Stop(); _stripT.Start();
    }

    public override void Hidden()
    {
        Svc.Media.Changed -= OnMedia; Svc.Weather.Changed -= OnWeather; Svc.Battery.Changed -= OnBattery; Svc.Calendar.Changed -= OnNext; Svc.Audio.VolumeChanged -= SyncVol;
        _npEq.Running = false;
        _t.Stop(); _stripT.Stop();
    }

    async Task LoadBrightnessAsync()
    {
        try
        {
            await Svc.Brightness.RefreshAsync();
            var d = Svc.Brightness.Devices.FirstOrDefault();
            if (d == null || d.Max <= d.Min) { _briRow.Visibility = Visibility.Collapsed; return; }
            _briRow.Visibility = Visibility.Visible;
            _bri.Value = (d.Cur - d.Min) / (double)(d.Max - d.Min);
            _briNum.Text = $"{Math.Round(_bri.Value * 100)}%";
        }
        catch (Exception e) { Log.Write(e); }
    }

    void SyncVol()
    {
        _vol.Value = Svc.Audio.Volume;
        _volNum.Text = $"{Math.Round(Svc.Audio.Volume * 100)}%";
        _mute.Content = Ico.Make(Svc.Audio.Muted || Svc.Audio.Volume <= 0.001f ? "volume-off" : "volume", 13, K.Faint);
    }

    void Tick()
    {
        var now = DateTime.Now;
        _time.Text = now.ToString("HH:mm", CultureInfo.InvariantCulture);
        // Uma linha só, caixa alta e com o traço de separação da referência.
        // Cada parte recebe o tracking separadamente: um espaço simples entre duas letras espaçadas fica estreito demais.
        if (!_shotDate) _when.Text = DayLine(now);
        FitClock();
        var (p, d) = Svc.Media.Timeline();
        _prog.Value = d > 0 ? p / d : 0;
        _cur.Text = K.Fmt(p);
        _durT.Text = d > 0 ? K.Fmt(d) : "--:--";
        if (_tick++ % 2 == 0)
        {
            _sys.Sample();
            _cpu.Value = _sys.Cpu; _ram.Value = _sys.Ram; _disk.Value = _sys.Disk;
        }
    }

    void OnMedia()
    {
        var m = Svc.Media;
        _title.Text = m.HasSession && m.Title.Length > 0 ? m.Title : "Nada tocando";
        _artist.Text = m.Artist;
        _cover.Source = m.Cover;
        // A caixa da capa segue a proporção da arte (16:9 encolhe para ~95 DIP) e corta o excedente (cover), nunca
        // estica. Piso de 16:9 da coluna e teto quadrado: o card não cresce por causa da imagem.
        _artBox.Height = m.Cover is { PixelHeight: > 0 } cv
            ? MediaFit.CoverHeight(ArtW, cv.PixelWidth, cv.PixelHeight, ArtW * 9 / 16.0, ArtW)
            : ArtW;
        _artIcon.Child = Ico.Make(m.IsVideo ? "video" : "music", 38, K.Muted, 1.2);
        _play.Content = K.Glyph(m.Playing ? "\uE769" : "\uE768", 10, K.White);
        // Espectro: só liga com mídia TOCANDO. Com sessão pausada não há áudio nem desenho a animar — ligado,
        // ele ainda consumia ~30 quadros/s e segurava a captura de áudio (mesma regra da pílula recolhida).
        bool liveEq = m.HasSession && m.Playing;
        _npEq.Running = liveEq;
        _npEq.Visibility = liveEq ? Visibility.Visible : Visibility.Collapsed;
        SyncWelcome(m.HasSession);
    }

    void OnWeather()
    {
        if (_shotWx) return;
        var w = Svc.Weather;
        if (!w.Ok)
        {
            // Sem dado, o traço fica apagado para o vazio não competir com a hora; o texto explica em K.Label.
            _temp.Text = "—"; _temp.Foreground = K.Muted; _wLabel.Text = "Clima indisponível"; _wDays.Text = "";
            _wxCol.ToolTip = null;
            FitClock();
            return;
        }
        _temp.Text = $"{Math.Round(w.Temp)}°"; _temp.Foreground = K.Fg;
        _wLabel.Text = WeatherService.Label(w.Code);
        _iconCanvas.Children.Clear();
        _iconCanvas.Children.Add(_wxIcon = Ico.Make(WeatherService.Icon(w.Code), 38, K.Faint, 1.5));
        // A previsão dos próximos dias continua sendo lida de verdade: sai da linha (a referência mostra só a
        // temperatura) e fica no tooltip do bloco, para não inventar espaço nem perder o dado.
        _wDays.Text = string.Join("   ", w.Days.Skip(1).Take(2).Select(d => $"{d.Date.ToString("ddd", Pt)} {Math.Round(d.Max)}°/{Math.Round(d.Min)}°"));
        _wxCol.ToolTip = _wDays.Text;
        FitClock();
    }

    void OnBattery()
    {
        var b = Svc.Battery;
        _batNum.Text = b.HasBattery ? $"{b.Percent}%" : "—";
        _batSub.Text = b.HasBattery ? (b.Charging ? "carregando" : "na bateria") : "na tomada";
        _batGlyph.Set(b.HasBattery ? Math.Max(0, b.Percent) : 100, b.HasBattery && b.Charging);
    }

    void OnNext()
    {
        var e = Svc.Calendar.Next();
        if (e == null) { _next.Text = "Sem compromissos"; _nextSub.Text = "Nada agendado em breve"; return; }
        _next.Text = e.Title;
        _nextSub.Text = (e.Start.Date == DateTime.Today ? "hoje" : e.Start.ToString("dd/MM")) + (e.AllDay ? "" : " · " + e.Start.ToString("HH:mm"));
    }
}

/// <summary>
/// Mídia: cartão grande no estilo "Now Playing" — capa arredondada, origem + espectro, título, barra violeta com bolinha,
/// tempos e três botões (anterior, play branco grande, próxima).
/// </summary>
public sealed class MediaPage : PageBase
{
    readonly Image _cover = new() { Stretch = Stretch.UniformToFill };
    // Nome para o leitor de tela: a capa da faixa é informação, não decoração.
    static readonly string CoverName = "Capa do álbum";
    public override FrameworkElement? Hero => _coverHost;   // recebe o portador que vem do ícone da faixa recolhida
    readonly Grid _coverHost = new();
    // Caixa da capa: a ALTURA acompanha a proporção da arte (ver OnMedia) para a imagem preencher sem faixa nem corte.
    // (montada no construtor: precisa do _coverHost)
    readonly Border _coverBox;
    readonly Border _coverIcon = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    readonly Image _bg = new() { Stretch = Stretch.UniformToFill, Opacity = 0.16 };
    readonly TextBlock _title = K.T("Nada tocando", 18, K.Fg, true), _artist = K.Cap("", 10.5, K.Label), _app = K.Cap("", 9, K.Label), _cur = K.T("0:00", 10.5, K.Label), _dur = K.T("0:00", 10.5, K.Label);
    // Cor dinâmica da capa: tudo que era violeta agora segue a cor dominante do álbum (com transição suave)
    // Sem capa (ou cor dinâmica desligada): lime da identidade. Com capa, a cor dominante da arte manda.
    readonly SolidColorBrush _acc = new(((SolidColorBrush)K.Accent).Color);
    readonly GradientStop _g0 = new(Color.FromRgb(0xA5, 0xF5, 0x2B), 0), _g1 = new(Color.FromRgb(0x8C, 0xCF, 0x25), 1);
    readonly GradientStop _glowStop = new(Color.FromArgb(30, 0xA5, 0xF5, 0x2B), 0), _glowEdge = new(Color.FromArgb(0, 0xA5, 0xF5, 0x2B), 1);
    Color _accTarget = ((SolidColorBrush)K.Accent).Color;
    readonly PillSlider _prog = new PillSlider { ReadOnly = true, Fill = K.AccentGradient, Height = 16 }.Named("Progresso da música");
    readonly EqBars _eq = new(4) { BarWidth = 2.5, Gap = 2, Height = 12 };
    // Letra sincronizada
    readonly LyricsPane _pane = new();
    readonly ScrollViewer _plain;
    readonly TextBlock _plainText = K.T("", 13, K.Dim);
    readonly Border _lyricsBtn = new() { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Cursor = Cursors.Hand, Background = K.Hex("#99000000"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 12, 0), ToolTip = "Letra" };
    readonly Border _lyricsHost = new() { Height = 0, Margin = new Thickness(0, 0, 0, 0), ClipToBounds = true };
    readonly Grid _srcRow;
    readonly StackPanel _ctl;
    readonly DispatcherTimer _lt = new() { Interval = TimeSpan.FromMilliseconds(180) };
    static bool _lyricsOn;
    readonly Border _srcIcon = new() { Child = Ico.Make("music", 13, K.Label, 1.8), Margin = new Thickness(0, 0, 7, 0) };
    readonly Button _play, _shuffle, _repeat;
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromMilliseconds(500) };

    public MediaPage()
    {
        // Raio do cartão do kit (era 26, único fora do padrão) e recorte interno = raio − 1 px de borda.
        var shell = new Border { Background = K.Surface, BorderBrush = K.CardStroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(K.Radius) };
        var inner = new Grid();
        K.RoundClip(inner, K.Radius - 1);
        _prog.Fill = new LinearGradientBrush(new GradientStopCollection { _g0, _g1 }, 0);
        _eq.Fill = _acc;
        inner.Children.Add(new Border { Child = _bg, IsHitTestVisible = false });
        inner.Children.Add(new Border { Background = K.Hex("#E6000000"), IsHitTestVisible = false });
        // Brilho da capa bem discreto: era um blobo de cor ocupando metade do painel (o acento não vira bloco).
        inner.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 250, Height = 250, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-40, 0, 0, 0), IsHitTestVisible = false,
            Fill = new RadialGradientBrush(new GradientStopCollection { _glowStop, _glowEdge })
        });
        // Halo de topo do material (o mesmo de todos os cartões).
        inner.Children.Add(new System.Windows.Shapes.Rectangle { Fill = K.CardGlow, IsHitTestVisible = false });
        _cur.FontFamily = K.FontMedium; _dur.FontFamily = K.FontMedium;
        System.Windows.Documents.Typography.SetNumeralAlignment(_cur, FontNumeralAlignment.Tabular);
        System.Windows.Documents.Typography.SetNumeralAlignment(_dur, FontNumeralAlignment.Tabular);

        var g = K.Cols("auto", "*");
        g.Margin = new Thickness(24, 16, 24, 16);
        _coverBox = new Border
        {
            Width = 176, Height = 176, CornerRadius = new CornerRadius(20), Background = K.CardStrong, Child = _coverHost,
            BorderBrush = K.Stroke, BorderThickness = new Thickness(1)   // com Height sempre definida, o Stretch já a centraliza
        };
        System.Windows.Automation.AutomationProperties.SetName(_cover, CoverName);
        System.Windows.Automation.AutomationProperties.SetHelpText(_prog, "Progresso da música (somente leitura)");
        K.RoundClip(_coverBox, 19);
        _coverHost.Children.Add(_coverIcon); _coverHost.Children.Add(_cover);     // sem capa (ex.: alguns vídeos no navegador) fica o ícone
        g.Children.Add(_coverBox);

        var s = new StackPanel { Margin = new Thickness(26, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var src = K.Cols("auto", "*", "auto");
        _srcRow = src;
        src.Children.Add(_srcIcon);
        src.Children.Add(_app.At(col: 1).Vc());
        src.Children.Add(_eq.At(col: 2).Vc());
        s.Children.Add(src);
        s.Children.Add(_title.M(0, 10, 0, 0));
        s.Children.Add(_artist.M(0, 3, 0, 0));
        _plain = K.Scroll(_plainText); _plainText.TextWrapping = TextWrapping.Wrap; _plainText.TextTrimming = TextTrimming.None; _plain.Visibility = Visibility.Collapsed;
        var lg = new Grid(); lg.Children.Add(_pane); lg.Children.Add(_plain);
        _lyricsHost.Child = lg;
        s.Children.Add(_lyricsHost);

        var bar = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
        bar.Children.Add(_prog);
        var times = K.Cols("*", "auto"); times.Margin = new Thickness(0, 2, 0, 0);
        times.Children.Add(_cur); times.Children.Add(_dur.At(col: 1));
        bar.Children.Add(times);
        s.Children.Add(bar);

        _shuffle = K.IconBtn("\uE8B1", "Aleatório", () => Svc.Media.ToggleShuffle(), 13, 34, 30, K.Muted);
        _repeat = K.IconBtn("\uE8EE", "Repetir", () => Svc.Media.CycleRepeat(), 13, 34, 30, K.Muted);
        _play = FK.RoundButton("\uE768", "Reproduzir/Pausar", () => Svc.Media.PlayPause(), 52, K.Hex("#2EFFFFFF"), K.White, 19);
        var ctl = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
        ctl.Children.Add(_shuffle);
        ctl.Children.Add(FK.RoundButton("\uE892", "Anterior", () => Svc.Media.Prev(), 42, K.Hex("#1AFFFFFF"), K.Fg, 15).M(8, 0, 0, 0));
        ctl.Children.Add(_play.M(12, 0, 12, 0));
        ctl.Children.Add(FK.RoundButton("\uE893", "Próxima", () => Svc.Media.Next(), 42, K.Hex("#1AFFFFFF"), K.Fg, 15).M(0, 0, 8, 0));
        ctl.Children.Add(_repeat);
        _ctl = ctl;
        s.Children.Add(ctl);
        g.Children.Add(s.At(col: 1));
        inner.Children.Add(g);
        _lyricsBtn.Child = Ico.Make("lyrics", 15, K.White, 1.9);
        // Botão desenhado como Border: nome, foco e teclado não vêm de graça.
        FK.Focusable(_lyricsBtn, "Letra da música");
        _lyricsBtn.KeyDown += (_, e) =>
        {
            if (e.Key is not (System.Windows.Input.Key.Space or System.Windows.Input.Key.Enter)) return;
            e.Handled = true;
            SetLyrics(!_lyricsOn, true);
        };
        _lyricsBtn.MouseLeftButtonDown += (_, e) => { e.Handled = true; SetLyrics(!_lyricsOn, true); };
        inner.Children.Add(_lyricsBtn);
        _lt.Tick += (_, _) => SyncLyrics();
        shell.Child = inner;
        // Mesmo cabeçalho de página das outras telas; o painel do player ocupa o resto.
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.Children.Add(K.PageHead("music", "Mídia"));
        Root.Children.Add(shell.At(row: 1));
        _t.Tick += (_, _) => Tick();
    }

    public override void Shown()
    {
        Svc.Media.Changed += OnMedia; Svc.Lyrics.Changed += OnLyrics;
        ApplyAccent(false); OnMedia(); Tick(); _t.Start();
        SetLyrics(_lyricsOn && Settings.Current.LyricsEnabled, false);
    }
    public override void Hidden() { Svc.Media.Changed -= OnMedia; Svc.Lyrics.Changed -= OnLyrics; _t.Stop(); _lt.Stop(); _eq.Running = false; }

    // ---------------- Cor dinâmica ----------------
    void ApplyAccent(bool animate)
    {
        var m = Svc.Media;
        var c = Settings.Current.DynamicCoverColor && m.Cover != null ? m.Accent : ((SolidColorBrush)K.Accent).Color;
        if (c == _accTarget) return;
        _accTarget = c;
        var lite = FK.Lerp(c, Colors.White, 0.28); var dark = FK.Lerp(c, Colors.Black, 0.12);
        void To(DependencyObject a, DependencyProperty dp, Color col)
        {
            // Cor com posse: trocar de faixa no meio da transição parte da cor atual, sem salto.
            if (!Settings.Current.Animations) MotionEngine.SetColor(a, dp, col);
            else MotionEngine.ToColor(a, dp, col, 650);
        }
        To(_acc, SolidColorBrush.ColorProperty, c);
        To(_g0, GradientStop.ColorProperty, lite); To(_g1, GradientStop.ColorProperty, dark);
        To(_glowStop, GradientStop.ColorProperty, Color.FromArgb(78, c.R, c.G, c.B)); To(_glowEdge, GradientStop.ColorProperty, Color.FromArgb(0, c.R, c.G, c.B));
        _prog.InvalidateVisual();
    }

    // ---------------- Letra ----------------
    void SetLyrics(bool on, bool animate)
    {
        if (on && !Settings.Current.LyricsEnabled) { _pane.SetMessage("Letras desligadas nas Configurações (Mídia)."); }
        _lyricsOn = on;
        _lyricsBtn.Background = on ? _acc : K.Hex("#99000000");
        _lyricsBtn.Child = Ico.Make("lyrics", 15, on ? K.Ink : K.White, 1.9);
        _srcRow.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        _ctl.LayoutTransform = on ? new ScaleTransform(0.78, 0.78) : Transform.Identity;
        _ctl.Margin = new Thickness(0, on ? 4 : 10, 0, 0);
        double h = on ? 82 : 0;
        if (animate && Settings.Current.Animations) MotionEngine.To(_lyricsHost, FrameworkElement.HeightProperty, h, Tz.Springs.Sheet);
        else MotionEngine.Jump(_lyricsHost, FrameworkElement.HeightProperty, h);
        _lyricsHost.Margin = new Thickness(0, on ? 8 : 0, 0, 0);
        if (on) { RequestLyrics(); OnLyrics(); _lt.Start(); } else _lt.Stop();
    }

    void RequestLyrics()
    {
        var m = Svc.Media;
        if (!m.HasSession || m.Title.Length == 0) { Svc.Lyrics.Request("", "", "", 0); return; }
        var (_, d) = m.Timeline();
        Svc.Lyrics.Request(m.Title, m.Artist, m.Album, d);
    }

    void OnLyrics()
    {
        if (!_lyricsOn) return;
        var l = Svc.Lyrics;
        _plain.Visibility = l.State == LyricsState.Plain ? Visibility.Visible : Visibility.Collapsed;
        _pane.Visibility = l.State == LyricsState.Plain ? Visibility.Collapsed : Visibility.Visible;
        switch (l.State)
        {
            case LyricsState.Synced: _pane.SetLines(l.Lines); SyncLyrics(); break;
            case LyricsState.Plain: _plainText.Text = l.Plain; break;
            case LyricsState.Loading: _pane.SetMessage("Buscando letra…"); break;
            case LyricsState.Instrumental: _pane.SetMessage("Instrumental"); break;
            case LyricsState.NotFound: _pane.SetMessage("Letra não encontrada para esta faixa"); break;
            case LyricsState.Error: _pane.SetMessage("Sem conexão com o serviço de letras"); break;
            default: _pane.SetMessage(Svc.Media.HasSession ? "" : "Nada tocando"); break;
        }
    }

    void SyncLyrics()
    {
        if (!_lyricsOn || Svc.Lyrics.State != LyricsState.Synced) return;
        var (p, _) = Svc.Media.Timeline();
        _pane.Update(Svc.Lyrics.IndexAt(p + 0.25));      // um pouquinho adiantado: a linha acende junto com a voz
    }

    void Tick()
    {
        var (p, d) = Svc.Media.Timeline();
        _prog.Value = d > 0 ? p / d : 0;
        _cur.Text = K.Fmt(p); _dur.Text = d > 0 ? K.Fmt(d) : "--:--";
    }

    void OnMedia()
    {
        var m = Svc.Media;
        _title.Text = m.HasSession && m.Title.Length > 0 ? m.Title : "Nada tocando";
        _artist.Text = m.Artist;
        _app.Text = m.HasSession ? m.App : "Abra um reprodutor";
        _srcIcon.Child = Ico.Make(m.IsVideo ? "video" : "music", 13, K.Label, 1.8);
        // A capa de vídeo é 16:9 (é a proporção dela que faz IsVideo virar true): em vez de cortar as laterais ou
        // deixar faixa no quadrado, a ALTURA da caixa segue a proporção da arte. Limitada ao que a página mostra de
        // fato — 176 (arte quadrada, ou sem capa) a 99 (16:9) —, para uma capa retrato não crescer sobre o cartão.
        // "Caber inteira" (Settings > Mídia) mantém a caixa quadrada e mostra a arte toda, com faixa em vez de corte.
        double ar = m.Cover is { PixelHeight: > 0 } cv ? cv.PixelWidth / (double)cv.PixelHeight : 1;
        if (Settings.Current.CoverContain) { _coverBox.Height = 176; _cover.Stretch = Stretch.Uniform; }
        else { _coverBox.Height = MediaFit.CoverHeight(176, ar, 1, 99, 176); _cover.Stretch = Stretch.UniformToFill; }
        _cover.Source = m.Cover;
        _coverIcon.Child = Ico.Make(m.IsVideo ? "video" : "music", 44, K.Muted, 1.2);
        _bg.Source = Settings.Current.MediaBlurBackground ? m.Cover : null;
        // Espectro só com a faixa tocando (pausado, o laço de 30 fps e a captura de áudio ficavam ligados à toa).
        bool liveEq = m.HasSession && m.Playing;
        _eq.Running = liveEq;
        _eq.Visibility = liveEq ? Visibility.Visible : Visibility.Collapsed;
        _play.Content = K.Glyph(m.Playing ? "\uE769" : "\uE768", 19, K.White);
        // Uma atribuição só, com a cor de acento atual (antes o mesmo par era escrito duas vezes: K.Violet e _acc).
        _shuffle.Content = K.Glyph("\uE8B1", 13, m.Shuffle ? _acc : K.Muted); _shuffle.IsEnabled = m.CanShuffle;
        _repeat.Content = K.Glyph(m.Repeat == MediaPlaybackAutoRepeatMode.Track ? "\uE8ED" : "\uE8EE", 13, m.Repeat == MediaPlaybackAutoRepeatMode.None ? K.Muted : _acc);
        _repeat.IsEnabled = m.CanRepeat;
        ApplyAccent(true);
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
    // Estado vazio centralizado na área útil da página (antes era o primeiro item da lista e ficava no topo).
    readonly StackPanel _empty = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    readonly TextBlock _emptyStatus = K.T("", 11, K.Faint);

    public InboxPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(_count.Vc().M(0, 0, 10, 0));
        right.Children.Add(K.TextBtn("Limpar tudo", Hub.ClearInbox).Vc());
        Root.Children.Add(K.PageHead("bell", "Notificações", null, right));

        _empty.Children.Add(K.Glyph("\uE7F4", 28, K.Dim));
        var title = K.T("Tudo limpo por aqui.", 14, K.Fg, true);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.Children.Add(title.M(0, 8, 0, 2));
        _emptyStatus.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.Children.Add(_emptyStatus);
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
        _count.Text = Hub.Inbox.Count == 0 ? "" : $"{Hub.Inbox.Count} notificações";
        UpdateStatus();
        _empty.Visibility = Hub.Inbox.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (Hub.Inbox.Count == 0) return;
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

/// <summary>Janela de letra sincronizada: a linha atual fica no centro, grande e branca; as vizinhas esmaecem. Rolagem em mola.</summary>
public sealed class LyricsPane : Grid
{
    const double Slot = 27;
    readonly Canvas _canvas = new();
    readonly TranslateTransform _tt = new();
    readonly List<(TextBlock tb, ScaleTransform sc)> _rows = new();
    readonly TextBlock _msg = K.T("", 12.5, K.Dim);
    readonly Spring _y = new(0);
    readonly MotionLoop _loop;
    int _cur = -2;
    IReadOnlyList<LyricLine>? _lines;

    public LyricsPane()
    {
        ClipToBounds = true; Height = 82;
        _canvas.RenderTransform = _tt; _canvas.VerticalAlignment = VerticalAlignment.Top;
        Children.Add(_canvas);
        _msg.HorizontalAlignment = HorizontalAlignment.Left; _msg.VerticalAlignment = VerticalAlignment.Center; _msg.Visibility = Visibility.Collapsed;
        Children.Add(_msg);
        // esmaece de leve só o topo e a base
        OpacityMask = new LinearGradientBrush(new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Colors.Black, 0.16), new GradientStop(Colors.Black, 0.84), new GradientStop(Color.FromArgb(0, 0, 0, 0), 1)
        }, 90);
        _loop = new MotionLoop(() => _tt.Y = _y.Value);
        _loop.Add(_y);
        SizeChanged += (_, _) => { foreach (var (tb, _) in _rows) tb.Width = Math.Max(10, ActualWidth); if (_lines != null) { _y.Snap(Target(_cur)); _tt.Y = _y.Value; } };
    }

    /// <summary>Deslocamento que deixa a linha <paramref name="idx"/> no meio vertical do painel.</summary>
    double Target(int idx)
    {
        double h = ActualHeight > 0 ? ActualHeight : Height;
        return h / 2 - Slot / 2 - Math.Max(idx, 0) * Slot;
    }

    public void SetMessage(string text)
    {
        _lines = null; _rows.Clear(); _canvas.Children.Clear(); _cur = -2;
        _msg.Text = text; _msg.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public void SetLines(IReadOnlyList<LyricLine> lines)
    {
        if (ReferenceEquals(lines, _lines)) return;
        _lines = lines; _msg.Visibility = Visibility.Collapsed;
        _rows.Clear(); _canvas.Children.Clear(); _cur = -2;
        for (int i = 0; i < lines.Count; i++)
        {
            var tb = K.T(lines[i].Text.Length == 0 ? "♪" : lines[i].Text, 16, K.Fg, true);
            tb.TextTrimming = TextTrimming.CharacterEllipsis; tb.Width = Math.Max(10, ActualWidth); tb.Height = Slot; tb.VerticalAlignment = VerticalAlignment.Center;
            // fundo próprio (a letra fica legível sobre a capa desfocada) e sombra suave para separar do fundo
            tb.Background = K.Hex("#B3050507"); tb.Padding = new Thickness(8, 0, 8, 0);
            tb.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 8, ShadowDepth = 0, Opacity = 0.55, Color = Colors.Black };
            var sc = new ScaleTransform(0.82, 0.82);
            tb.RenderTransformOrigin = new Point(0, 0.5); tb.RenderTransform = sc;
            Canvas.SetTop(tb, i * Slot);
            _canvas.Children.Add(tb); _rows.Add((tb, sc));
        }
        _y.Snap(Target(-1));
        _tt.Y = _y.Value;
    }

    public void Update(int idx)
    {
        if (_lines == null || idx == _cur) return;
        int old = _cur; _cur = idx;
        void Style(int i, bool animate)
        {
            if (i < 0 || i >= _rows.Count) return;
            int dist = Math.Abs(i - Math.Max(idx, 0));
            double op = i == idx ? 1 : dist == 1 ? 0.62 : 0.4, sz = i == idx ? 1 : 0.86;
            var (tb, sc) = _rows[i];
            if (!animate || !Settings.Current.Animations)
            {
                MotionEngine.Jump(tb, OpacityProperty, op);
                MotionEngine.Jump(sc, ScaleTransform.ScaleXProperty, sz);
                MotionEngine.Jump(sc, ScaleTransform.ScaleYProperty, sz);
                return;
            }
            MotionEngine.To(tb, OpacityProperty, op, Tz.Springs.Fade);
            MotionEngine.To(sc, ScaleTransform.ScaleXProperty, sz, Tz.Springs.Content);
            MotionEngine.To(sc, ScaleTransform.ScaleYProperty, sz, Tz.Springs.Content);
        }
        for (int i = Math.Max(0, Math.Min(old, idx) - 3); i <= Math.Min(_rows.Count - 1, Math.Max(old, idx) + 3); i++) Style(i, true);
        _y.To(Target(idx), 0, 190, 24);
        _loop.Kick();
    }
}
