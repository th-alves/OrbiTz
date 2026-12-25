namespace TzOrbity;

/// <summary>
/// Painel Prateleira (área de transferência) do ambiente unificado Prateleira/Arquivos: caixa tracejada
/// enquanto está vazia e cartões dos itens copiados quando há conteúdo. Clique copia de volta, duplo clique
/// cola na janela que estava ativa e o alfinete fixa o item.
/// </summary>
sealed class ClipboardPanel : Grid
{
    readonly StackPanel _list = new();
    readonly Border _empty;
    readonly Dictionary<string, bool> _section = new();   // id do item → seção (fixado?) no último desenho
    bool _shown;
    static bool Anim => Settings.Current.Animations && !SystemMotion.Reduced;

    public event Action<bool>? CanClearChanged;

    public ClipboardPanel()
    {
        // A saída ainda pode desenhar os cartões até o fim da transição.
        IsVisibleChanged += (_, _) => ReleaseHiddenCards();
        RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _empty = AyaKit.Dashed(AyaKit.EmptyState(Ico.Make("clipboard", 28, K.Dim, 1.4),
            "Prateleira vazia", "Copie textos, imagens ou arquivos com Ctrl+C."));
        _empty.Margin = new Thickness(4, 8, 4, 6);

        var host = new Grid { Margin = new Thickness(4, 8, 4, 0) };
        host.Children.Add(K.Scroll(_list));
        host.Children.Add(_empty);
        Children.Add(host.At(row: 0));

        var footer = K.T("Clique para copiar · Duplo clique para colar · Só os fixados ficam salvos no disco.", 9.5, K.Faint);
        footer.TextWrapping = TextWrapping.Wrap;
        Children.Add(footer.M(6, 4, 4, 2).At(row: 1));
    }

    public void Shown()
    {
        if (_shown) return;
        _shown = true;
        Svc.Clipboard.Changed += OnChanged;
        Svc.Clipboard.EnsurePinnedImages();
        Rebuild();
    }

    public void Hidden()
    {
        if (!_shown) return;
        _shown = false;
        Svc.Clipboard.Changed -= OnChanged;
        ReleaseHiddenCards();
    }

    void ReleaseHiddenCards()
    {
        if (!_shown && !IsVisible) _list.Children.Clear();
    }

    void OnChanged() => Application.Current.Dispatcher.InvokeAsync(() => { if (_shown) Rebuild(); });

    void Rebuild()
    {
        var prev = new Dictionary<string, bool>(_section);
        _section.Clear();
        _list.Children.Clear();
        var all = Svc.Clipboard.Items.ToList();
        var pinned = all.Where(x => x.Pinned).ToList();
        var recent = all.Where(x => !x.Pinned).ToList();
        CanClearChanged?.Invoke(recent.Count > 0);
        bool empty = all.Count == 0;
        bool wasEmpty = _empty.Visibility == Visibility.Visible;
        _empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        if (empty)
        {
            // Estado vazio entra com fade quando veio de uma lista preenchida.
            if (!wasEmpty && Anim) { MotionEngine.Jump(_empty, UIElement.OpacityProperty, 0); MotionEngine.To(_empty, UIElement.OpacityProperty, 1, Tz.Springs.Fade); }
            else MotionEngine.Jump(_empty, UIElement.OpacityProperty, 1);
            return;
        }
        int entering = 0;
        Section("FIXADOS", pinned, true, prev, ref entering);
        Section("RECENTES", recent, false, prev, ref entering);
    }

    void Section(string title, List<ClipItem> items, bool pinned, Dictionary<string, bool> prev, ref int entering)
    {
        if (items.Count == 0) return;
        _list.Children.Add(K.T(title, 9, K.Label, true).M(2, 2, 0, 6));
        var wrap = new FillWrap(items.Count);
        foreach (var it in items)
        {
            _section[it.Id] = pinned;
            var card = Card(it);
            wrap.Children.Add(card);
            // Entrada progressiva só para quem é novo ou mudou de seção (fixar/desafixar); os demais ficam parados.
            if (!Anim || (prev.TryGetValue(it.Id, out bool wasPinned) && wasPinned == pinned)) continue;
            Motion.FadeIn(card, entering * 16, 6);
            entering++;
        }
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
        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 4, 0) };
        btns.Children.Add(pin); btns.Children.Add(del.M(2, 0, 0, 0));
        btns.Opacity = it.Pinned ? 1 : 0;
        if (it.Pinned) del.Visibility = Visibility.Collapsed;
        grid.Children.Add(btns);

        var done = new Border { Background = K.Hex("#E6000000"), CornerRadius = new CornerRadius(14), Opacity = 0, IsHitTestVisible = false };
        var dsp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        dsp.Children.Add(Ico.Make("check", 15, K.Green, 2.2).M(0, 0, 6, 0)); dsp.Children.Add(K.T("Copiado", 12, K.Fg, true));
        done.Child = dsp; grid.Children.Add(done);

        // Fundo próprio por cartão para o hover trocar a cor por mola (Interaction.Tint).
        var cardCol = ((SolidColorBrush)K.Card).Color;
        var raisedCol = ((SolidColorBrush)K.Raised).Color;
        var bg = new SolidColorBrush(cardCol);
        var card = new Border
        {
            MinWidth = 168, MinHeight = 82, CornerRadius = new CornerRadius(14), Child = grid, Cursor = Cursors.Hand,
            Background = bg, BorderThickness = new Thickness(1), BorderBrush = it.Pinned ? K.CardStrokeHi : K.CardStroke
        };
        K.RoundClip(grid, 13);
        // Hover: eleva de leve com mola, clareia o cartão e mostra os botões com fade; clique encolhe um pouco.
        Interaction.Lift(card, -2.5);
        Interaction.Press(card, 0.975);
        card.MouseEnter += (_, _) =>
        {
            Interaction.Tint(bg, raisedCol);
            if (!it.Pinned) MotionEngine.To(btns, UIElement.OpacityProperty, 1, Tz.Springs.Fade);
        };
        card.MouseLeave += (_, _) =>
        {
            Interaction.Tint(bg, cardCol);
            if (!it.Pinned) MotionEngine.To(btns, UIElement.OpacityProperty, 0, Tz.Springs.Fade);
        };
        bool removing = false;
        del.Click += (_, _) =>
        {
            // Remove com saída (fade + descida curta) antes de tirar da lista; o Rebuild seguinte não anima os demais.
            if (removing) return;
            removing = true;
            btns.IsHitTestVisible = false;
            if (!Anim) { Svc.Clipboard.Remove(it); return; }
            var (_, tt) = Motion.Channels(card);
            MotionEngine.To(tt, TranslateTransform.YProperty, 6, Tz.Springs.Exit);
            MotionEngine.To(card, UIElement.OpacityProperty, 0, Tz.Springs.Exit, 0, () => Svc.Clipboard.Remove(it));
        };
        card.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject d && IsInside<Button>(d)) return;
            e.Handled = true;
            // Cola o que o primeiro clique copiou: a lista já mudou de ordem, e o segundo pode cair em outro cartão.
            if (e.ClickCount >= 2) { if (_copied != null) PasteSoon(_copied); return; }
            _copied = null;
            if (!Svc.Clipboard.Copy(it)) return;
            _copied = it;
            IslandWindow.Instance?.PulseNav("clipboard");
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

    static Button SmallBtn(string icon, Brush fg)
    {
        var b = new Button
        {
            Style = K.Ghost, Content = Ico.Make(icon, 12, fg, 1.9), Padding = new Thickness(5), Tag = new CornerRadius(8), Background = K.Hex("#CC000000")
        };
        Interaction.Press(b, 0.9);
        return b;
    }

    static ClipItem? _copied;

    static void PasteSoon(ClipItem it)
    {
        Application.Current.Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(140);
            // O cartão mostra só o começo do texto, e num terminal a quebra de linha já executa o que foi colado.
            var kind = new System.Text.StringBuilder(64);
            Native.GetClassName(Native.GetForegroundWindow(), kind, kind.Capacity);
            if (it.Kind == ClipKind.Text && Outside.IsTerminal(kind.ToString()) && Outside.RunsWhenPasted(it.Text))
            {
                Hub.Notify("Área de transferência", "Copiado, mas não colado", "O texto tem mais de uma linha e rodaria no terminal. Confira e cole com Ctrl+V.", false);
                return;
            }
            const byte Ctrl = 0x11, V = 0x56; const uint Up = 2;
            Native.keybd_event(Ctrl, 0, 0, UIntPtr.Zero); Native.keybd_event(V, 0, 0, UIntPtr.Zero);
            Native.keybd_event(V, 0, Up, UIntPtr.Zero); Native.keybd_event(Ctrl, 0, Up, UIntPtr.Zero);
        });
    }

    static string CompactWs(string s)
    {
        var t = System.Text.RegularExpressions.Regex.Replace(s.Trim(), @"[ \t]*\r?\n[ \t]*", "↵ ");
        return Outside.Line(t, 160);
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
