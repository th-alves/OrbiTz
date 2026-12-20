namespace TzIsland;

/// <summary>
/// Prateleira (área de transferência) no layout do app de referência: barra superior com o título, caixa
/// tracejada enquanto está vazia e cartões dos itens copiados quando há conteúdo. Clique copia de volta,
/// duplo clique cola na janela que estava ativa e o alfinete fixa o item.
/// </summary>
public sealed class ClipboardPage : PageBase
{
    readonly AyaHeader _header;
    readonly StackPanel _list = new();
    readonly Border _empty;

    public ClipboardPage()
    {
        _header = new AyaHeader("Prateleira", AyaKit.TitleLeft("clipboard", "Prateleira"),
            AyaKit.Circle("trash", "Limpar histórico (mantém os fixados)", () => Svc.Clipboard.ClearUnpinned(), 26, K.CardStrong, K.Dim, 13));
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.Children.Add(_header.M(4, 2, 4, 0));

        // Estado vazio: caixa tracejada com o ícone e o texto central (como a referência).
        var emptyIn = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var ic = Ico.Make("clipboard", 24, K.Muted, 1.5);
        ic.HorizontalAlignment = HorizontalAlignment.Center;
        emptyIn.Children.Add(ic);
        var lbl = K.T("O texto copiado aparece aqui", 12, K.Dim);
        lbl.HorizontalAlignment = HorizontalAlignment.Center;
        emptyIn.Children.Add(lbl.M(0, 10, 0, 0));
        var hint = K.T("Copie algo (Ctrl+C) e o item aparece nesta prateleira.", 10, K.Muted);
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        emptyIn.Children.Add(hint.M(0, 4, 0, 0));
        _empty = AyaKit.Dashed(emptyIn);
        _empty.Margin = new Thickness(4, 8, 4, 6);

        var host = new Grid { Margin = new Thickness(4, 8, 4, 0) };
        host.Children.Add(K.Scroll(_list));
        host.Children.Add(_empty);
        Root.Children.Add(host.At(row: 1));

        Root.Children.Add(K.T("Clique copia · duplo clique cola · o alfinete fixa o item (só os fixados ficam salvos no disco)", 9.5, K.Faint).M(6, 4, 4, 2).At(row: 2));
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
    }

    public override void Shown() { _header.Start(); Svc.Clipboard.Changed += OnChanged; Rebuild(); }
    public override void Hidden() { _header.Stop(); Svc.Clipboard.Changed -= OnChanged; }
    void OnChanged() => Application.Current.Dispatcher.InvokeAsync(Rebuild);

    void Rebuild()
    {
        _list.Children.Clear();
        var all = Svc.Clipboard.Items.ToList();
        var pinned = all.Where(x => x.Pinned).ToList();
        var recent = all.Where(x => !x.Pinned).ToList();
        _empty.Visibility = all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (all.Count == 0) return;
        Section("FIXADOS", pinned);
        Section("RECENTES", recent);
    }

    void Section(string title, List<ClipItem> items)
    {
        if (items.Count == 0) return;
        _list.Children.Add(K.T(title, 9, K.Label, true).M(2, 2, 0, 6));
        var wrap = new FillWrap(items.Count);
        foreach (var it in items) wrap.Children.Add(Card(it));
        _list.Children.Add(wrap);
    }

    static string Ago(DateTime t)
    {
        var d = DateTime.Now - t;
        if (d.TotalSeconds < 60) return "agora";
        if (d.TotalMinutes < 60) return $"há {(int)d.TotalMinutes} min";
        return t.Date == DateTime.Today ? t.ToString("HH:mm", CultureInfo.InvariantCulture) : t.ToString("dd/MM", CultureInfo.InvariantCulture);
    }

    UIElement Card(ClipItem it)
    {
        var grid = new Grid();
        string kindIcon = it.Kind switch { ClipKind.Image => "image", ClipKind.Files => "file", _ => "file-text" };

        var body = new StackPanel { Margin = new Thickness(11, 9, 11, 9) };
        var top = K.Cols("auto", "*");
        top.Children.Add(Ico.Make(kindIcon, 12, K.Label, 1.8).M(0, 0, 6, 0).Vc());
        top.Children.Add(K.T(Ago(it.Time), 9, K.Label).At(col: 1).Vc());
        body.Children.Add(top);

        if (it.Kind == ClipKind.Image && it.Image != null)
        {
            var img = new Image { Source = it.Image, Stretch = Stretch.UniformToFill };
            var host = new Border { Height = 46, CornerRadius = new CornerRadius(8), Background = K.CardStrong, Child = img, Margin = new Thickness(0, 6, 0, 0) };
            K.RoundClip(img, 8);
            body.Children.Add(host);
        }
        else
        {
            string txt = it.Kind == ClipKind.Text ? CompactWs(it.Text) : it.Preview;
            var tb = K.T(txt, 11.5, K.Fg);
            tb.TextWrapping = TextWrapping.Wrap; tb.TextTrimming = TextTrimming.CharacterEllipsis; tb.MaxHeight = 48; tb.Margin = new Thickness(0, 6, 0, 0);
            if (it.Kind == ClipKind.Text && LooksLikeCode(it.Text)) tb.FontFamily = K.Mono;
            body.Children.Add(tb);
        }
        grid.Children.Add(body);

        var pin = SmallBtn("pin", it.Pinned ? K.White : K.Dim);
        pin.ToolTip = it.Pinned ? "Desafixar" : "Fixar";
        FK.Accessible(pin, it.Pinned ? "Desafixar" : "Fixar");
        pin.Click += (_, _) => Svc.Clipboard.TogglePin(it);
        var del = SmallBtn("x", K.Dim); del.ToolTip = "Remover";
        FK.Accessible(del, "Remover");
        del.Click += (_, _) => Svc.Clipboard.Remove(it);
        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 4, 0) };
        btns.Children.Add(pin); btns.Children.Add(del.M(2, 0, 0, 0));
        btns.Opacity = it.Pinned ? 1 : 0;
        if (it.Pinned) del.Visibility = Visibility.Collapsed;
        grid.Children.Add(btns);

        var done = new Border { Background = K.Hex("#E6000000"), CornerRadius = new CornerRadius(14), Opacity = 0, IsHitTestVisible = false };
        var dsp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        dsp.Children.Add(Ico.Make("check", 15, K.Green, 2.2).M(0, 0, 6, 0)); dsp.Children.Add(K.T("Copiado", 12, K.Fg, true));
        done.Child = dsp; grid.Children.Add(done);

        var card = new Border
        {
            MinWidth = 168, MinHeight = 82, CornerRadius = new CornerRadius(14), Child = grid, Cursor = Cursors.Hand,
            Background = K.Card, BorderThickness = new Thickness(1), BorderBrush = it.Pinned ? K.CardStrokeHi : K.CardStroke
        };
        K.RoundClip(grid, 13);
        card.MouseEnter += (_, _) => { if (!it.Pinned) btns.Opacity = 1; card.Background = K.Raised; };
        card.MouseLeave += (_, _) => { if (!it.Pinned) btns.Opacity = 0; card.Background = K.Card; };
        card.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject d && IsInside<Button>(d)) return;
            e.Handled = true;
            if (e.ClickCount >= 2) { PasteSoon(); return; }
            if (!Svc.Clipboard.Copy(it)) return;
            MotionEngine.To(done, UIElement.OpacityProperty, 1, Tz.Springs.Fade, 0,
                () => MotionEngine.To(done, UIElement.OpacityProperty, 0, Tz.Springs.Fade, 0.55));
        };
        return card;
    }

    static bool IsInside<T>(DependencyObject d) where T : DependencyObject
    {
        while (d != null) { if (d is T) return true; d = VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d); }
        return false;
    }

    static Button SmallBtn(string icon, Brush fg) => new()
    {
        Style = K.Ghost, Content = Ico.Make(icon, 12, fg, 1.9), Padding = new Thickness(5), Tag = new CornerRadius(8), Background = K.Hex("#CC000000")
    };

    static void PasteSoon()
    {
        Application.Current.Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(140);
            const byte Ctrl = 0x11, V = 0x56; const uint Up = 2;
            Native.keybd_event(Ctrl, 0, 0, UIntPtr.Zero); Native.keybd_event(V, 0, 0, UIntPtr.Zero);
            Native.keybd_event(V, 0, Up, UIntPtr.Zero); Native.keybd_event(Ctrl, 0, Up, UIntPtr.Zero);
        });
    }

    static string CompactWs(string s)
    {
        var t = System.Text.RegularExpressions.Regex.Replace(s.Trim(), @"[ \t]*\r?\n[ \t]*", "↵ ");
        return t.Length > 160 ? t[..160] : t;
    }

    static bool LooksLikeCode(string s) => s.Contains('{') && s.Contains('}') || s.Contains("=>") || s.Contains(";\n") || s.Contains("</");

    /// <summary>Fileira que enche a linha: quantos cartões couberem, cada um dividindo a largura útil por igual.</summary>
    sealed class FillWrap : Panel
    {
        const double Gap = 8, MinItem = 168;
        readonly int _max;
        public FillWrap(int max) { _max = Math.Max(1, max); }

        int Columns(double width) => Math.Clamp((int)Math.Floor((width + Gap) / (MinItem + Gap)), 1, _max);
        double Cell(double width, int cols) => (width - (cols - 1) * Gap) / cols;

        protected override Size MeasureOverride(Size available)
        {
            double width = double.IsInfinity(available.Width) ? MinItem : available.Width;
            int cols = Columns(width);
            double cell = Cell(width, cols), y = 0, rowH = 0;
            int inRow = 0;
            foreach (UIElement c in InternalChildren)
            {
                c.Measure(new Size(cell, double.PositiveInfinity));
                rowH = Math.Max(rowH, c.DesiredSize.Height);
                if (++inRow == cols) { y += rowH + Gap; rowH = 0; inRow = 0; }
            }
            return new Size(width, Math.Max(0, y + rowH));
        }

        protected override Size ArrangeOverride(Size final)
        {
            int cols = Columns(final.Width), n = InternalChildren.Count;
            double cell = Cell(final.Width, cols), y = 0;
            for (int start = 0; start < n; start += cols)
            {
                int count = Math.Min(cols, n - start);
                double h = 0;
                for (int i = 0; i < count; i++) h = Math.Max(h, InternalChildren[start + i].DesiredSize.Height);
                for (int i = 0; i < count; i++)
                    InternalChildren[start + i].Arrange(new Rect(i * (cell + Gap), y, cell, h));
                y += h + Gap;
            }
            return final;
        }
    }
}
