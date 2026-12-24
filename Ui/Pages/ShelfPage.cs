using System.Windows.Automation;

namespace TzOrbity;

/// <summary>
/// Ambiente unificado Prateleira/Arquivos: um só palco com dois painéis e um seletor no canto superior direito.
/// A troca de painel usa a mesma transição das abas do Foco (o novo entra por cima com fade + deslize e o antigo
/// sai).
/// </summary>
public sealed class ShelfPage : PollingPage
{
    readonly AyaHeader _header;
    readonly Grid _body = new();
    readonly ClipboardPanel _clipboard = new();
    readonly FilesPanel _files = new();
    readonly FrameworkElement _titleShelf, _titleFiles;
    readonly Button _tabShelf, _tabFiles, _clear;
    readonly TextBlock _tabShelfText, _tabFilesText;
    readonly TranslateTransform _shiftShelf = new(), _shiftFiles = new();
    int _tab;

    public ShelfPage()
    {
        _clipboard.RenderTransform = _shiftShelf;
        _files.RenderTransform = _shiftFiles;
        _files.Visibility = Visibility.Collapsed;
        _body.Children.Add(_clipboard);
        _body.Children.Add(_files);

        var left = new Grid { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        _titleShelf = AyaKit.TitleLeft("clipboard", "Prateleira");
        _titleFiles = AyaKit.TitleLeft("folder", "Arquivos");
        left.Children.Add(_titleShelf);
        left.Children.Add(_titleFiles);

        (_tabShelf, _tabShelfText) = TabButton("clipboard", "Prateleira", "Ver Prateleira");
        (_tabFiles, _tabFilesText) = TabButton("folder", "Arquivos", "Ver Arquivos");
        _tabShelf.Click += (_, _) => SelectTab(0);
        _tabFiles.Click += (_, _) => SelectTab(1);
        var seg = new StackPanel { Orientation = Orientation.Horizontal };
        seg.Children.Add(_tabShelf);
        seg.Children.Add(_tabFiles.M(2, 0, 0, 0));
        var selector = new Border
        {
            Background = K.CardStrong, BorderBrush = K.CardStroke, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(13), Padding = new Thickness(2), Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, Child = seg
        };
        _clear = AyaKit.Circle("trash", "Limpar histórico (mantém os fixados)", () => Svc.Clipboard.ClearUnpinned(), 26, K.CardStrong, K.Dim, 13);
        _clear.Margin = new Thickness(12, 0, 0, 0);
        _clear.IsEnabled = false;
        _clipboard.CanClearChanged += canClear => _clear.IsEnabled = canClear;
        _header = new AyaHeader("", left, _clear, selector);
        _header.SizeChanged += (_, e) => SyncResponsive(e.NewSize.Width);

        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.Children.Add(_header.M(4, 2, 4, 0));
        Root.Children.Add(_body.At(row: 1));
        SelectTab(0);
    }

    internal int Tab => _tab;
    internal int FileTileCount => _files.TileCount;

    public bool PanelVisible(int i) => i == 0
        ? _clipboard.Visibility == Visibility.Visible
        : _files.Visibility == Visibility.Visible;

    static (Button Button, TextBlock Text) TabButton(string icon, string label, string tip)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Ico.Make(icon, 12, K.Label, 1.8).Vc());
        var text = K.T(label, 10.5, K.Label, true).M(6, 0, 0, 0).Vc();
        row.Children.Add(text);
        var b = new Button
        {
            Style = K.Ghost, Height = 24, Padding = new Thickness(8, 0, 9, 0), Tag = new CornerRadius(10),
            Content = row, Cursor = Cursors.Hand, BorderThickness = new Thickness(0), ToolTip = tip
        };
        FK.Accessible(b, tip);
        Interaction.Press(b, 0.97);
        return (b, text);
    }

    static void PaintTab(Button b, bool on)
    {
        b.Background = on ? K.StrokeHi : Brushes.Transparent;
        AutomationProperties.SetItemStatus(b, on ? "Selecionado" : "");
        if (b.Content is not StackPanel sp) return;
        if (sp.Children.Count > 0 && sp.Children[0] is IconHost icon) icon.Stroke = on ? K.Fg : K.Label;
        if (sp.Children.Count > 1 && sp.Children[1] is TextBlock text) text.Foreground = on ? K.Fg : K.Label;
    }

    /// <summary>Largura mínima (460 DIP): o seletor vira ícones e a data sai antes de cortar título/pino/marca.</summary>
    void SyncResponsive(double width)
    {
        if (width <= 0) return;
        bool compact = width < 560;
        SetCompact(_tabShelf, _tabShelfText, compact);
        SetCompact(_tabFiles, _tabFilesText, compact);
        _header.ShowDate(width >= 800);     // com a data, o seletor de abas chegaria ao centro, sob os olhos
    }

    static void SetCompact(Button b, TextBlock text, bool compact)
    {
        var vis = compact ? Visibility.Collapsed : Visibility.Visible;
        if (text.Visibility == vis) return;
        text.Visibility = vis;
        b.Padding = compact ? new Thickness(6, 0, 6, 0) : new Thickness(8, 0, 9, 0);
    }

    /// <summary>Troca o painel ativo com a mesma mola de FocusPage.SelectTab; sem animação em movimento reduzido/render.</summary>
    internal void SelectTab(int i)
    {
        if (i is not (0 or 1)) return;
        int prev = _tab;
        bool changed = i != prev;
        _tab = i;
        _titleShelf.Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed;
        _titleFiles.Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed;
        _clear.Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed;
        PaintTab(_tabShelf, i == 0);
        PaintTab(_tabFiles, i == 1);

        bool animate = changed && Polling && Settings.Current.Animations && !SystemMotion.Reduced;
        double dir = i > prev ? 1 : -1;
        FrameworkElement[] panels = { _clipboard, _files };
        TranslateTransform[] shifts = { _shiftShelf, _shiftFiles };
        for (int k = 0; k < panels.Length; k++)
        {
            var panel = panels[k];
            var shift = shifts[k];
            if (k == i)
            {
                Panel.SetZIndex(panel, 1);
                panel.Visibility = Visibility.Visible;
                if (animate)
                {
                    MotionEngine.Jump(panel, UIElement.OpacityProperty, 0);
                    MotionEngine.Jump(shift, TranslateTransform.XProperty, dir * 14);
                    MotionEngine.To(panel, UIElement.OpacityProperty, 1, Tz.Springs.Fade);
                    MotionEngine.To(shift, TranslateTransform.XProperty, 0, Tz.Springs.Content);
                }
                else
                {
                    MotionEngine.Jump(panel, UIElement.OpacityProperty, 1);
                    MotionEngine.Jump(shift, TranslateTransform.XProperty, 0);
                }
            }
            else if (panel.Visibility == Visibility.Visible)
            {
                Panel.SetZIndex(panel, 0);
                if (animate)
                {
                    int leaving = k;
                    MotionEngine.To(panel, UIElement.OpacityProperty, 0, Tz.Springs.Exit, 0, () =>
                    {
                        if (_tab == leaving) return;      // voltou para ele durante a saída: não recolher
                        panel.Visibility = Visibility.Collapsed;
                        MotionEngine.Jump(panel, UIElement.OpacityProperty, 1);
                        MotionEngine.Jump(shift, TranslateTransform.XProperty, 0);
                    });
                    MotionEngine.To(shift, TranslateTransform.XProperty, -dir * 10, Tz.Springs.Exit);
                }
                else
                {
                    panel.Visibility = Visibility.Collapsed;
                    MotionEngine.Jump(panel, UIElement.OpacityProperty, 1);
                    MotionEngine.Jump(shift, TranslateTransform.XProperty, 0);
                }
            }
        }

        if (Polling && changed)
        {
            if (i == 0) { _files.Hidden(); _clipboard.Shown(); }
            else { _clipboard.Hidden(); _files.Shown(); }
        }
    }

    protected override void StartPolling()
    {
        _header.Start();
        if (_tab == 0) { _files.Hidden(); _clipboard.Shown(); }
        else { _clipboard.Hidden(); _files.Shown(); }
    }

    protected override void StopPolling()
    {
        _header.Stop();
        _clipboard.Hidden();
        _files.Hidden();
    }
}
