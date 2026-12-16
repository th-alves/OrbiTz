namespace TzIsland;

/// <summary>
/// Foco: Pomodoro, Timer, Cronômetro e Água num painel só. Os três relógios são independentes e continuam
/// rodando com a ilha recolhida — a pílula mostra o que foi iniciado por último.
/// </summary>
public sealed class FocusPage : PageBase, IFrameSink
{
    static FocusService F => Svc.Focus;
    static WaterTracker W => Svc.Water;

    // Pequeno "pulo" elástico aplicado aos números quando o estado muda
    sealed class Pop
    {
        public readonly Spring S = new(1);
        public readonly ScaleTransform T = new(1, 1);
        public Pop(FrameworkElement el) { el.RenderTransformOrigin = new Point(0.5, 0.5); el.RenderTransform = T; }
        public void Hit(double amp = 1.14) { S.Snap(amp); S.To(1, 0, 240, 9); }
        public void Step(double dt)
        {
            if (S.Settled) { if (T.ScaleX != 1) T.ScaleX = T.ScaleY = 1; return; }
            S.Step(dt); T.ScaleX = T.ScaleY = S.Value;
        }
    }

    // ---- Pomodoro
    readonly RingProgress _ring = new() { Width = 150, Height = 150, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    public override FrameworkElement? Hero => _ring;   // recebe o portador que vem do tempo recolhido
    readonly TextBlock _pTime = K.Num("25:00", 34), _pPhase = K.T("Foco", 12.5, K.Label), _pFoot = K.T("", 11.5, K.Label);
    // Histórico do dia no pé do cartão: hoje, semana e sequência (ver FocusLog.Describe).
    readonly TextBlock _pHist = K.T("", 10.5, K.Dim);
    // Selo e ação do Pomodoro na cor da referência: contorno lime sobre vidro lime, nunca preenchimento cheio.
    static readonly Brush LimeGlass = K.Hex("#12A5F52B"), LimeEdge = K.Hex("#B3A5F52B");
    readonly Button _pPlay;
    // O play do Pomodoro vive dentro do anel lime: trocar só o glifo mantém o anel em volta intacto a cada pausa.
    readonly TextBlock _pPlayGlyph = K.Glyph("\uE768", 13, K.Fg);

    // ---- Timer
    // Números do temporizador bem maiores, como na referência (o 10:00 domina o cartão) e no peso forte
    // como ela — a versão leve ficava fina demais na comparação lado a lado.
    readonly TextBlock _tTime = K.Num("10:00", 58);
    // 10: a dica precisa caber numa linha no cartão estreito (com 11 ela quebrava em duas).
    readonly TextBlock _tHint = K.T("Role o mouse nos minutos ou segundos", 10, K.Label);
    readonly ChipRow _chips = new(new[] { "5m", "10m", "25m" });
    readonly Button _tStart, _tReset;

    // ---- Cronômetro
    // 21,6 e não 30: o bloco do tempo dividia a linha com os três botões e o último dígito saía recortado
    // (CLIP 112,8 → 96,8 no dump). Em 21,6 (27 px a 1,25) "99:59.99" mede 96,4 DIP e a caixa tem 101,6.
    readonly TextBlock _sTime = K.Num("0:00.00", 21.6);
    readonly StackPanel _lapList = new();
    readonly Button _sPlay, _sFlag, _sReset;
    readonly ColumnDefinition _cancelCol = new() { Width = new GridLength(0) };

    // ---- Água
    readonly SwitchToggle _sw = new SwitchToggle().Named("Lembretes de beber água");
    readonly TextBlock _wCount = K.Num("0 de 8", 17), _wLabel = K.T("copos hoje", 14, K.Label), _wHint = K.T("", 11, K.Label);
    // Fileira de gotas com altura própria: contador em cima, o respiro livre no meio e o grupo gotas + fio + dica
    // ancorado na base do cartão (a composição da referência).
    readonly System.Windows.Controls.Primitives.UniformGrid _dropsHost = new() { Rows = 1, Height = 40, Margin = new Thickness(0, 0, 0, 0) };
    readonly List<DropGlyph> _drops = new();

    // ---- Animação
    readonly Spring _ringS = new(0), _glowS = new(0), _resetS = new(0);
    readonly Pop _popP, _popT, _popS, _popW;
    readonly Border[] _cards;
    bool _shown, _hooked, _waterDirty;
    double _textAcc;
    bool? _lastP, _lastT, _lastS;
    bool _lastTTouched;
    int _lastChip = -2, _lastGlasses, _lastLaps = -1;
    FocusPhase? _lastPhase;

    static Button Circle(string glyph, string tip, Action click, double size, bool primary, double gs = 13)
        => FK.RoundButton(glyph, tip, click, size, primary ? K.White : K.Track, primary ? K.Ink : K.Fg, gs);

    /// <summary>Alvo redondo com anel lime: a ação principal do Pomodoro, como na referência. O anel é desenhado por
    /// dentro (o template do botão só pinta o fundo), e o glifo é o mesmo objeto que o quadro troca de play para pause.</summary>
    static Button CircleRing(TextBlock glyph, string tip, Action click, double size)
    {
        var face = new Grid { Width = size, Height = size, IsHitTestVisible = false };
        face.Children.Add(new System.Windows.Shapes.Ellipse { Stroke = K.Accent, StrokeThickness = 1.6 });
        face.Children.Add(glyph);
        // Padding 0 é obrigatório: o Button herda 1,1,1,1 do tema, o que deixava 2 DIP a menos de slot para o
        // conteúdo. Como o `face` tem o tamanho cheio, o WPF aplicava clip de LAYOUT (recorte só à direita e
        // embaixo, 0,4 DIP de arredondamento) — era esse o anel "cortado à direita e embaixo" na tela do Thiago.
        // O mesmo padding descentralizava o glifo em 1 DIP para cima/esquerda.
        var b = new Button { Style = K.Fill, Width = size, Height = size, Padding = new Thickness(0), Background = K.Clear, Tag = new CornerRadius(size / 2), Content = face, ToolTip = tip };
        FK.Accessible(b, tip);
        Interaction.Press(b);
        b.Click += (_, _) => click();
        return b;
    }

    public FocusPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.Children.Add(K.PageHead("timer", "Foco"));
        // O Pomodoro carrega o anel: era a coluna mais estreita (188 DIP) e o anel encostava nas laterais,
        // enquanto sobrava altura vazia. As larguras ficaram mais próximas (210/236/255 na ilha de 940).
        var cols = K.Cols("1.12*", "1.26*", "1.36*");
        // Respiro entre o título da página e a primeira fileira: o cabeçalho já dá 10, aqui entram mais 6.
        cols.Margin = new Thickness(0, 6, 0, 0);
        Root.Children.Add(cols.At(row: 1));

        // ======== POMODORO ========
        // Anel e controles formam UM grupo centrado no cartão (como na referência): o tempo e os botões ficam colados
        // no anel, e o respiro que sobra vai para cima e para baixo do grupo em vez de abrir um vão no meio dele.
        _pPlay = CircleRing(_pPlayGlyph, "Iniciar / pausar", () => F.PomoToggle(), 36);
        // "Pomodoro" inteiro em qualquer largura. O selo de concluídos saiu por inteiro (pedido do print): o
        // cabeçalho é só ícone + nome, sem contador e sem espaço reservado para ele.
        var pTop = FK.Header(Ico.Make("timer", 13, K.Faint, 1.8), "Pomodoro");

        var ringHost = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Clique para iniciar / pausar", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        ringHost.Children.Add(_ring);
        var center = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        _pTime.HorizontalAlignment = HorizontalAlignment.Center; _pPhase.HorizontalAlignment = HorizontalAlignment.Center;
        center.Children.Add(_pTime); center.Children.Add(_pPhase.M(0, 2, 0, 0));
        ringHost.Children.Add(center);
        ringHost.MouseLeftButtonDown += (_, _) => F.PomoToggle();
        _popP = new Pop(_pTime);

        var pCtl = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        pCtl.Children.Add(_pPlay);
        pCtl.Children.Add(Circle("\uE72C", "Reiniciar", () => F.PomoReset(), 36, false).M(12, 0, 0, 0));
        pCtl.Children.Add(Circle("\uE893", "Pular fase", () => F.PomoSkip(), 36, false).M(12, 0, 0, 0));
        // Anel e controles distribuídos na altura do cartão (vãos elásticos iguais): antes o grupo era um
        // bloco centralizado, com ~58 DIP de ar acima, ~66 abaixo e só 20 entre o anel e os botões.
        var pMid = K.Rows("*", "auto", "*", "auto", "*");
        pMid.Children.Add(ringHost.At(row: 1));
        pMid.Children.Add(pCtl.At(row: 3));
        var pFootRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        pFootRow.Children.Add(Ico.Make("clock", 12, K.Muted, 1.9).M(0, 0, 7, 0));
        pFootRow.Children.Add(_pFoot);
        _pHist.HorizontalAlignment = HorizontalAlignment.Center;
        var pFootCol = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        pFootCol.Children.Add(pFootRow);
        pFootCol.Children.Add(_pHist.M(0, 3, 0, 0));
        var pGrid = K.Rows("auto", "*", "auto");
        pGrid.SizeChanged += (_, _) => FitRing(pGrid);
        pGrid.Children.Add(pTop);
        pGrid.Children.Add(pMid.At(row: 1));
        pGrid.Children.Add(pFootCol.At(row: 2));
        var cPomo = FK.Card(pGrid); cPomo.Margin = new Thickness(0, 0, 4, 0);

        // ======== TIMER ========
        var tGrid = K.Rows("auto", "*", "auto", "auto");
        tGrid.Children.Add(FK.Header(Ico.Make("hourglass", 13, K.Faint, 1.8), "Temporizador"));
        _tTime.HorizontalAlignment = HorizontalAlignment.Center;
        var tDigits = new Border { Background = Brushes.Transparent, Cursor = Cursors.SizeNS, ToolTip = "Role o mouse para ajustar (Shift = de 5 em 5)", Child = _tTime, VerticalAlignment = VerticalAlignment.Center };
        tDigits.PreviewMouseWheel += (_, e) =>
        {
            if (F.Timer.Running || F.Timer.Touched) return;
            int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 5 : 1;
            F.TimerAdjust(e.Delta > 0 ? step : -step, 0);
            _popT!.Hit(1.06); e.Handled = true;
        };
        _popT = new Pop(_tTime);
        // Segundos: um alvo invisível do mesmo tamanho do texto, por cima da parte dos segundos, com a roda do mouse
        // (não usa o MouseWheel do ScrollViewer, que às vezes engole o evento).
        var tSecWheel = new Border { Background = Brushes.Transparent, Cursor = Cursors.SizeNS, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Role o mouse aqui para ajustar os segundos" };
        tSecWheel.PreviewMouseWheel += (_, e) =>
        {
            if (F.Timer.Running || F.Timer.Touched) return;
            int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 5 : 1;
            F.TimerAdjust(0, e.Delta > 0 ? step : -step);
            _popT!.Hit(1.06); e.Handled = true;
        };
        void PlaceSecWheel()
        {
            double w = Math.Max(8, _tTime.ActualWidth), h = Math.Max(8, _tTime.ActualHeight);
            tSecWheel.Width = w * 0.36; tSecWheel.Height = h;
            tSecWheel.Margin = new Thickness(w * 0.62, 0, 0, 0);
        }
        _tTime.SizeChanged += (_, _) => PlaceSecWheel();
        PlaceSecWheel();
        var tTimeHost = new Grid { Background = Brushes.Transparent };
        tTimeHost.Children.Add(tDigits);
        tTimeHost.Children.Add(tSecWheel);
        // números e dica empilhados (a dica fica abaixo dos números, nunca por trás)
        _tHint.HorizontalAlignment = HorizontalAlignment.Center; _tHint.TextAlignment = TextAlignment.Center;
        _tHint.TextWrapping = TextWrapping.Wrap; _tHint.Margin = new Thickness(0, 4, 0, 0);
        var tTimeStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        tTimeStack.Children.Add(tTimeHost);
        tTimeStack.Children.Add(_tHint);
        tGrid.Children.Add(tTimeStack.At(row: 1));
        _chips.Margin = new Thickness(0, K.Gap, 0, 0);
        _chips.Picked += i => F.TimerSet(i switch { 0 => 5, 1 => 10, _ => 25 });
        tGrid.Children.Add(_chips.At(row: 2));
        var tBtns = new Grid { Margin = new Thickness(0, K.Gap, 0, 0) };
        tBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tBtns.ColumnDefinitions.Add(_cancelCol);
        _tStart = FK.PillButton("Iniciar", "\uE768", () => F.TimerToggle(), 42, 21);
        // Ação principal da página como na referência: pílula de contorno lime com brilho suave, texto lime —
        // não o preenchimento chapado. O efeito é estático (não é recalculado por quadro).
        _tStart.Background = LimeGlass;
        _tStart.BorderBrush = LimeEdge; _tStart.BorderThickness = new Thickness(1.5);
        _tStart.Effect = new System.Windows.Media.Effects.DropShadowEffect
        { BlurRadius = 16, ShadowDepth = 0, Opacity = 0.38, Color = Color.FromRgb(0xA5, 0xF5, 0x2B) };
        FK.SetPillContent(_tStart, "Iniciar", "\uE768", K.Accent);
        _tStart.HorizontalAlignment = HorizontalAlignment.Stretch;
        _tStart.Padding = new Thickness(10, 0, 10, 0);
        // Cartão estreito: "Pausar" e "Cancelar" lado a lado espremiam o texto. O cancelar virou um alvo redondo
        // de 32 px (mesma linguagem dos controles do cronômetro), deixando a largura toda para o botão principal.
        _tReset = FK.RoundButton(FK.Cross(11, 1.7, K.Fg), "Cancelar", () => F.TimerReset(), 32, K.Track);
        _tReset.VerticalAlignment = VerticalAlignment.Center;
        _tReset.Opacity = 0; _tReset.IsHitTestVisible = false;
        tBtns.Children.Add(_tStart);
        tBtns.Children.Add(_tReset.At(col: 1));
        tGrid.Children.Add(tBtns.At(row: 3));
        var cTimer = FK.Card(tGrid); cTimer.Margin = new Thickness(4, 0, 4, 0);

        // ======== CRONÔMETRO ========
        var sGrid = K.Rows("auto", "auto", "*");
        sGrid.Children.Add(FK.Header(Ico.Make("clock", 13, K.Faint, 1.8), "Cronômetro"));
        var sBody = K.Cols("*", "auto");
        sBody.Margin = new Thickness(0, 6, 0, 0);
        _sTime.VerticalAlignment = VerticalAlignment.Center;
        _popS = new Pop(_sTime);
        _sTime.HorizontalAlignment = HorizontalAlignment.Left;
        sBody.Children.Add(_sTime);
        var sCtl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _sFlag = Circle("\uE7C1", "Registrar volta", () => F.WatchLap(), 30, false);
        _sReset = Circle("\uE72C", "Zerar", () => F.WatchReset(), 30, false);
        _sPlay = Circle("\uE768", "Iniciar / pausar", () => F.WatchToggle(), 34, true, 14);
        sCtl.Children.Add(_sFlag); sCtl.Children.Add(_sReset.M(4, 0, 0, 0)); sCtl.Children.Add(_sPlay.M(4, 0, 0, 0));
        sBody.Children.Add(sCtl.At(col: 1));
        sGrid.Children.Add(sBody.At(row: 1));
        var lapScroll = K.Scroll(_lapList); lapScroll.Margin = new Thickness(0, 8, 0, 0);
        sGrid.Children.Add(lapScroll.At(row: 2));
        var cWatch = FK.Card(sGrid); cWatch.Margin = new Thickness(0, 0, 0, 4);

        // ======== ÁGUA ========
        var wGrid = K.Rows("auto", "auto", "*", "auto", "auto", "auto");
        var wTop = K.Cols("*", "auto");
        // Cabeçalho próprio só para o vão ícone→texto da referência (19 px @1,5 = 12,7 DIP); o FK.Header usa 7.
        var wHead = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        wHead.Children.Add(new DropGlyph { Width = 15, Height = 21, IsHitTestVisible = false, Cursor = Cursors.Arrow, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center });
        wHead.Children.Add(K.Cap("Beber água", 11.5).Vc());   // mesmo tamanho de título dos outros cartões
        wTop.Children.Add(wHead);
        wTop.Children.Add(_sw.At(col: 1));
        // Interruptor um pouco menor que o tamanho cheio: 0,88 mantém a proporção do cartão mais estreito (referência: 14,4 % da largura).
        _sw.RenderTransformOrigin = new Point(1, 0.5); _sw.RenderTransform = new ScaleTransform(0.88, 0.88);
        wGrid.Children.Add(wTop);
        var wBody = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        _popW = new Pop(_wCount);
        wBody.Children.Add(_wCount.Vc());
        wBody.Children.Add(_wLabel.M(8, 0, 0, 0).Vc());
        wGrid.Children.Add(wBody.At(row: 1));
        wGrid.Children.Add(_dropsHost.At(row: 3));
        // A gota é desenhada 1,45× dentro de uma célula elástica, então o primeiro traço caía ~3 DIP para dentro da
        // célula e a fileira começava deslocada em relação ao título e à dica. A margem negativa calculada põe o
        // PRIMEIRO e o ÚLTIMO traço exatamente nas bordas do conteúdo: tudo na mesma coluna.
        wGrid.SizeChanged += (_, _) => FitDrops();
        // Fio hairline entre as gotas e a dica: sem ele a dica flutuava no vazio do cartão. Na referência é este fio que
        // fecha o bloco de baixo e dá o ritmo do cartão.
        var wRule = new Border { Height = 1, Background = K.Stroke, Margin = new Thickness(0, 26, 0, 18), IsHitTestVisible = false };
        wGrid.Children.Add(wRule.At(row: 4));
        _wHint.TextWrapping = TextWrapping.Wrap; _wHint.TextTrimming = TextTrimming.None;
        // A dica fecha o cartão com a lâmpada lime ao lado, como na referência; o ícone fica no topo da primeira linha.
        var wFoot = K.Cols("auto", "*");
        var bulb = Ico.Make("bulb", 15, K.Accent, 1.8);
        bulb.VerticalAlignment = VerticalAlignment.Top; bulb.Margin = new Thickness(0, 1, 9, 0);
        wFoot.Children.Add(bulb);
        wFoot.Children.Add(_wHint.At(col: 1));
        wGrid.Children.Add(wFoot.At(row: 5));
        _sw.Toggled += on => W.SetReminders(on);
        // Respiro medido na referência (22 nas laterais, 18 no topo, 30 no pé): o cartão é mais estreito, mas a
        // altura é a mesma, então os vãos verticais entram em DIP direto.
        var cWater = FK.Card(wGrid); cWater.Margin = new Thickness(0, 4, 0, 0); cWater.Padding = new Thickness(22, 14, 22, 26);

        // Cronômetro do tamanho do conteúdo (as voltas preenchem o que sobrar dele), e a água fica com o resto da
        // coluna: os dois dividiam a altura em estrela e o cronômetro parado virava um cartão com meio vazio.
        var right = K.Rows("auto", "*");
        right.Margin = new Thickness(4, 0, 0, 0);
        right.Children.Add(cWatch);
        right.Children.Add(cWater.At(row: 1));

        cols.Children.Add(cPomo);
        cols.Children.Add(cTimer.At(col: 1));
        cols.Children.Add(right.At(col: 2));
        _cards = new[] { cPomo, cTimer, cWatch, cWater };
    }

    public override void Shown()
    {
        _shown = true;
        W.Changed += OnWater;
        BuildDrops();
        _lastGlasses = W.Glasses;
        _ringS.Snap(F.Pomo.Progress);
        _glowS.Snap(F.Pomo.Running ? 1 : 0);
        _resetS.Snap(F.Timer.Touched ? 1 : 0);
        _lastP = _lastT = _lastS = null; _lastChip = -2; _lastLaps = -1; _lastPhase = null;
        SyncWater(true);
        F.Tick += OnTick;
        Frame(0);
        Hook();
    }

    public override void Hidden()
    {
        _shown = false;
        W.Changed -= OnWater;
        F.Tick -= OnTick;
        if (_hooked) { MotionHost.Detach(this); _hooked = false; }
    }

    void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        MotionHost.Attach(this);
    }

    /// <summary>
    /// Passo por quadro. Só continua registrado enquanto algo se move ou um relógio está correndo:
    /// com a página parada o laço se desliga e a CPU volta a zero (antes eram 60 quadros por segundo sempre).
    /// </summary>
    public bool Step(double dt)
    {
        if (!_shown) { _hooked = false; return false; }
        Frame(dt);
        if (Busy) return true;
        _hooked = false;   // o MotionHost remove o sink ao receber false: sem isto Hook() nunca reanexava
        return false;
    }

    bool Busy =>
        !(_ringS.Settled && _glowS.Settled && _resetS.Settled
          && _popP.S.Settled && _popT.S.Settled && _popS.S.Settled && _popW.S.Settled)
        || F.Pomo.Running || F.Timer.Running || F.Watch.Running;

    void OnTick()
    {
        if (!_shown) return;
        Frame(0);          // atualiza o texto uma vez; se nada se move, o laço se desliga sozinho
        Hook();
    }

    void OnWater()
    {
        _waterDirty = true;
        void Apply()
        {
            if (!_shown || !_waterDirty) return;
            SyncWater(false);   // aplica a gota na hora, sem depender de outro evento para gerar quadro
            Hook();             // reativa o laço para o "pulo" do contador
        }
        var d = Root.Dispatcher;
        if (d.CheckAccess()) Apply(); else d.BeginInvoke(Apply);
    }

    // ---------------- helpers ----------------
    /// <summary>
    /// Diâmetro do anel a partir do texto que ele envolve. O traço fica a 9,5 DIP da borda do elemento (anel de 5
    /// centrado com 7 de recuo); somando o degrau de 8 DIP de respiro, o raio nasce da caixa de "25:00"/"Foco".
    /// Antes ele era metade da altura do cartão: nas ilhas baixas dava 108 DIP e o texto passava do traço. O piso é
    /// o maior diâmetro que o anel já tinha (160, o teto antigo) e o teto é o espaço do cartão, podendo ocupar o
    /// respiro interno dele.
    /// </summary>
    void FitRing(Grid host)
    {
        if (host.ActualWidth <= 0) return;
        double tw = Math.Max(_pTime.ActualWidth, _pPhase.ActualWidth);
        double th = _pTime.ActualHeight + 2 + _pPhase.ActualHeight;   // 2 = vão entre o tempo e o rótulo
        double need = 2 * (Math.Max(tw, th) / 2 + 8 + 9.5);
        double fit = Math.Min(host.ActualWidth + 16, host.ActualHeight * 0.66);
        double d = Math.Round(Math.Min(Math.Max(160, need), Math.Max(96, fit)));
        if (Math.Abs(_ring.Width - d) > 0.6) _ring.Width = _ring.Height = d;
    }

    static TimeSpan Ceil(TimeSpan t) => TimeSpan.FromSeconds(Math.Ceiling(Math.Max(0, t.TotalSeconds)));
    static void Set(TextBlock t, string s) { if (t.Text != s) t.Text = s; }
    static string Fmt2(TimeSpan t) => $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds / 10:00}";

    void SetPlay(Button b, bool running, Brush fg, double size)
    {
        b.Content = K.Glyph(running ? "\uE769" : "\uE768", size, fg);
    }

    // 1,45 ≈ 17,3 DIP de desenho: é o tamanho da gota da referência (26 px @1,5).
    const double DropScale = 1.45;

    void BuildDrops()
    {
        int goal = W.Goal;
        if (_drops.Count == goal && _dropsHost.Children.Count == goal) return;
        _drops.Clear(); _dropsHost.Children.Clear();
        for (int i = 0; i < goal; i++)
        {
            int n = i + 1;
            var d = new DropGlyph { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Width = double.NaN, Height = double.NaN, VisualScale = DropScale };
            d.Clicked = () => W.Set(W.Glasses == n ? n - 1 : n);
            _drops.Add(d); _dropsHost.Children.Add(d);
        }
        _dropsHost.Columns = goal;
        FitDrops();
    }

    /// <summary>Põe o primeiro e o último traço da fileira de gotas nas bordas do conteúdo do cartão, para a dica
    /// (lâmpada + texto) cair exatamente sob eles. Só recalcula quando a largura muda de verdade.</summary>
    void FitDrops()
    {
        double w = _dropsHost.Parent is FrameworkElement host ? host.ActualWidth : 0;
        int n = _drops.Count;
        if (w <= 0 || n < 2) return;
        double ink = _drops[0].InkWidth;
        if (w <= ink + 4) return;
        double cell = (w - ink) / (n - 1);
        double inset = Math.Max(0, (cell - ink) / 2);
        var m = new Thickness(-inset, 0, -inset, 0);
        if (Math.Abs(_dropsHost.Margin.Left - m.Left) > 0.25) _dropsHost.Margin = m;
    }

    void SyncWater(bool snap)
    {
        _waterDirty = false;
        BuildDrops();
        int g = W.Glasses, goal = W.Goal;
        Set(_wCount, $"{g} de {goal}");
        for (int i = 0; i < _drops.Count; i++)
        {
            bool filled = i < g;
            double delay = filled ? Math.Max(0, i - _lastGlasses) * 0.05 : Math.Max(0, _lastGlasses - 1 - i) * 0.03;
            _drops[i].SetFilled(filled, !snap, delay);
        }
        if (!snap && g != _lastGlasses) _popW.Hit(1.16);
        _lastGlasses = g;
        if (snap) _sw.SnapTo(W.Reminders); else _sw.IsOn = W.Reminders;
        Set(_wHint, W.Reminders ? $"Toque numa gota a cada copo. Lembrete a cada {W.ReminderMinutes} min." : "Toque numa gota a cada copo.");
    }

    void RebuildLaps(StopwatchClock sw)
    {
        _lapList.Children.Clear();
        if (sw.Laps.Count == 0)
        {
            _lapList.Children.Add(K.T("As voltas aparecem aqui", 10.5, K.Label).M(0, 4, 0, 0));
            return;
        }
        for (int i = sw.Laps.Count - 1; i >= 0; i--)
        {
            var prev = i > 0 ? sw.Laps[i - 1] : TimeSpan.Zero;
            var row = K.Cols("*", "auto");
            row.Margin = new Thickness(0, 0, 0, 3);
            row.Children.Add(K.T($"Volta {i + 1}", 10.5, K.Label));
            row.Children.Add(FK.Mono(Fmt2(sw.Laps[i] - prev), 10.5, i == sw.Laps.Count - 1 ? K.Fg : K.Label, false).At(col: 1));
            _lapList.Children.Add(row);
        }
        if (_lastLaps != -1) K.FadeIn(_lapList.Children[0], 0, 6);
    }

    // ---------------- frame ----------------
    void Frame(double dt)
    {
        // Texto não precisa ser reformatado a cada quadro: 16 Hz é mais que suficiente e evita alocação.
        _textAcc += dt;
        bool text = dt <= 0 || _textAcc >= 0.06;
        if (text) _textAcc = 0;

        var f = F;
        if (_waterDirty) SyncWater(false);

        // Pomodoro
        var pm = f.Pomo;
        bool pRun = pm.Running;
        if (text)
        {
            Set(_pTime, K.Fmt(Ceil(pm.Remaining)));
            Set(_pPhase, pm.PhaseLabel);
            var cfg = Settings.Current;
            Set(_pFoot, pm.Phase == FocusPhase.Focus ? $"{cfg.FocusMinutes}m foco / {cfg.ShortBreakMinutes}m pausa" : pm.Phase == FocusPhase.ShortBreak ? "Respire fundo" : "Pausa longa merecida");
            Set(_pHist, f.History.Describe(DateOnly.FromDateTime(DateTime.Now)));
        }
        if (pRun != _lastP) { _pPlayGlyph.Text = pRun ? "\uE769" : "\uE768"; if (_lastP != null) _popP.Hit(); _lastP = pRun; }
        // Comparação de enum em vez de ToString(): isto roda a cada quadro e a string só servia para detectar mudança.
        if (pm.Phase != _lastPhase) { if (_lastPhase != null) _popP.Hit(1.2); _lastPhase = pm.Phase; }
        _ringS.To(pm.Progress, 0, 90, 17);
        _ringS.Step(dt);
        _ring.Progress = _ringS.Value;
        _glowS.To(pRun ? 1 : 0, 0, 120, 14); _glowS.Step(dt);
        _ring.Glow = _glowS.Value;

        // Timer
        var tm = f.Timer;
        bool tRun = tm.Running;
        if (text) Set(_tTime, K.Fmt(Ceil(tm.Remaining)));
        int chip = tm.Minutes == 5 && tm.Seconds == 0 ? 0 : tm.Minutes == 10 && tm.Seconds == 0 ? 1 : tm.Minutes == 25 && tm.Seconds == 0 ? 2 : -1;
        if (chip != _lastChip) { _chips.Select(chip, _lastChip != -2); _lastChip = chip; }
        bool touched = tm.Touched;
        if (tRun != _lastT || touched != _lastTTouched)
        {
            string label = tRun ? "Pausar" : touched ? "Continuar" : "Iniciar";
            FK.SetPillContent(_tStart, label, tRun ? "\uE769" : "\uE768", K.Accent);
            if (_lastT != null && tRun != _lastT) _popT.Hit(1.12);
            _lastT = tRun; _lastTTouched = touched;
        }
        _resetS.To(touched ? 1 : 0, 0, 380, 17); _resetS.Step(dt);
        double rr = Math.Clamp(_resetS.Value, 0, 1.12);
        // A coluna reserva o botão MAIS o recuo esquerdo: com só 32 px o alvo de 32 px era espremido pelo Grid.
        _cancelCol.Width = new GridLength((32 + 6) * Math.Min(1, Math.Max(0, rr)));
        _tReset.Margin = new Thickness(6 * Math.Clamp(rr, 0, 1), 0, 0, 0);
        _tReset.Opacity = Math.Clamp(rr, 0, 1);
        _tReset.IsHitTestVisible = rr > 0.6;

        // Cronômetro
        var sw = f.Watch;
        bool sRun = sw.Running;
        if (text)
        {
            if (sRun || sw.Touched || _lastS == null) Set(_sTime, Fmt2(sw.Elapsed));
            else Set(_sTime, "0:00.00");
        }
        if (sRun != _lastS) { SetPlay(_sPlay, sRun, K.Ink, 13); if (_lastS != null) _popS.Hit(1.1); _lastS = sRun; }
        _sFlag.Opacity = sRun ? 1 : 0.35;
        int laps = sw.Laps.Count;
        if (laps != _lastLaps)
        {
            RebuildLaps(sw);
            _lastLaps = laps;
        }

        // Pops
        _popP.Step(dt); _popT.Step(dt); _popS.Step(dt); _popW.Step(dt);
    }
}
