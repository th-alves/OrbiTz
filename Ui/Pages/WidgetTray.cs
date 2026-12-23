using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls.Primitives;

namespace OrbiTz;

/// <summary>
/// Painel de widgets da edição do Início: todos os widgets do catálogo em prévia real, para colocar ou tirar do
/// quadro. É só o conteúdo (transparente, sem borda): o vidro, a posição e a entrada são da janela. As prévias são
/// widgets de verdade que nunca recebem <see cref="HomeTile.Start"/>: sem timer, evento, varredura ou rede.
/// </summary>
internal sealed class WidgetTray
{
    const double Side = 14, HeadHeight = 22, HeadGap = 10, CardGap = 8, CardHeight = 116, MinCard = 140;
    const double PreviewHeight = 84, PreviewRow = 88, PreviewInset = 6, LabelInset = 8, BadgeSize = 18, Slack = 2;
    /// <summary>Tamanho que o widget tem no quadro do Início; a prévia é montada nele e só então reduzida.</summary>
    const double NaturalWidth = 190, MediaWidth = NaturalWidth * HomeTile.Wide, NaturalHeight = 118;
    const int Batch = 3;

    readonly Action<string> _toggle;
    readonly Grid _root = new();
    readonly UniformGrid _grid = new() { Columns = 5, VerticalAlignment = VerticalAlignment.Top };
    readonly TextBlock _subtitle = K.T("", 11.5, K.Faint), _hint = K.T("", 11, K.Faint);
    readonly List<Entry> _cards = new();
    readonly Action _step;
    DispatcherOperation? _pending;
    int _next;

    public WidgetTray(Action<string> toggle)
    {
        _toggle = toggle;
        _step = BuildBatch;

        var body = K.Rows("auto", "*");
        body.Margin = new Thickness(Side);
        var head = K.Cols("auto", "*", "auto");
        head.Height = HeadHeight;
        head.Children.Add(K.T("Widgets", 13, K.Fg, true));
        head.Children.Add(_subtitle.M(CardGap, 0, CardGap, 0).At(col: 1));
        head.Children.Add(_hint.At(col: 2));
        body.Children.Add(head);

        KeyboardNavigation.SetDirectionalNavigation(_grid, KeyboardNavigationMode.Contained);
        // A folga dos cartões (e do anel de foco) sai pela margem negativa da rolagem, que não a recorta.
        var scroll = K.Scroll(_grid, edgeFade: false);     // o degrau de fim de rolagem é opaco e apareceria sobre o vidro
        scroll.Margin = new Thickness(-CardGap / 2, HeadGap - CardGap / 2, -CardGap / 2, -CardGap / 2);
        body.Children.Add(scroll.At(row: 1));
        _root.Children.Add(body);
        _root.SizeChanged += (_, e) => { if (e.WidthChanged) _grid.Columns = Columns(e.NewSize.Width); };
    }

    public FrameworkElement View => _root;

    static int Columns(double width) =>
        Math.Clamp((int)Math.Floor((width - 2 * Side + CardGap) / (MinCard + CardGap)), 3, 5);

    /// <summary>Margens, cabeçalho e todas as linhas, em DIP. Não depende de layout já feito.</summary>
    public double HeightFor(double width)
    {
        int columns = Columns(width);
        int rows = (HomeBoard.All.Length + columns - 1) / columns;
        return 2 * Side + HeadHeight + HeadGap + rows * CardHeight + (rows - 1) * CardGap + Slack;
    }

    public void Sync(IReadOnlyList<string?> slots, int target, string tabTitle)
    {
        // A vaga de destino é marcada no próprio quadro; os cartões dependem só do que está ocupado.
        if (_cards.Count == 0) Create();
        int count = slots.Count(id => id != null);
        bool full = count >= slots.Count;
        _subtitle.Text = $"{tabTitle} · {count} de {slots.Count}";
        _hint.Text = full ? "Remova um para abrir espaço" : "Clique para adicionar ou remover";
        _hint.Foreground = full ? K.Orange : K.Faint;
        foreach (var card in _cards) card.Set(slots.Contains(card.Item.Id), full);
        Schedule();
    }

    public void FocusFirst() => _root.Dispatcher.BeginInvoke(() =>
    {
        if (_cards.Count > 0) _cards[0].Button.Focus();
    }, DispatcherPriority.Input);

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

    sealed class Entry
    {
        public readonly HomeBoard.Item Item;
        public readonly Button Button;
        readonly Grid _face = K.Rows("auto", "*");
        readonly Border _area;
        readonly PreviewHost _host;
        readonly Border _badge;
        readonly FrameworkElement _icon;
        readonly TextBlock _name;
        HomeTile? _tile;
        bool _used, _full;
        string? _badgeIcon;
        Brush? _badgeInk;

        public Entry(HomeBoard.Item item)
        {
            Item = item;
            _host = new PreviewHost
            {
                Width = item.Id == "media" ? MediaWidth : NaturalWidth, Height = NaturalHeight,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            _area = new Border
            {
                Height = PreviewHeight, ClipToBounds = true, IsHitTestVisible = false, Child = _host,
                Margin = new Thickness(PreviewInset, PreviewRow - PreviewHeight, PreviewInset, 0)
            };
            Fit(MinCard - 2 * PreviewInset);
            _area.SizeChanged += (_, e) => { if (e.WidthChanged) Fit(e.NewSize.Width); };
            _face.Height = CardHeight - 2;          // o contorno ocupa 1 DIP em cima e embaixo
            _face.Children.Add(_area);

            // Nome à esquerda e selo à direita, na mesma linha: em cima dele o selo cobria a prévia.
            var label = K.Cols("auto", "*", "auto");
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(LabelInset, 0, CardGap - 2, 0);
            _icon = Ico.Make(item.Icon, 14, K.Fg, 1.8).Vc();
            _name = K.T(item.Title, 11, K.Fg, true).M(5, 0, 0, 0).Vc();
            label.Children.Add(_icon);
            label.Children.Add(_name.At(col: 1));
            _face.Children.Add(label.At(row: 1));

            _badge = new Border
            {
                Width = BadgeSize, Height = BadgeSize, CornerRadius = new CornerRadius(BadgeSize / 2), IsHitTestVisible = false
            };
            label.Children.Add(_badge.At(col: 2));

            Button = new Button
            {
                Style = K.Ghost, Height = CardHeight, Margin = new Thickness(CardGap / 2), Padding = new Thickness(0),
                Tag = new CornerRadius(14), Background = K.Card, BorderBrush = K.Stroke,
                BorderThickness = new Thickness(1), Content = _face, Cursor = Cursors.Hand
            };
            FK.Accessible(Button, item.Title);
            Interaction.Press(Button, 0.97);
            // O estilo Ghost centraliza o conteúdo: a face precisa da largura do botão.
            Button.SizeChanged += (_, e) => { if (e.WidthChanged) _face.Width = Math.Max(0, e.NewSize.Width - 2); };
            Button.MouseEnter += (_, _) => PaintBadge();
            Button.MouseLeave += (_, _) => PaintBadge();
            Button.GotKeyboardFocus += (_, _) => PaintBadge();
            Button.LostKeyboardFocus += (_, _) => PaintBadge();
        }

        /// <summary>LayoutTransform (e não RenderTransform ou Viewbox): o texto reduzido continua nítido.</summary>
        void Fit(double width)
        {
            double scale = Math.Min(width / _host.Width, PreviewHeight / NaturalHeight);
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
            _area.Opacity = blocked ? 0.45 : 1;
            _icon.Opacity = blocked ? 0.5 : 1;
            _name.Foreground = blocked ? K.Faint : K.Fg;
            Button.BorderBrush = used ? K.Accent : K.Stroke;
            Button.ToolTip = blocked ? "Remova um widget para abrir espaço" : Item.Hint;
            AutomationProperties.SetName(Button, used ? "Remover " + Item.Title
                : blocked ? $"{Item.Title}. Quadro cheio" : $"Adicionar {Item.Title}. {Item.Hint}");
            PaintBadge();
        }

        void PaintBadge()
        {
            bool hot = Button.IsMouseOver
                || Button.IsKeyboardFocused && InputManager.Current.MostRecentInputDevice is KeyboardDevice;
            bool blocked = _full && !_used;
            string icon = !_used ? "plus" : hot ? "minus" : "check";
            Brush back = _used ? hot ? K.Red : K.Accent : hot && !blocked ? K.Accent : K.CardStrong;
            Brush ink = _used ? hot ? K.Fg : K.Ink : blocked ? K.Faint : hot ? K.Ink : K.Dim;
            _badge.Background = back;
            _badge.Opacity = blocked ? 0.5 : 1;
            if (icon == _badgeIcon && ReferenceEquals(ink, _badgeInk)) return;
            _badgeIcon = icon;
            _badgeInk = ink;
            var mark = Ico.Make(icon, 11, ink, 2.2);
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

    /// <summary>Prévia é só desenho: fora do clique, da tabulação, das setas e da árvore de acessibilidade.</summary>
    sealed class PreviewHost : Border
    {
        public PreviewHost()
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
}
