namespace TzIsland;

/// <summary>Um som da Ambientação: ícone, nome e volume próprio. O estado ligado/desligado anima com mola (borda, ícone e slider).</summary>
sealed class AmbTile : Border
{
    // Superfícies NEUTRAS: cinza da mesma família do vidro escuro do app, sem matiz. O lime não pinta
    // superfície nenhuma aqui — ele só aparece em acento (rim do cartão, trilho ativo do slider, seleção).
    static readonly Color BorderOff = Color.FromRgb(0x1D, 0x1E, 0x21), BorderHover = Color.FromRgb(0x3A, 0x3B, 0x3F), BorderOn = Color.FromRgb(0xEE, 0xEE, 0xF0);
    static readonly Color BgOff = Color.FromRgb(0x16, 0x17, 0x1A), BgOn = Color.FromRgb(0x1E, 0x1F, 0x23);
    static readonly Color CircleOff = Color.FromRgb(0x22, 0x23, 0x27), CircleOn = Color.FromRgb(0x30, 0x31, 0x35);
    static readonly Color IconOff = Color.FromRgb(0x9A, 0x9C, 0xA2), IconOn = Color.FromRgb(0xFF, 0xFF, 0xFF);

    // Brilho diagonal do cartão em branco translúcido (era o degradê com a cor de cada som). Pincel único,
    // congelado e compartilhado pelos oito cartões; o estado ligado anima só a OPACIDADE da camada.
    static readonly Brush Sheen = MakeSheen();

    static Brush MakeSheen()
    {
        var g = new LinearGradientBrush(new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(0x1C, 255, 255, 255), 0),
            new GradientStop(Color.FromArgb(0x08, 255, 255, 255), 0.55),
            new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 1)
        }, new Point(0, 0), new Point(1, 1));
        g.Freeze();
        return g;
    }

    readonly Spring _act = new(0), _hov = new(0), _pop = new(1);
    readonly MotionLoop _loop;
    readonly SolidColorBrush _bd = new(BorderOff), _bg = new(BgOff), _circle = new(CircleOff), _iconBrush = new(IconOff), _label = new(IconOff);
    readonly ScaleTransform _sc = new(1, 1);
    readonly IconHost _icon;
    readonly Border _sheen;
    readonly PillSlider _slider = new PillSlider { Fill = K.AccentGradient, Height = 12 }.Named("Nível do som");

    public readonly string Id;
    public event Action<string>? Clicked;
    public event Action<string, double>? LevelChanged;

    public AmbTile(string id, string name)
    {
        Id = id;
        // Mesmo raio e mesmo respiro de todos os cartões do app (antes: 18 e 12/8, único fora do padrão).
        CornerRadius = new CornerRadius(K.Radius); BorderThickness = new Thickness(1); Cursor = Cursors.Hand;
        BorderBrush = _bd; Background = _bg; Padding = K.CardPad;
        RenderTransformOrigin = new Point(0.5, 0.5); RenderTransform = _sc;

        _icon = Ico.Make(id, 18, _iconBrush, 1.6);
        var circle = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), Background = _circle, Child = _icon, HorizontalAlignment = HorizontalAlignment.Center };
        var text = K.T(name, 11.5, _label, true); text.HorizontalAlignment = HorizontalAlignment.Center;

        // Conteúdo distribuído na altura do cartão (ícone, nome e nível em linhas de estrela iguais): antes o
        // painel ficava centralizado e sobrava ar em cima e embaixo, com o miolo do cartão vazio.
        var sp = K.Rows("*", "auto", "*", "auto", "*", "auto", "*");
        sp.Children.Add(circle.At(row: 1)); sp.Children.Add(text.At(row: 3)); sp.Children.Add(_slider.At(row: 5));

        // O brilho É a face do cartão, não uma placa dentro do respiro: com a margem negativa do padding ele
        // encosta na borda e o conteúdo (ícone, nome e slider) fica com o respiro de K.CardPad até a borda
        // dele. Antes ele nascia dentro do conteúdo e o slider passava a 0,8 DIP da aresta branca.
        _sheen = new Border
        {
            CornerRadius = new CornerRadius(K.Radius - 1), IsHitTestVisible = false, Opacity = 0.55, Background = Sheen,
            Margin = new Thickness(-Padding.Left, -Padding.Top, -Padding.Right, -Padding.Bottom)
        };
        var face = new Grid(); face.Children.Add(_sheen); face.Children.Add(sp);
        Child = face;

        _loop = new MotionLoop(Frame);
        _loop.Add(_act); _loop.Add(_hov); _loop.Add(_pop);
        MouseEnter += (_, _) => { _hov.To(1, 0, 360, 24); _loop.Kick(); };
        MouseLeave += (_, _) => { _hov.To(0, 0, 360, 24); _loop.Kick(); };
        MouseLeftButtonDown += (_, e) => { e.Handled = true; _pop.Snap(0.94); _pop.To(1, 0, 340, 11); _loop.Kick(); Clicked?.Invoke(Id); };
        _slider.Changed += v => LevelChanged?.Invoke(Id, v);
        Frame();
    }

    public void SetLevel(double v) => _slider.Value = v;

    public void SetActive(bool on, bool animate)
    {
        if (!animate) _act.Snap(on ? 1 : 0); else _act.To(on ? 1 : 0, 0, 300, 22);
        _loop.Kick(); Frame();
    }

    void Frame()
    {
        double a = Math.Clamp(_act.Value, 0, 1.08), h = Math.Clamp(_hov.Value, 0, 1);
        var edge = FK.Lerp(FK.Lerp(BorderOff, BorderHover, h), BorderOn, Math.Clamp(a, 0, 1));
        _bd.Color = edge;
        _bg.Color = FK.Lerp(BgOff, BgOn, Math.Clamp(a, 0, 1));
        _circle.Color = FK.Lerp(CircleOff, CircleOn, Math.Clamp(a, 0, 1));
        var ic = FK.Lerp(IconOff, IconOn, Math.Clamp(a, 0, 1));
        _iconBrush.Color = ic; _label.Color = ic;
        _slider.Opacity = 0.4 + 0.6 * Math.Clamp(a, 0, 1);
        _sheen.Opacity = 0.55 + 0.45 * Math.Clamp(a, 0, 1);
        double s = _pop.Value * (1 + 0.022 * h) * (1 + 0.03 * Math.Max(0, a - 1));
        _sc.ScaleX = _sc.ScaleY = s;
    }
}

/// <summary>
/// Ambientação: oito sons em camadas (chuva, floresta, cafeteria, escritório, lo-fi, fogueira, riacho, ondas),
/// cada um com volume próprio, mais o painel "Mix": volume geral, desligar sozinho (15/30/60 min) e "Parar tudo".
/// </summary>
public sealed class AmbiencePage : PageBase
{
    static AmbienceService A => Svc.Ambience;

    readonly List<AmbTile> _tiles = new();
    readonly PillSlider _vol = new PillSlider { Fill = K.AccentGradient, Height = 20 }.Named("Volume dos sons");
    // Estado do Mix em 14: é a linha que fecha o bloco do meio, então precisa de mais peso que a dica (12,5).
    readonly TextBlock _volNum = K.Num("70", 13, K.Fg), _status = K.T("", 14, K.Label), _fadeInfo = K.T("", 11, K.Label);
    // Chips dimensionados para ESTE cartão: pílula de 34 DIP e rótulo de 12,5 (os 52x28 do Pomodoro ficavam
    // perdidos num cartão de 380 DIP de altura; o padrão do kit continua 52x28 para o resto do app).
    // 3 chips de 51 + 2 vãos de 7 = 167 DIP: cabe nos 169,6 DIP úteis do cartão Mix sem cortar o "60m".
    readonly ChipRow _chips = new(new[] { "15m", "30m", "60m" }, 51, 7, 34, 12.5) { HorizontalAlignment = HorizontalAlignment.Left };
    readonly Button _stop;
    readonly TextBlock _stopText = K.T("Parar tudo", 13, K.Red, true);
    int _chipSel = -2;

    // Fundo do Mix no material dos cartões de som, agora sem o sopro de lime: cinza neutro do topo para a base.
    // Pincel congelado, criado uma vez — nenhum custo por quadro.
    static readonly Brush MixSurface = MakeMixSurface();

    static Brush MakeMixSurface()
    {
        var g = new LinearGradientBrush(new GradientStopCollection
        {
            new GradientStop(Color.FromRgb(0x1C, 0x1D, 0x20), 0),
            new GradientStop(Color.FromRgb(0x15, 0x16, 0x19), 1)
        }, 90);
        g.Freeze();
        return g;
    }

    // Lavagem vermelha do "Parar tudo": o próprio K.Red a 12% (ação destrutiva, o vermelho é o aviso).
    static readonly Brush StopWash = MakeStopWash();

    static Brush MakeStopWash()
    {
        var b = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0x5A, 0x4E));
        b.Freeze();
        return b;
    }

    public AmbiencePage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 9) };
        head.Children.Add(Ico.Make("waves", 15, K.Fg, 1.8));
        head.Children.Add(K.T("Ambientação", 13, K.Fg, true).M(8, 0, 0, 0).Vc());
        Root.Children.Add(head);

        var body = K.Cols("*", "238");
        // Grade 4x2 que ocupa a altura da página, como a de Sistema: linhas e colunas em estrela e vãos iguais
        // nos dois sentidos. Meio vão de margem em cada cartão + meio vão negativo no grid: o vão entre cartões
        // é um K.Gap inteiro, a borda de fora encosta no limite da coluna e nada sobra no rodapé.
        var grid = new Grid();
        for (int r = 0; r < 2; r++) grid.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        for (int c = 0; c < 4; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = K.GL("*") });
        grid.Margin = new Thickness(-K.Gap / 2);
        int idx = 0;
        foreach (var (id, name) in AmbienceMixer.Sounds)
        {
            var t = new AmbTile(id, name) { Margin = new Thickness(K.Gap / 2) };
            t.Clicked += OnTile; t.LevelChanged += (i, v) => A.SetLevel(i, v);
            _tiles.Add(t);
            grid.Children.Add(t.At(row: idx / 4, col: idx % 4));
            idx++;
        }
        body.Children.Add(grid);

        // ---- Painel MIX: cabeçalho, volume e "Desligar depois de" formam UM bloco, com os vãos do kit
        // (10 cabeçalho → rótulo, 6 rótulo → slider, K.Gap slider → fio, 9 fio → subtítulo). O divisor estava
        // solto 50 DIP abaixo do slider, que era o que dava o ar de "despadronizado".
        var mixTop = new StackPanel();
        mixTop.Children.Add(FK.Header(Ico.Make("volume", 13, K.Faint, 1.8), "Mix"));
        var vrow = K.Cols("*", "auto"); vrow.Margin = new Thickness(0, 12, 0, 0);
        vrow.Children.Add(K.T("Volume", 13, K.Fg, true)); vrow.Children.Add(_volNum.At(col: 1));
        mixTop.Children.Add(vrow);
        _vol.Margin = new Thickness(0, 8, 0, 0);
        mixTop.Children.Add(_vol);
        mixTop.Children.Add(new Border { Height = 1, Background = K.Stroke, Margin = new Thickness(0, 16, 0, 12) });
        mixTop.Children.Add(K.T("Desligar depois de", 13, K.Fg, true));
        _chips.Margin = new Thickness(0, 10, 0, 0);
        mixTop.Children.Add(_chips);
        mixTop.Children.Add(_fadeInfo.M(0, 6, 0, 0));

        var mixFoot = new StackPanel();
        // Texto secundário em K.Label, não em K.Muted: sobre a superfície neutra o cinza de 11 px do Muted
        // ficava em 2,9:1 (o mínimo é 4,5:1 para texto normal); o Label mede 5,2:1.
        var hint = K.T("Toque num som para entrar aos poucos. Eles se misturam.", 12.5, K.Label);
        hint.TextWrapping = TextWrapping.Wrap;
        mixFoot.Children.Add(hint);
        mixFoot.Children.Add(_status.M(0, 10, 0, 0));

        _stop = new Button { Style = K.Fill, Height = 44, Padding = new Thickness(0), Background = StopWash, Tag = new CornerRadius(14) };
        var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        sp.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2.5), Background = K.Red, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }); sp.Children.Add(_stopText.Vc());
        _stop.Content = sp;
        FK.Accessible(_stop, "Parar todos os sons");
        _stop.Click += (_, _) => A.StopAll();
        // Volume e Desligar no topo, a dica + "Nada tocando" no meio, "Parar tudo" ancorado na base; o que sobra
        // de altura é dividido em DOIS vãos iguais em volta do bloco do meio (sem um buraco grande, sem nada solto).
        // Os dois elásticos NÃO são iguais: 1,3 embaixo dos controles (separação depois do que se ajusta) e 1 acima
        // da ação (o estado gruda no botão que ele descreve). Com os blocos maiores o que sobra cai para ~48/37 DIP
        // em vez dos 70/75 que davam buraco.
        var mixGrid = K.Rows("auto", "1.3*", "auto", "1*", "auto");
        mixGrid.Children.Add(mixTop);
        mixGrid.Children.Add(mixFoot.At(row: 2));
        mixGrid.Children.Add(_stop.At(row: 4));

        var card = FK.Card(mixGrid); card.Padding = K.CardPad;   // o mesmo raio e respiro de todos os cartões
        card.Background = MixSurface;                           // cinza neutro, igual ao dos cartões de som
        card.Margin = new Thickness(K.Gap, 0, 0, 0);   // vão de um K.Gap até a grade de sons
        body.Children.Add(card.At(col: 1));
        Root.Children.Add(body.At(row: 1));

        _vol.Changed += v => { A.Volume = v; _volNum.Text = Math.Round(v * 100).ToString(CultureInfo.InvariantCulture); };
        _chips.Picked += i =>
        {
            int minutes = i switch { 0 => 15, 1 => 30, _ => 60 };
            if (A.FadeMinutes == minutes) { A.FadeMinutes = 0; _chips.Select(-1, true); _chipSel = -1; }   // tocar de novo desliga o timer
            else { A.FadeMinutes = minutes; _chipSel = i; }
        };
    }

    void OnTile(string id) => A.Toggle(id);

    public override void Shown()
    {
        A.Changed += Sync;
        foreach (var t in _tiles) t.SetLevel(A.Level(t.Id));
        _vol.Value = A.Volume; _volNum.Text = Math.Round(A.Volume * 100).ToString(CultureInfo.InvariantCulture);
        Sync(true);
    }

    public override void Hidden() { A.Changed -= Sync; }

    void Sync() => Sync(false);

    void Sync(bool snap)
    {
        foreach (var t in _tiles) t.SetActive(A.IsOn(t.Id), !snap);
        int n = A.Playing.Count;
        if (n == 0) _status.Text = "Nada tocando";
        else
        {
            var names = AmbienceMixer.Sounds.Where(s => A.IsOn(s.Id)).Select(s => s.Name);
            _status.Text = $"{n} tocando · {string.Join(", ", names)}";
        }
        _stop.IsEnabled = n > 0; _stop.Opacity = n > 0 ? 1 : 0.4;

        int sel = A.FadeMinutes switch { 15 => 0, 30 => 1, 60 => 2, _ => -1 };
        if (sel != _chipSel) { _chips.Select(sel, !snap && _chipSel != -2); _chipSel = sel; }
        var left = A.SecondsToFade;
        _fadeInfo.Text = left == null ? "" : $"Desliga em {K.Fmt(Math.Ceiling(left.Value))}";   // K.Label por contraste
        _fadeInfo.Visibility = left == null ? Visibility.Collapsed : Visibility.Visible;
    }
}
