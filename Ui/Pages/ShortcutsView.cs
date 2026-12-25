namespace TzOrbity;

/// <summary>O rosto de um atalho: o ícone de verdade do programa, ou um desenho para site e telas do Windows.</summary>
internal static class ShortcutFace
{
    /// <summary>Mostra o desenho na hora e o troca pelo ícone quando ele é lido, fora da interface.</summary>
    public static Grid Mark(ShortcutItem item, double size, bool disc)
    {
        var (icon, ink) = ShortcutBook.Glyph(item);
        var mark = disc ? (FrameworkElement)AyaKit.Badge(icon, ink, size, size / 2) : Ico.Make(icon, size * 0.8, ink, 1.8);
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        mark.VerticalAlignment = VerticalAlignment.Center;
        var host = new Grid { Width = size, Height = size, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center };
        host.Children.Add(mark);
        ShellIcons.Get(item.Command + "\n" + item.Args, () => ShortcutBook.IconTarget(item), image =>
        {
            var picture = new Image { Source = image, Width = size, Height = size };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            host.Children.Clear();
            host.Children.Add(picture);
        });
        return host;
    }
}

/// <summary>
/// Atalhos: a grade e, no lugar dela, a busca que cria um atalho com um clique. O formulário com caminho e argumentos
/// ficou para quem edita.
/// </summary>
sealed class ShortcutsView : PageBase
{
    const double TileHeight = 66, TileGap = 8, RowHeight = 34, RowGap = 6;
    /// <summary>Com a busca aberta, a ilha espera a pessoa ir ao Explorador e voltar arrastando o arquivo.</summary>
    const int PickHoldMs = 90_000;

    readonly WrapPanel _tiles = new();
    readonly ScrollViewer _grid;

    readonly Grid _picker = new() { Visibility = Visibility.Collapsed };
    readonly TextBox _search = K.SlimBox("Nome do programa, site ou pasta");
    readonly WrapPanel _found = new();
    readonly TextBlock _tip = K.T("", 11.5, K.Dim);
    IReadOnlyList<ShortcutPick> _picks = Array.Empty<ShortcutPick>();
    int _query;
    long _pickUntil;
    bool _dialog;

    readonly TextBox _name = K.SlimBox("Nome"), _cmd = K.SlimBox("Programa, pasta, site ou ms-settings:…"), _args = K.SlimBox("Argumentos (opcional)");
    readonly TextBlock _hint = K.T("", 11, K.Orange);
    readonly Border _form;
    ShortcutItem? _editing;

    double _tileWidth = 92, _rowWidth = 180;

    public ShortcutsView()
    {
        _grid = K.Scroll(_tiles);
        Root.Children.Add(_grid);
        BuildPicker();
        Root.Children.Add(_picker);
        _form = BuildForm();
        Root.Children.Add(_form);

        _tiles.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            int columns = Math.Max(3, (int)((e.NewSize.Width + TileGap) / 108));
            // 1 a menos: o arredondamento do layout a 125% empurrava a última coluna para a linha de baixo.
            double width = Math.Floor(e.NewSize.Width / columns) - TileGap - 1;
            if (width <= 0 || Math.Abs(width - _tileWidth) < 0.5) return;
            _tileWidth = width;
            foreach (FrameworkElement tile in _tiles.Children) Fit(tile, _tileWidth);
        };
        _found.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            int columns = Math.Max(2, (int)((e.NewSize.Width + RowGap) / 176));
            double width = Math.Floor(e.NewSize.Width / columns) - RowGap - 1;
            if (width <= 0 || Math.Abs(width - _rowWidth) < 0.5) return;
            _rowWidth = width;
            foreach (FrameworkElement row in _found.Children) Fit(row, _rowWidth);
        };
        Refresh();
    }

    public override bool KeepOpen => _dialog || Picking && Environment.TickCount64 < _pickUntil
        || new[] { _search, _name, _cmd, _args }.Any(b => b.IsKeyboardFocusWithin);

    bool Picking => _picker.Visibility == Visibility.Visible;

    public override void Shown() { Settings.Changed += Refresh; Refresh(); }

    public override void Hidden()
    {
        Settings.Changed -= Refresh;
        if (!_dialog) Show(_grid);
    }

    void Show(FrameworkElement view)
    {
        foreach (var part in new FrameworkElement[] { _grid, _picker, _form }) part.Visibility = part == view ? Visibility.Visible : Visibility.Collapsed;
        _hint.Visibility = Visibility.Collapsed;
        if (view != _form) _editing = null;
        if (view == _grid) { _query++; _found.Children.Clear(); _picks = Array.Empty<ShortcutPick>(); _search.Text = ""; }
    }

    void Type(TextBox box)
    {
        IslandWindow.Instance?.EnableKeyboard();
        Root.Dispatcher.BeginInvoke(() => { if (box.IsVisible) { box.Focus(); box.SelectAll(); } }, DispatcherPriority.Input);
    }

    // ---------------- busca ----------------

    void BuildPicker()
    {
        _picker.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _picker.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });

        _search.Padding = new Thickness(34, 0, 12, 0);
        var glass = Ico.Make("search", 14, K.Dim, 1.8);
        glass.HorizontalAlignment = HorizontalAlignment.Left;
        glass.IsHitTestVisible = false;
        var bar = K.Cols("*", "auto", "auto");
        bar.Children.Add(_search);
        bar.Children.Add(glass.Vc().M(13, 0, 0, 0));
        bar.Children.Add(AyaKit.Pill("Escolher arquivo", Browse, K.Fg, K.CardStrong, 30, 12, 14).At(col: 1).M(6, 0, 0, 0));
        bar.Children.Add(AyaKit.Circle("x", "Voltar aos atalhos", () => Show(_grid), 30, K.CardStrong, K.Dim, 13).At(col: 2).M(6, 0, 4, 0));
        _picker.Children.Add(bar);

        _tip.TextWrapping = TextWrapping.Wrap;
        var list = new StackPanel();
        list.Children.Add(_found);
        list.Children.Add(_tip.M(4, 2, 4, 4));
        _picker.Children.Add(K.Scroll(list).At(row: 1).M(0, 8, 0, 0));

        _search.TextChanged += (_, _) => Search();
        _search.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; if (_picks.Count > 0) Add(_picks[0].Item); }
            else if (e.Key == Key.Escape) { e.Handled = true; Show(_grid); }
        };
        _picker.PreviewMouseMove += (_, _) => _pickUntil = Environment.TickCount64 + PickHoldMs;
    }

    /// <summary>Abre a busca, já com o cursor nela.</summary>
    internal void Pick(string typed = "")
    {
        Show(_picker);
        _pickUntil = Environment.TickCount64 + PickHoldMs;
        if (_search.Text != typed) _search.Text = typed; else Search();
        Type(_search);
    }

    async void Search()
    {
        if (!Picking) return;
        int mine = ++_query;
        _pickUntil = Environment.TickCount64 + PickHoldMs;
        string typed = _search.Text;
        try
        {
            var apps = await AppCatalog.LoadAsync();
            var picks = await ShellIcons.OnSta(() => ShortcutBook.Suggest(typed, apps, typed.Length == 0 ? ShortcutBook.Desktop() : null));
            if (mine != _query || !Picking) return;
            _picks = picks;
            _found.Children.Clear();
            foreach (var pick in picks) _found.Children.Add(Row(pick));
            _tip.Text = picks.Count == 0 ? "Nada com esse nome. Escolha o arquivo ou arraste-o para cá."
                : typed.Length == 0 ? "Também dá para arrastar um programa, uma pasta ou um arquivo para cá." : "";
            _tip.Visibility = _tip.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception e) { Log.Write(e); }
    }

    Button Row(ShortcutPick pick)
    {
        var face = K.Cols("auto", "*");
        face.Children.Add(ShortcutFace.Mark(pick.Item, 20, false).Vc());
        var label = K.T(pick.Label, 12, K.Fg, true);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        face.Children.Add(label.Vc().At(col: 1).M(9, 0, 0, 0));
        face.Margin = new Thickness(10, 0, 10, 0);
        var row = new Button
        {
            Style = K.Ghost, Height = RowHeight, Padding = new Thickness(0), Tag = new CornerRadius(12), Background = K.Card,
            Margin = new Thickness(0, 0, RowGap, RowGap), Content = face, ToolTip = pick.Label + "\n" + pick.Detail
        };
        FK.Accessible(row, "Adicionar " + pick.Label + ", " + pick.Detail);
        Interaction.Press(row, 0.97);
        Fit(row, _rowWidth);
        row.Click += (_, _) => Add(pick.Item);
        return row;
    }

    async void Browse()
    {
        // O atalho .lnk chega inteiro: quem o resolve é o ShortcutBook, que guarda também os argumentos.
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Escolher o que o atalho abre", DereferenceLinks = false, Multiselect = true,
            Filter = "Programas e atalhos|*.exe;*.lnk;*.url;*.bat;*.cmd|Todos os arquivos|*.*"
        };
        _dialog = true;
        try { if (dialog.ShowDialog() == true) await Take(dialog.FileNames); }
        catch (Exception e) { Log.Write(e); }
        finally { _dialog = false; }
    }

    /// <summary>Cria um atalho para cada arquivo ou pasta: os que foram arrastados para a página ou escolhidos na janela.</summary>
    internal async Task Take(IReadOnlyList<string> paths)
    {
        var items = await ShellIcons.OnSta(() => paths.Select(ShortcutBook.FromFile).ToList());
        foreach (var item in items) Add(item);
    }

    void Add(ShortcutItem item)
    {
        var all = Settings.Current.Shortcuts;
        if (!all.Any(s => s.Command.Equals(item.Command, StringComparison.OrdinalIgnoreCase) && s.Args == item.Args))
            all.Add(new() { Name = item.Name, Command = item.Command, Args = item.Args });
        Show(_grid);
        Settings.Apply();
        Refresh();
        var tile = _tiles.Children.OfType<Button>().FirstOrDefault(b => b.DataContext is ShortcutItem s && s.Command == item.Command && s.Args == item.Args);
        if (tile == null) return;
        tile.Dispatcher.BeginInvoke(() => tile.BringIntoView(), DispatcherPriority.Loaded);
        if (!MotionOn) return;
        var scale = new ScaleTransform(0.8, 0.8);
        tile.RenderTransformOrigin = new Point(0.5, 0.5);
        tile.RenderTransform = scale;
        MotionEngine.To(scale, ScaleTransform.ScaleXProperty, 1, Tz.Springs.Content);
        MotionEngine.To(scale, ScaleTransform.ScaleYProperty, 1, Tz.Springs.Content);
    }

    // ---------------- edição ----------------

    Border BuildForm()
    {
        var top = K.Cols("150", "*");
        top.Children.Add(_name);
        top.Children.Add(_cmd.At(col: 1).M(6, 0, 0, 0));
        var bottom = K.Cols("*", "auto", "auto");
        bottom.Children.Add(_args);
        bottom.Children.Add(AyaKit.Pill("Cancelar", () => Show(_grid), K.Fg, K.CardStrong, 30, 12, 13).At(col: 1).M(6, 0, 0, 0));
        bottom.Children.Add(AyaKit.Pill("Salvar", Save, K.Accent, AyaKit.Soft(K.Accent, 0x40), 30, 12, 15).At(col: 2).M(6, 0, 0, 0));
        var inside = new StackPanel();
        inside.Children.Add(K.T("Editar atalho", 12.8, K.Fg, true).M(4, 0, 0, 8));
        inside.Children.Add(top);
        inside.Children.Add(bottom.M(0, 6, 0, 0));
        inside.Children.Add(_hint.M(4, 4, 0, 0));
        foreach (var box in new[] { _name, _cmd, _args })
        {
            box.TextChanged += (_, _) => _hint.Visibility = Visibility.Collapsed;
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; Save(); }
                else if (e.Key == Key.Escape) { e.Handled = true; Show(_grid); }
            };
        }
        var card = AyaKit.Card(inside, 10, 20);
        card.VerticalAlignment = VerticalAlignment.Top;
        card.Visibility = Visibility.Collapsed;
        return card;
    }

    internal void EditFirst() { if (Settings.Current.Shortcuts.FirstOrDefault() is { } item) Edit(item); }

    void Edit(ShortcutItem item)
    {
        Show(_form);
        _editing = item;
        (_name.Text, _cmd.Text, _args.Text) = (item.Name, item.Command, item.Args);
        Type(_name);
    }

    void Save()
    {
        string name = _name.Text.Trim(), command = _cmd.Text.Trim().Trim('"').Trim();
        if (name.Length == 0 || command.Length == 0)
        {
            _hint.Text = "Informe o nome e o que o atalho deve abrir.";
            _hint.Visibility = Visibility.Visible;
            (name.Length == 0 ? _name : _cmd).Focus();
            return;
        }
        if (_editing is { } item) (item.Name, item.Command, item.Args) = (name, command, _args.Text.Trim());
        Show(_grid);
        Settings.Apply();
        Refresh();
    }

    // ---------------- grade ----------------

    static void Fit(FrameworkElement tile, double width)
    {
        tile.Width = width;
        if (tile is Button { Content: FrameworkElement content }) content.Width = width - content.Margin.Left - content.Margin.Right - 4;
    }

    static StackPanel TileFace(FrameworkElement mark, string label)
    {
        var face = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        face.Children.Add(mark);
        var text = K.T(label, 12, K.Fg, true);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        face.Children.Add(text.M(3, 5, 3, 0));
        return face;
    }

    Button Tile(FrameworkElement content, string name)
    {
        var b = new Button
        {
            Style = K.Ghost, Content = content, Height = TileHeight, Padding = new Thickness(0), Tag = new CornerRadius(16),
            Margin = new Thickness(0, 0, TileGap, TileGap)
        };
        FK.Accessible(b, name);
        Interaction.Press(b, 0.97);
        Fit(b, _tileWidth);
        return b;
    }

    static MenuItem Entry(string text, Action click)
    {
        var item = new MenuItem { Header = text };
        item.Click += (_, _) => click();
        return item;
    }

    void Refresh()
    {
        _tiles.Children.Clear();
        foreach (var s in Settings.Current.Shortcuts.ToList())
        {
            var b = Tile(TileFace(ShortcutFace.Mark(s, 30, true), s.Name), s.Name);
            b.DataContext = s;
            b.Background = K.Card;
            b.Click += (_, _) => ShortcutBook.Run(s);
            var menu = new ContextMenu();
            menu.Items.Add(Entry("Editar atalho", () => Edit(s)));
            menu.Items.Add(Entry("Remover atalho", () => { Settings.Current.Shortcuts.Remove(s); Settings.Apply(); Refresh(); }));
            b.ContextMenu = menu;
            b.ToolTip = s.Name + "\nClique direito para editar ou remover";
            _tiles.Children.Add(b);
        }

        var plus = AyaKit.Badge("plus", K.Dim, 30, 15);
        plus.HorizontalAlignment = HorizontalAlignment.Center;
        var dashed = AyaKit.Dashed(TileFace(plus, "Adicionar"), 16);
        dashed.Height = TileHeight;
        var add = Tile(dashed, "Adicionar atalho");
        add.Click += (_, _) => Pick();
        _tiles.Children.Add(add);
    }
}
