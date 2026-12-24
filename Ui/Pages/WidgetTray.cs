using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls.Primitives;

namespace TzOrbity;

/// <summary>
/// Cor de cada categoria de widget: a mesma no filtro, no cartão, no medidor e no quadro. São fixas (a cor de destaque é
/// escolha do usuário e poderia coincidir com uma delas) e nenhuma é o vermelho, que é só de remover.
/// </summary>
internal static class WidgetInk
{
    static readonly Brush Pink = K.Hex("#FFFF8FC0"), Blue = K.Hex("#FF86B4FF");

    public static Brush Of(string? kind) => kind switch
    {
        "media" => Pink,
        "plan" => Blue,
        "focus" => K.Orange,
        "day" => K.Sky,
        "system" => K.Violet,
        _ => K.Dim
    };
}

/// <summary>
/// Painel de widgets da edição do Início: medidor de espaço, filtros por categoria e todos os widgets do catálogo em prévia
/// real, para colocar ou tirar do quadro. É só o conteúdo (transparente, sem borda): o vidro, a posição e a entrada são da
/// janela. As prévias são widgets de verdade que nunca recebem <see cref="HomeTile.Start"/>: sem timer, evento, varredura ou rede.
/// </summary>
internal sealed class WidgetTray
{
    const double Side = 16, HeadHeight = 22, MeterGap = 8, MeterHeight = 4, FilterGap = 14, FilterHeight = 28, GridGap = 12;
    const double Top = Side + HeadHeight + MeterGap + MeterHeight + FilterGap + FilterHeight + GridGap;
    const double CardGap = 10, CardHeight = 162, MinCard = 168, Slack = 2;
    /// <summary>A quarta linha aparece cortada de propósito: é ela que diz que há mais para rolar.</summary>
    const double MostRows = 3.4;
    const double PreviewHeight = 100, PreviewInset = 7, PreviewPad = 6;
    /// <summary>Tamanho que o widget tem no quadro do Início; a prévia é montada nele e só então reduzida.</summary>
    const double NaturalWidth = 190, MediaWidth = NaturalWidth * HomeTile.Wide, NaturalHeight = 118;
    const int Batch = 3;

    readonly Action<string> _toggle;
    readonly Action _resized;
    readonly Grid _root = new();
    readonly UniformGrid _grid = new() { Columns = 4, VerticalAlignment = VerticalAlignment.Top };
    readonly ScrollViewer _scroll;
    readonly TextBlock _subtitle = K.T("", 11.5, K.Faint), _room = K.T("", 11.5, K.Dim);
    readonly Border[] _meter = new Border[HomeBoard.Max];
    readonly List<Filter> _filters = new();
    readonly Button _reset;
    readonly List<Entry> _cards = new();
    readonly Action _step;
    DispatcherOperation? _pending;
    int _next;
    string? _kind;                 // categoria escolhida; null = todas
    bool _restored;                // o botão de restaurar está oferecendo desfazer

    /// <param name="toggle">Um cartão foi tocado.</param>
    /// <param name="reset">Restaurar o padrão da aba ou, logo depois, desfazer.</param>
    /// <param name="resized">O filtro mudou e, com ele, a altura pedida.</param>
    public WidgetTray(Action<string> toggle, Action reset, Action resized)
    {
        _toggle = toggle;
        _resized = resized;
        _step = BuildBatch;

        var body = K.Rows("auto", "auto", "auto", "*");
        body.Margin = new Thickness(Side);
        var head = K.Cols("auto", "*", "auto");
        head.Height = HeadHeight;
        head.Children.Add(K.T("Adicionar widgets", 14, K.Fg, true).Vc());
        head.Children.Add(_subtitle.M(8, 1, 8, 0).Vc().At(col: 1));
        head.Children.Add(_room.Vc().At(col: 2));
        body.Children.Add(head);

        // Um trecho por posição do quadro, na mesma ordem e com a cor do widget que está nela.
        var meter = new UniformGrid { Rows = 1, Columns = HomeBoard.Max, Height = MeterHeight, Margin = new Thickness(-3, MeterGap, -3, 0) };
        for (int i = 0; i < _meter.Length; i++)
            meter.Children.Add(_meter[i] = new Border { CornerRadius = new CornerRadius(MeterHeight / 2), Margin = new Thickness(3, 0, 3, 0) });
        body.Children.Add(meter.At(row: 1));

        var bar = K.Cols("*", "auto");
        bar.Height = FilterHeight;
        bar.Margin = new Thickness(0, FilterGap, 0, 0);
        var filters = new StackPanel { Orientation = Orientation.Horizontal };
        _filters.Add(new Filter(null, "Tudo", null));
        foreach (var c in HomeBoard.Categories) _filters.Add(new Filter(c.Id, c.Title, c.Icon));
        foreach (var f in _filters)
        {
            f.Button.Click += (_, _) => Show(f.Kind);
            filters.Children.Add(f.Button);
        }
        bar.Children.Add(filters);
        _reset = AyaKit.Pill("Restaurar padrão", reset, K.Fg, K.CardStrong, FilterHeight, 11.5, 12);
        bar.Children.Add(_reset.At(col: 1));
        body.Children.Add(bar.At(row: 2));

        KeyboardNavigation.SetDirectionalNavigation(_grid, KeyboardNavigationMode.Contained);
        // A folga dos cartões (e do anel de foco) sai pela margem negativa da rolagem, que não a recorta.
        _scroll = K.Scroll(_grid);
        _scroll.Margin = new Thickness(-CardGap / 2, GridGap - CardGap / 2, -CardGap / 2, -CardGap / 2);
        body.Children.Add(_scroll.At(row: 3));
        _root.Children.Add(body);
        _root.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            _grid.Columns = Columns(e.NewSize.Width);
            PaintFilters();
        };
        PaintFilters();
    }

    public FrameworkElement View => _root;

    static int Columns(double width) =>
        Math.Clamp((int)Math.Floor((width - 2 * Side + CardGap) / (MinCard + CardGap)), 2, 4);

    /// <summary>Altura para a categoria escolhida, em DIP. Não depende de layout já feito.</summary>
    public double HeightFor(double width) => HeightFor(width, Count(_kind));
    /// <summary>Altura com todos os widgets: a janela reserva esta, e trocar de filtro não mexe no tamanho dela.</summary>
    public double FullHeightFor(double width) => HeightFor(width, HomeBoard.All.Length);

    static int Count(string? kind) => kind == null ? HomeBoard.All.Length : HomeBoard.All.Count(w => w.Kind == kind);

    static double HeightFor(double width, int count)
    {
        int columns = Columns(width);
        double rows = Math.Min(MostRows, (count + columns - 1) / columns);
        return Top + rows * CardHeight + (Math.Ceiling(rows) - 1) * CardGap + Side + Slack;
    }

    /// <param name="restored">O padrão acabou de ser restaurado: o mesmo botão desfaz.</param>
    public void Sync(IReadOnlyList<string?> slots, string tabTitle, bool isDefault, bool restored)
    {
        // A vaga de destino é marcada no próprio quadro; os cartões dependem só do que está ocupado.
        if (_cards.Count == 0) Create();
        int count = slots.Count(id => id != null), free = slots.Count - count;
        _subtitle.Text = tabTitle;
        _room.Text = free == 0 ? $"{count} de {slots.Count} espaços · remova um para trocar"
            : $"{count} de {slots.Count} espaços · {(free == 1 ? "cabe mais 1" : $"cabem mais {free}")}";
        _room.Foreground = free == 0 ? K.Orange : K.Dim;
        for (int i = 0; i < _meter.Length; i++)
            _meter[i].Background = i < slots.Count && slots[i] is { } id ? WidgetInk.Of(HomeBoard.Find(id).Kind) : K.StrokeHi;
        foreach (var card in _cards) card.Set(slots.Contains(card.Item.Id), free == 0);

        _restored = restored;
        PaintReset();
        ((TextBlock)_reset.Content).Foreground = restored ? K.Accent : isDefault ? K.Faint : K.Fg;
        _reset.IsEnabled = restored || !isDefault;
        AutomationProperties.SetName(_reset, restored ? "Desfazer a restauração" : $"Restaurar os widgets padrão de {tabTitle}");
        Schedule();
    }

    /// <summary>Mostra só uma categoria (null = todas) e pede à janela a altura dela.</summary>
    internal void Show(string? kind)
    {
        if (_kind == kind) return;
        _kind = kind;
        PaintFilters();
        _scroll.ScrollToTop();
        ApplyKind();
        _resized();
        if (Settings.Current.Animate && IslandWindow.Instance is { RenderOnly: false } && Window.GetWindow(_root) != null)
            Motion.RevealAll(_cards.Where(c => c.Button.Visibility == Visibility.Visible).Take(12).Select(c => (FrameworkElement)c.Button),
                0, 0.02, 8, 0.985);
    }

    void ApplyKind()
    {
        foreach (var card in _cards)
            card.Button.Visibility = _kind == null || card.Item.Kind == _kind ? Visibility.Visible : Visibility.Collapsed;
    }

    // Ilha estreita: primeiro saem os ícones dos filtros, depois os nomes de quem não está escolhido.
    bool Tight => _root.ActualWidth is > 0 and < 700;
    bool Bare => _root.ActualWidth is > 0 and < 600;

    void PaintFilters()
    {
        foreach (var f in _filters) f.Paint(f.Kind == _kind, Tight, Bare);
        PaintReset();
    }

    void PaintReset() => ((TextBlock)_reset.Content).Text = _restored ? "Desfazer" : Bare ? "Restaurar" : "Restaurar padrão";

    /// <summary>Cancela os lotes de prévias pendentes; o próximo <see cref="Sync"/> continua de onde parou.</summary>
    public void Cancel()
    {
        _pending?.Abort();
        _pending = null;
    }

    public void Release()
    {
        Cancel();
        foreach (var card in _cards) card.Release();
        _grid.Children.Clear();
        _cards.Clear();
        _next = 0;
        _kind = null;              // a próxima edição começa em Tudo
        PaintFilters();
    }

    // ---- Cartões e prévias

    void Create()
    {
        foreach (var item in HomeBoard.All)
        {
            var card = new Entry(item);
            card.Button.Click += (_, _) => _toggle(item.Id);
            _cards.Add(card);
            _grid.Children.Add(card.Button);
        }
        ApplyKind();
    }

    /// <summary>Os cartões já estão na tela com ícone e nome; as prévias entram em lotes para não travar a entrada.</summary>
    void Schedule()
    {
        if (_pending != null || _next >= _cards.Count) return;
        if (IslandWindow.Instance?.RenderOnly == true)     // a foto precisa de tudo no mesmo quadro
        {
            while (_next < _cards.Count) _cards[_next++].Build();
            return;
        }
        _pending = _root.Dispatcher.BeginInvoke(_step, DispatcherPriority.Background);
    }

    void BuildBatch()
    {
        _pending = null;
        for (int i = 0; i < Batch && _next < _cards.Count; i++) _cards[_next++].Build();
        Schedule();
    }

    sealed class Filter
    {
        public readonly string? Kind;
        public readonly Button Button;
        readonly Brush _ink;
        readonly Border? _icon;
        readonly string? _iconId;
        readonly TextBlock _text;

        public Filter(string? kind, string title, string? icon)
        {
            Kind = kind;
            _iconId = icon;
            _ink = kind == null ? K.Fg : WidgetInk.Of(kind);
            var face = new StackPanel { Orientation = Orientation.Horizontal };
            if (icon != null) face.Children.Add(_icon = new Border { Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            face.Children.Add(_text = K.Lbl(title, 11.5, K.Dim, true));
            Button = new Button
            {
                Style = K.Ghost, Height = FilterHeight, Padding = new Thickness(11, 0, 11, 0), Tag = new CornerRadius(FilterHeight / 2),
                Margin = new Thickness(0, 0, 6, 0), Content = face, Cursor = Cursors.Hand, ToolTip = title
            };
            FK.Accessible(Button, "Mostrar " + title);
            Interaction.Press(Button);
        }

        public void Paint(bool on, bool tight, bool bare)
        {
            var ink = on ? _ink : K.Dim;
            Button.Background = on ? Kind == null ? K.Knob : AyaKit.Soft(_ink, 0x33) : K.CardStrong;
            _text.Foreground = ink;
            if (_icon != null)
            {
                // Sem o nome, o ícone é o que identifica o filtro.
                _icon.Child = Ico.Make(_iconId!, 13, _ink, 1.8);
                bool named = !bare || on;
                _icon.Visibility = tight && named ? Visibility.Collapsed : Visibility.Visible;
                _icon.Margin = new Thickness(0, 0, named ? 6 : 0, 0);
                _text.Visibility = named ? Visibility.Visible : Visibility.Collapsed;
            }
            AutomationProperties.SetItemStatus(Button, on ? "selecionado" : "");
        }
    }

    sealed class Entry
    {
        public readonly HomeBoard.Item Item;
        public readonly Button Button;
        readonly Brush _ink, _wash, _edge;
        readonly Grid _face = K.Rows("auto", "*");
        readonly Border _area;
        readonly StillHost _host;
        readonly Border _badge;
        readonly TextBlock _name, _note;
        HomeTile? _tile;
        bool _used, _full;
        string? _badgeIcon;
        Brush? _badgeInk;

        public Entry(HomeBoard.Item item)
        {
            Item = item;
            _ink = WidgetInk.Of(item.Kind);
            _wash = AyaKit.Soft(_ink, 0x1C);
            _edge = AyaKit.Soft(_ink, 0xB0);
            _host = new StillHost
            {
                Width = item.Id == "media" ? MediaWidth : NaturalWidth, Height = NaturalHeight,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            _area = new Border
            {
                Height = PreviewHeight, ClipToBounds = true, IsHitTestVisible = false, Child = _host,
                Background = K.Bg, CornerRadius = new CornerRadius(12), Padding = new Thickness(PreviewPad),
                Margin = new Thickness(PreviewInset, PreviewInset, PreviewInset, 0)
            };
            Fit(MinCard - 2 * PreviewInset);
            _area.SizeChanged += (_, e) => { if (e.WidthChanged) Fit(e.NewSize.Width); };
            _face.Height = CardHeight - 2;          // o contorno ocupa 1 DIP em cima e embaixo
            _face.Children.Add(_area);

            var foot = K.Cols("auto", "*", "auto");
            foot.VerticalAlignment = VerticalAlignment.Center;
            foot.Margin = new Thickness(PreviewInset + 2, 0, PreviewInset + 2, 0);
            foot.Children.Add(AyaKit.Badge(item.Icon, _ink, 28, 14));
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(_name = K.T(item.Title, 12, K.Fg, true));
            words.Children.Add(_note = K.T(item.Hint, 10.5, K.Dim));
            foot.Children.Add(words.M(8, 0, 4, 0).At(col: 1));
            _badge = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
            foot.Children.Add(_badge.At(col: 2));
            _face.Children.Add(foot.At(row: 1));

            Button = new Button
            {
                Style = K.Ghost, Height = CardHeight, Margin = new Thickness(CardGap / 2), Padding = new Thickness(0),
                Tag = new CornerRadius(18), Background = K.Card, BorderBrush = K.Stroke,
                BorderThickness = new Thickness(1), Content = _face, Cursor = Cursors.Hand
            };
            FK.Accessible(Button, item.Title);
            Interaction.Press(Button, 0.97);
            // O estilo Ghost centraliza o conteúdo: a face precisa da largura do botão.
            Button.SizeChanged += (_, e) => { if (e.WidthChanged) _face.Width = Math.Max(0, e.NewSize.Width - 2); };
            Button.MouseEnter += (_, _) => PaintState();
            Button.MouseLeave += (_, _) => PaintState();
            Button.GotKeyboardFocus += (_, _) => PaintState();
            Button.LostKeyboardFocus += (_, _) => PaintState();
        }

        /// <summary>LayoutTransform (e não RenderTransform ou Viewbox): o texto reduzido continua nítido.</summary>
        void Fit(double width)
        {
            double scale = Math.Min((width - 2 * PreviewPad) / _host.Width, (PreviewHeight - 2 * PreviewPad) / NaturalHeight);
            if (scale <= 0 || _host.LayoutTransform is ScaleTransform s && Math.Abs(s.ScaleX - scale) < 0.001) return;
            var transform = new ScaleTransform(scale, scale);
            transform.Freeze();
            _host.LayoutTransform = transform;
        }

        public void Set(bool used, bool full)
        {
            _used = used;
            _full = full;
            bool blocked = full && !used;
            _area.Opacity = blocked ? 0.7 : 1;
            _name.Foreground = blocked ? K.Dim : K.Fg;
            Button.Background = used ? _wash : K.Card;
            Button.BorderBrush = used ? _edge : K.Stroke;
            Button.ToolTip = blocked ? "Remova um widget para abrir espaço" : null;
            AutomationProperties.SetName(Button, used ? "Remover " + Item.Title
                : blocked ? $"{Item.Title}. Quadro cheio" : $"Adicionar {Item.Title}. {Item.Hint}");
            PaintState();
        }

        void PaintState()
        {
            bool hot = Button.IsMouseOver
                || Button.IsKeyboardFocused && InputManager.Current.MostRecentInputDevice is KeyboardDevice;
            bool used = _used, blocked = _full && !used;
            _note.Text = !used ? Item.Hint : hot ? "Remover" : "Em uso";
            _note.Foreground = used ? hot ? K.Red : _ink : blocked ? K.Faint : K.Dim;
            string icon = !used ? "plus" : hot ? "minus" : "check";
            Brush back = used && hot ? K.Red : used || hot ? _ink : K.CardStrong;
            Brush ink = used || hot ? K.Ink : K.Dim;
            _badge.Background = back;
            _badge.Visibility = blocked ? Visibility.Collapsed : Visibility.Visible;
            if (icon == _badgeIcon && ReferenceEquals(ink, _badgeInk)) return;
            _badgeIcon = icon;
            _badgeInk = ink;
            var mark = Ico.Make(icon, 11, ink, 2.4);
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            mark.VerticalAlignment = VerticalAlignment.Center;
            _badge.Child = mark;
        }

        /// <summary>Monta a prévia; o widget que falhar fica só com o ícone grande.</summary>
        public void Build()
        {
            bool ok = false;
            HomePage.RefreshComponent(Item.Id + " (prévia)", () =>
            {
                _tile = HomeTile.Create(Item.Id);
                if (_tile == null) return;
                _tile.Preview();
                _tile.View.Margin = new Thickness(0);
                _host.Child = _tile.View;
                ok = true;
            });
            if (ok) return;
            var fallback = Ico.Make(Item.Icon, 28, K.Faint, 1.6);
            fallback.HorizontalAlignment = HorizontalAlignment.Center;
            fallback.VerticalAlignment = VerticalAlignment.Center;
            _area.Child = fallback;
        }

        public void Release()
        {
            (_tile as MediaTile)?.ReleaseCover();
            _host.Child = null;
            _tile = null;
        }
    }
}

/// <summary>Widget só de desenho: fora do clique, da tabulação, das setas e da árvore de acessibilidade.</summary>
internal sealed class StillHost : Border
{
    public StillHost()
    {
        IsHitTestVisible = false;
        Focusable = false;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.None);
        KeyboardNavigation.SetControlTabNavigation(this, KeyboardNavigationMode.None);
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.None);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Hidden(this);

    sealed class Hidden : FrameworkElementAutomationPeer
    {
        public Hidden(FrameworkElement owner) : base(owner) { }
        protected override List<AutomationPeer> GetChildrenCore() => new();
        protected override bool IsControlElementCore() => false;
        protected override bool IsContentElementCore() => false;
    }
}
