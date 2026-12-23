namespace OrbiTz;

/// <summary>
/// Início no layout Nook do app de referência: barra superior (marca, alfinete, lápis, data, relógio), até quatro
/// widgets lado a lado separados por fios e as abas Diariamente / Trabalho no pé. Os widgets (HomeTiles.cs) são
/// escolhidos em <see cref="HomeBoard"/> e editados na própria página.
/// </summary>
public sealed class HomePage : PollingPage
{
    /// <summary>Mantido para o teste de medida do relógio (vão tinta hora → data).</summary>
    public const double InkGap = 7.2;

    readonly AyaHeader _header;
    // ---- Abas: cada uma tem os próprios widgets
    readonly Grid _daily = new(), _work = new();
    readonly TranslateTransform _shiftDaily = new(), _shiftWork = new();
    readonly Border _tabDaily, _tabWork;
    int _tab = -1;
    readonly Dictionary<string, HomeTile>[] _tiles = { new(), new() };
    readonly List<string>[] _mounted = { new(), new() };
    readonly bool[] _dirty = { true, true };
    // ---- Edição
    bool _editing;
    readonly string?[]?[] _edit = new string?[2][];        // posições da aba em edição (null = vaga)
    readonly Button?[] _slotButtons = new Button?[HomeBoard.Max];
    readonly Grid _board = new();
    readonly Grid _gallery = K.Rows("auto", "*");
    readonly WrapPanel _galleryList = new();
    readonly Button _galleryBack;
    readonly TextBlock _count = K.T("", 11, K.Dim);
    int _gallerySlot = -1;
    // ---- Harness
    readonly List<string>?[] _forced = new List<string>?[2];
    (double Temp, string Label, string Icon)? _shotWx;
    readonly Border _noSlot = new();

    internal bool MediaTimerRunning => AnyTile<MediaTile>(m => m.TimerRunning);
    internal Border AlbumSlot => !_editing && Find<MediaTile>(_tab) is { } media ? media.CoverBox : _noSlot;
    internal bool HasCoverReferences => AnyTile<MediaTile>(m => m.HasCover);
    bool CanAnimate => Polling && MotionOn && Window.GetWindow(View) != null;

    public HomePage()
    {
        _header = new AyaHeader("");
        _header.AddEdit(ToggleEdit);

        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.Children.Add(_header.M(4, 2, 4, 0));
        _daily.RenderTransform = _shiftDaily;
        _work.RenderTransform = _shiftWork;
        _board.Children.Add(_daily);
        _board.Children.Add(_work);

        // ---- Galeria: painel na própria página (um Popup desligaria o ClearType)
        _galleryBack = AyaKit.Circle("chevron-left", "Voltar", CloseGallery, 22, K.CardStrong, K.Fg, 12);
        var galleryHead = new StackPanel { Orientation = Orientation.Horizontal };
        galleryHead.Children.Add(_galleryBack);
        galleryHead.Children.Add(K.T("Adicionar widget", 12, K.Fg, true).M(8, 0, 0, 0).Vc());
        _gallery.Children.Add(galleryHead);
        _gallery.Children.Add(K.Scroll(_galleryList).M(0, 6, 0, 0).At(row: 1));
        _gallery.Visibility = Visibility.Collapsed;
        _galleryList.SizeChanged += (_, e) => { if (e.WidthChanged) FitGallery(); };

        var host = new Grid();
        host.Children.Add(_board);
        host.Children.Add(_gallery);

        _tabDaily = Tab("Diariamente", 0);
        _tabWork = Tab("Trabalho", 1);
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 2, 0, 0) };
        tabs.Children.Add(_tabDaily);
        tabs.Children.Add(_tabWork.M(6, 0, 0, 0));

        var body = new Grid();
        body.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.Children.Add(host);
        body.Children.Add(tabs.At(row: 1));
        _count.HorizontalAlignment = HorizontalAlignment.Right;
        _count.Margin = new Thickness(0, 0, 24 + K.Gap / 2, 0);
        _count.Visibility = Visibility.Collapsed;
        body.Children.Add(_count.At(row: 1));
        var mirror = AyaKit.Circle("camera", "Abrir Espelho", () => Open("mirror"), 24, K.CardStrong, K.Fg, 14);
        mirror.HorizontalAlignment = HorizontalAlignment.Right;
        body.Children.Add(mirror.At(row: 1));
        body.Margin = new Thickness(4, 4, 4, 0);
        Root.Children.Add(body.At(row: 1));

        Root.IsVisibleChanged += (_, _) => ReleaseHiddenCover();
        SelectTab(0);
    }

    Border Tab(string text, int index)
    {
        var tab = new Border
        {
            CornerRadius = new CornerRadius(13), Padding = new Thickness(12, 5, 12, 5),
            Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = K.T(text, 11, K.Dim, true)
        };
        tab.MouseLeftButtonUp += (_, _) => SelectTab(index);
        // Hover na aba inativa: realce discreto; clique encolhe de leve e volta com mola.
        tab.MouseEnter += (_, _) => { if (_tab != index) tab.Background = K.Stroke; };
        tab.MouseLeave += (_, _) => { if (_tab != index) tab.Background = Brushes.Transparent; };
        Interaction.Press(tab, 0.96);
        FK.Focusable(tab, text);
        tab.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { SelectTab(index); e.Handled = true; } };
        return tab;
    }

    // ---- Montagem dos widgets

    IReadOnlyList<string> Desired(int tab) => _forced[tab] ?? HomeBoard.Get(tab);

    static string?[] Slots(IReadOnlyList<string> ids)
    {
        var slots = new string?[HomeBoard.Max];
        for (int i = 0; i < slots.Length && i < ids.Count; i++) slots[i] = ids[i];
        return slots;
    }

    /// <summary>Monta a aba: fora da edição as colunas se redistribuem; na edição há sempre quatro posições.</summary>
    void Mount(int tab)
    {
        var grid = tab == 0 ? _daily : _work;
        var tiles = _tiles[tab];
        string?[] slots = _editing
            ? _edit[tab] ??= Slots(Desired(tab))
            : Desired(tab).Take(HomeBoard.Max).Cast<string?>().ToArray();

        // Quem saiu do quadro é desligado e descartado.
        foreach (var id in tiles.Keys.Where(id => !slots.Contains(id)).ToList())
        {
            var gone = tiles[id];
            RefreshComponent(id, gone.Stop);
            (gone as MediaTile)?.ReleaseCover();
            Detach(gone.View);
            tiles.Remove(id);
        }
        foreach (var tile in tiles.Values)
        {
            Detach(tile.View);
            MotionEngine.Jump(tile.View, UIElement.OpacityProperty, 1);
            tile.View.IsEnabled = true;
        }
        grid.Children.Clear();
        grid.ColumnDefinitions.Clear();
        Array.Clear(_slotButtons);
        _mounted[tab].Clear();
        _dirty[tab] = false;

        var columns = new List<(int Slot, string? Id, HomeTile? Tile)>();
        var seen = new HashSet<string>();
        for (int i = 0; i < slots.Length; i++)
        {
            string? id = slots[i];
            if (id != null && !seen.Add(id)) id = null;
            HomeTile? tile = null;
            if (id != null)
            {
                _mounted[tab].Add(id);
                tile = Obtain(tab, id);
            }
            if (_editing || tile != null) columns.Add((i, id, tile));
        }

        for (int n = 0; n < columns.Count; n++)
        {
            var (slot, id, tile) = columns[n];
            double weight = tile == null ? 1 : n == 0 && tile.WideWhenFirst ? HomeTile.Wide : tile.Weight;
            if (n > 0)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });
                var sep = new Border { Width = 1, Background = K.Stroke, Margin = new Thickness(0, 6, 0, 6), IsHitTestVisible = false };
                grid.Children.Add(sep.At(col: n * 2 - 1));
            }
            else grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });

            FrameworkElement cell;
            if (!_editing) cell = tile!.View;
            else if (id == null) cell = Vacant(slot);
            else cell = Removable(slot, id, tile);
            double top = _editing && id == null ? 4 : 0;
            cell.Margin = n == 0 ? new Thickness(2, top, 6, top) : new Thickness(8, top, 8, top);
            grid.Children.Add(cell.At(col: n * 2));
        }

        if (columns.Count == 0) grid.Children.Add(EmptyBoard());

        if (Polling && tab == _tab) StartTab();
    }

    HomeTile? Obtain(int tab, string id)
    {
        if (_tiles[tab].TryGetValue(id, out var tile)) return tile;
        RefreshComponent(id, () =>
        {
            tile = HomeTile.Create(id);
            if (tile == null) return;
            _tiles[tab][id] = tile;
            if (tile is WeatherTile weather && _shotWx is { } wx) weather.Shot(wx.Temp, wx.Label, wx.Icon);
        });
        return tile;
    }

    static void Detach(FrameworkElement view)
    {
        if (view.Parent is Panel panel) panel.Children.Remove(view);
    }

    /// <summary>Widget em edição: apagado, sem interação e com o botão de remover no canto.</summary>
    Grid Removable(int slot, string id, HomeTile? tile)
    {
        var cell = new Grid();
        if (tile != null)
        {
            MotionEngine.Jump(tile.View, UIElement.OpacityProperty, 0.55);
            tile.View.IsEnabled = false;
            tile.View.Margin = new Thickness(0);
            cell.Children.Add(tile.View);
        }
        else
        {
            var broken = K.T("Indisponível", 11, K.Faint);
            broken.HorizontalAlignment = HorizontalAlignment.Center;
            cell.Children.Add(broken);
        }
        var remove = AyaKit.Circle("minus", "Remover " + HomeBoard.Find(id).Title, () => Remove(slot), 22, K.Red, K.Fg, 12);
        remove.HorizontalAlignment = HorizontalAlignment.Right;
        remove.VerticalAlignment = VerticalAlignment.Top;
        _slotButtons[slot] = remove;
        cell.Children.Add(remove);
        return cell;
    }

    Border Vacant(int slot)
    {
        var face = new StackPanel();
        var plus = Ico.Make("plus", 18, K.Dim, 1.8);
        plus.HorizontalAlignment = HorizontalAlignment.Center;
        face.Children.Add(plus);
        var label = K.T("Adicionar", 11, K.Dim, true);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        face.Children.Add(label.M(0, 6, 0, 0));
        var add = new Button
        {
            Style = K.Ghost, Padding = new Thickness(0), Tag = new CornerRadius(14), Content = face, Cursor = Cursors.Hand
        };
        FK.Accessible(add, $"Adicionar widget na posição {slot + 1}");
        add.Click += (_, _) => OpenGallery(slot);
        _slotButtons[slot] = add;
        return AyaKit.Dashed(add, 14);
    }

    StackPanel EmptyBoard()
    {
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var text = K.T("Nenhum widget nesta aba", 11.5, K.Dim);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        panel.Children.Add(text);
        var pick = AyaKit.Pill("Escolher widgets", () => { EnterEdit(); OpenGallery(0); }, K.Accent, AyaKit.Soft(K.Accent), 28, 11, 12);
        pick.HorizontalAlignment = HorizontalAlignment.Center;
        panel.Children.Add(pick.M(0, 8, 0, 0));
        return panel;
    }

    T? Find<T>(int tab) where T : HomeTile => tab is 0 or 1 ? _tiles[tab].Values.OfType<T>().FirstOrDefault() : null;

    bool AnyTile<T>(Func<T, bool> test) where T : HomeTile =>
        _tiles[0].Values.OfType<T>().Any(test) || _tiles[1].Values.OfType<T>().Any(test);

    // ---- Edição

    void ToggleEdit()
    {
        if (!_editing) { EnterEdit(); return; }
        ExitEdit();
        IslandWindow.Instance?.RestAfterHomeEdit(this);     // aberta pelo atalho, a edição está com o teclado
    }

    void EnterEdit()
    {
        if (_editing) return;
        _editing = true;
        _edit[0] = _edit[1] = null;
        _header.SetEditing(true);
        Remount();
    }

    void ExitEdit()
    {
        if (!_editing) return;
        CloseGallery();
        _editing = false;
        _edit[0] = _edit[1] = null;
        _header.SetEditing(false);
        Remount();
    }

    /// <summary>A aba visível é remontada já; a outra, quando for escolhida.</summary>
    void Remount()
    {
        _dirty[0] = _dirty[1] = true;
        Mount(_tab);
        UpdateCount();
        if (CanAnimate) RevealWidgets(_tab == 0 ? _daily : _work);
    }

    void UpdateCount()
    {
        var slots = _editing ? _edit[_tab] : null;
        _count.Visibility = slots != null ? Visibility.Visible : Visibility.Collapsed;
        if (slots != null) _count.Text = $"{slots.Count(id => id != null)} de {HomeBoard.Max} widgets";
    }

    void Remove(int slot)
    {
        if (!_editing || _edit[_tab] is not { } slots) return;
        slots[slot] = null;
        Commit(slot, slots);
    }

    void Choose(string id)
    {
        int slot = _gallerySlot;
        if (!_editing || slot < 0 || _edit[_tab] is not { } slots) return;
        slots[slot] = id;
        CloseGallery();
        Commit(slot, slots);
    }

    void Commit(int slot, string?[] slots)
    {
        bool keys = Root.IsKeyboardFocusWithin;
        HomeBoard.Save(_tab, slots);
        _forced[_tab] = null;
        Mount(_tab);
        UpdateCount();
        if (keys) FocusSlot(slot);
    }

    void FocusSlot(int slot) =>
        Root.Dispatcher.BeginInvoke(() => { _slotButtons[slot]?.Focus(); }, DispatcherPriority.Input);

    void OpenGallery(int slot)
    {
        if (!_editing || _edit[_tab] is not { } slots) return;
        bool keys = Root.IsKeyboardFocusWithin;
        _gallerySlot = slot;
        _galleryList.Children.Clear();
        foreach (var item in HomeBoard.Available(slots)) _galleryList.Children.Add(GalleryItem(item));
        if (_galleryList.Children.Count == 0) _galleryList.Children.Add(K.T("Todos os widgets já estão no quadro", 11, K.Dim));
        FitGallery();
        _board.Visibility = Visibility.Collapsed;
        _gallery.Visibility = Visibility.Visible;
        if (CanAnimate) Motion.FadeIn(_gallery);
        if (keys)
            Root.Dispatcher.BeginInvoke(() =>
            {
                if (_galleryList.Children.Count > 0 && _galleryList.Children[0] is Button first) first.Focus();
                else _galleryBack.Focus();
            }, DispatcherPriority.Input);
    }

    /// <summary>As colunas dividem a largura inteira, sem sobra à direita.</summary>
    void FitGallery()
    {
        double gap = K.Gap / 4, room = _galleryList.ActualWidth;
        if (room <= 0) return;
        double cell = Math.Floor(room / Math.Max(1, Math.Floor(room / (136 + gap)))) - gap;
        foreach (var item in _galleryList.Children.OfType<Button>()) item.Width = cell;
    }

    Button GalleryItem(HomeBoard.Item item)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Ico.Make(item.Icon, 14, K.Fg, 1.8).Vc());
        row.Children.Add(K.T(item.Title, 11.5, K.Fg, true).M(8, 0, 0, 0).Vc());
        var button = new Button
        {
            Style = K.Ghost, Width = 136, Height = 32, Padding = new Thickness(0), Tag = new CornerRadius(10),
            Background = K.CardStrong, Content = row, Cursor = Cursors.Hand, ToolTip = item.Hint,
            Margin = new Thickness(0, 0, K.Gap / 4, K.Gap / 4)
        };
        FK.Accessible(button, $"{item.Title}. {item.Hint}");
        Interaction.Press(button, 0.97);
        button.Click += (_, _) => Choose(item.Id);
        return button;
    }

    void CloseGallery()
    {
        if (_gallerySlot < 0) return;
        int slot = _gallerySlot;
        bool keys = _gallery.IsKeyboardFocusWithin;
        _gallerySlot = -1;
        _gallery.Visibility = Visibility.Collapsed;
        _board.Visibility = Visibility.Visible;
        _galleryList.Children.Clear();
        if (keys) FocusSlot(slot);
    }

    internal bool Editing => _editing;
    /// <summary>O cursor que escapa da ilha não pode desfazer a edição: ela termina no lápis ou no Esc.</summary>
    public override bool KeepOpen => _editing;

    internal void BeginEdit() => EnterEdit();
    internal void FinishEdit() => ExitEdit();

    /// <summary>Foco de teclado na primeira vaga ou, sem vaga, no lápis: nunca num botão de remover.</summary>
    internal void FocusEdit()
    {
        if (!_editing || _edit[_tab] is not { } slots) return;
        int free = Array.IndexOf(slots, null);
        if (free >= 0) FocusSlot(free);
        else _header.FocusEdit();
    }

    /// <summary>Esc: fecha a galeria e, no toque seguinte, a edição (a janela pergunta aqui antes de recolher a ilha).</summary>
    internal void StepBack()
    {
        if (_gallerySlot >= 0) CloseGallery();
        else ExitEdit();
    }

    // ---- Abas e ciclo de vida

    internal void SelectTab(int i)
    {
        if (_tab == i) return;
        CloseGallery();
        if (Polling) StopTab();
        int prev = _tab;
        _tab = i;
        if (prev >= 0) foreach (var media in _tiles[prev].Values.OfType<MediaTile>()) media.ReleaseCover();
        if (_dirty[i] || _editing) Mount(i);
        PaintTab(_tabDaily, i == 0);
        PaintTab(_tabWork, i == 1);
        UpdateCount();
        // Fora do app real (testes, --shot) troca seca: o PNG precisa da geometria final.
        bool animate = CanAnimate;
        double dir = i > prev ? 1 : -1;
        for (int k = 0; k < 2; k++)
        {
            FrameworkElement tab = k == 0 ? _daily : _work;
            TranslateTransform shift = k == 0 ? _shiftDaily : _shiftWork;
            if (k == i)
            {
                Panel.SetZIndex(tab, 1);
                tab.Visibility = Visibility.Visible;
                if (!animate)
                {
                    Place(tab, shift);
                    continue;
                }
                // A aba nova entra deslizando no sentido do índice; os widgets sobem em cascata logo depois.
                MotionEngine.Jump(tab, UIElement.OpacityProperty, 0);
                MotionEngine.Jump(shift, TranslateTransform.XProperty, dir * 14);
                MotionEngine.To(tab, UIElement.OpacityProperty, 1, Tz.Springs.Fade);
                MotionEngine.To(shift, TranslateTransform.XProperty, 0, Tz.Springs.Content);
                RevealWidgets(tab);
            }
            else if (tab.Visibility == Visibility.Visible)
            {
                Panel.SetZIndex(tab, 0);
                if (!animate)
                {
                    tab.Visibility = Visibility.Collapsed;
                    Place(tab, shift);
                    continue;
                }
                int leaving = k;
                MotionEngine.To(tab, UIElement.OpacityProperty, 0, Tz.Springs.Exit, 0, () =>
                {
                    if (_tab == leaving) return;      // voltou para ela durante a saída: não recolher
                    tab.Visibility = Visibility.Collapsed;
                    Place(tab, shift);
                });
                MotionEngine.To(shift, TranslateTransform.XProperty, -dir * 10, Tz.Springs.Exit);
            }
        }
        if (Polling) StartTab();
    }

    static void Place(FrameworkElement tab, TranslateTransform shift)
    {
        MotionEngine.Jump(tab, UIElement.OpacityProperty, 1);
        MotionEngine.Jump(shift, TranslateTransform.XProperty, 0);
    }

    /// <summary>Widgets das colunas pares (os fios ficam nas ímpares) entram com fade e subida curta, em cascata.</summary>
    static void RevealWidgets(FrameworkElement tab)
    {
        if (tab is not Panel panel) return;
        Motion.RevealAll(panel.Children.OfType<FrameworkElement>()
            .Where(child => Grid.GetColumn(child) % 2 == 0 && child.Visibility == Visibility.Visible),
            Tz.Delays.Content, Tz.Delays.Stagger, 8, 0.985);
    }

    static void PaintTab(Border b, bool on)
    {
        b.Background = on ? K.CardStrong : Brushes.Transparent;
        if (b.Child is TextBlock t) t.Foreground = on ? K.Fg : K.Dim;
    }

    internal static void Open(string page) => IslandWindow.Instance?.OpenPage(page);
    internal static void OpenTasks() => IslandWindow.Instance?.OpenProductivity("tasks");

    protected override void StartPolling()
    {
        _header.Start();
        Settings.Changed += OnBoard;
        SyncBoard();
        StartTab();
    }

    protected override void StopPolling()
    {
        _header.Stop();
        Settings.Changed -= OnBoard;
        ExitEdit();                 // Polling já é falso: a remontagem não religa nada
        StopTab();
        ReleaseHiddenCover();
    }

    void OnBoard()
    {
        if (Polling && !_editing) RefreshComponent(nameof(OnBoard), SyncBoard);
    }

    /// <summary>Configuração mudada por fora (restauração de backup): remonta o que ficou diferente.</summary>
    void SyncBoard()
    {
        if (_editing) return;
        int other = 1 - _tab;
        if (!_mounted[other].SequenceEqual(Desired(other))) _dirty[other] = true;
        if (!_mounted[_tab].SequenceEqual(Desired(_tab))) Mount(_tab);
    }

    void ReleaseHiddenCover()
    {
        if (Polling || Root.IsVisible) return;
        for (int k = 0; k < 2; k++)
            foreach (var media in _tiles[k].Values.OfType<MediaTile>()) media.ReleaseCover();
    }

    void StartTab()
    {
        foreach (var tile in _tiles[_tab].Values.ToList()) RefreshComponent(tile.Id, tile.Start);
    }

    void StopTab()
    {
        foreach (var tile in _tiles[_tab].Values.ToList()) RefreshComponent(tile.Id, tile.Stop);
    }

    void RefreshTab()
    {
        foreach (var tile in _tiles[_tab].Values.ToList()) RefreshComponent(tile.Id, tile.Refresh);
    }

    internal static void RefreshComponent(string component, Action refresh)
    {
        try { refresh(); }
        catch (Exception ex) { Log.Write(new InvalidOperationException($"Início · {component}", ex)); }
    }

    // ---- Harness (--shot/--fixture): mantém a API usada pelo App e pelos testes
    internal void ShotWork()
    {
        bool refreshOnSwitch = Polling && _tab != 1;
        SelectTab(1);
        if (!refreshOnSwitch) RefreshTab();
    }
    public void ShotMedia()
    {
        for (int k = 0; k < 2; k++)
            foreach (var media in _tiles[k].Values.OfType<MediaTile>()) RefreshComponent(media.Id, media.Refresh);
    }
    public void ShotBrightness() { }
    public void ShotDate(DateTime d) { }   // o cabeçalho usa a data real; o parâmetro fica para a API do harness
    public void ShotWeather(double temp, string label, string icon = "cloud")
    {
        _shotWx = (temp, label, icon);
        for (int k = 0; k < 2; k++)
            foreach (var weather in _tiles[k].Values.OfType<WeatherTile>()) weather.Shot(temp, label, icon);
    }

    /// <summary>Entra em edição na aba visível; com a galeria, esvazia a posição de índice 3 sem gravar.</summary>
    internal void ShotEdit(bool gallery)
    {
        EnterEdit();
        if (!gallery || _edit[_tab] is not { } slots) return;
        slots[HomeBoard.Max - 1] = null;
        Mount(_tab);
        UpdateCount();
        OpenGallery(HomeBoard.Max - 1);
    }

    /// <summary>Monta estes widgets na aba, sem gravar.</summary>
    internal void ShotTiles(int tab, params string[] ids)
    {
        ExitEdit();
        _forced[tab] = ids.Take(HomeBoard.Max).ToList();
        _dirty[tab] = true;
        if (_tab != tab) SelectTab(tab);
        else Mount(tab);
        RefreshTab();
    }

    public string ShotClockReport(FrameworkElement root) => "clock: layout Aya";
    public string ShotRowReport(FrameworkElement root, out bool ok)
    {
        Rect Bounds(FrameworkElement element) => element.TransformToAncestor(root)
            .TransformBounds(new Rect(element.RenderSize));
        var media = Find<MediaTile>(0);
        var wx = Find<WeatherTile>(0);
        var lineLeft = _daily.Children.OfType<Border>().SingleOrDefault(b => Grid.GetColumn(b) == 3);
        var lineRight = _daily.Children.OfType<Border>().SingleOrDefault(b => Grid.GetColumn(b) == 5);
        if (media == null || wx == null || lineLeft == null || lineRight == null)
        {
            ok = false;
            return "geometria: a aba Diariamente não está com o quadro padrão";
        }
        var cover = Bounds(media.CoverBox);
        var title = Bounds(media.Title);
        var play = Bounds(media.Play);
        var weather = Bounds(wx.View);
        var left = Bounds(lineLeft);
        var right = Bounds(lineRight);
        double top = title.Top - cover.Top, bottom = play.Bottom - cover.Bottom;
        double dx = (weather.Left + weather.Right - left.Right - right.Left) / 2;
        double dy = (weather.Top + weather.Bottom - left.Top - left.Bottom) / 2;
        ok = cover.Height > 0 && play.Height > 0 && weather.Height > 0 && title.Left >= cover.Right
            && Math.Abs(top) <= .5 && Math.Abs(bottom) <= .5 && Math.Abs(dx) <= .5 && Math.Abs(dy) <= .5;
        return $"geometria em DIP: título/capa {top:F2}, botão/capa {bottom:F2}, clima Δx {dx:F2}, Δy {dy:F2}";
    }
}
