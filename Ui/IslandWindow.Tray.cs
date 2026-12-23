using Shapes = System.Windows.Shapes;

namespace OrbiTz;

/// <summary>
/// Painel dos widgets: abre embaixo da ilha enquanto o Início está em edição e mostra a prévia de cada um. É uma
/// terceira forma na mesma janela (como a cápsula da barra): entra na região de clique, no vidro e no halo, sem HWND
/// próprio, e por isso herda o não-roubo de foco e o teclado da ilha. O conteúdo é de <see cref="WidgetTray"/>.
/// </summary>
public sealed partial class IslandWindow
{
    const double TrayRadius = 28, TrayMinHeight = 160, TrayFoot = 10, TrayRise = 14;
    // Folga embaixo do painel dentro do canvas: o halo do Flutuante precisa dela (ShadowBlur + ShadowDepth).
    const double TrayHaloRoom = ShadowBlur + ShadowDepth + 5;

    readonly Grid _trayHost = new()
    {
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        Visibility = Visibility.Collapsed, Opacity = 0, IsHitTestVisible = false
    };
    readonly Grid _trayStage = new() { IsHitTestVisible = false };      // vidro, tom e borda do painel
    readonly Border _trayBody = new();
    readonly TranslateTransform _trayShift = new();
    readonly Image _trayBackdrop = new() { Stretch = Stretch.Fill };
    readonly Shapes.Rectangle _trayTint = new(), _traySheen = new() { VerticalAlignment = VerticalAlignment.Top },
                              _trayGrain = new() { Fill = GrainBrush };
    readonly Shapes.Path _trayOutline = new() { StrokeThickness = 0.8 }, _trayInner = new() { StrokeThickness = 1.6 };
    readonly RectangleGeometry _trayClip = new() { RadiusX = TrayRadius, RadiusY = TrayRadius };

    HomePage? _trayPage;          // de quem é o conteúdo no palco
    bool _trayOn;                 // está na janela: região, vidro e palco (inclui a saída)
    bool _trayLeaving;            // saindo: ainda desenha, já não recebe clique
    bool _trayRested;             // entrada concluída: só então o halo o inclui
    bool _trayPushed;             // a ilha subiu para o painel caber; volta ao lugar no fim
    Rect _trayRect;               // no canvas, em DIP
    double _trayRoom;             // altura de canvas que o painel pede
    double _photoTray;            // quanto da foto do vidro é do painel (a foto velha não estica até a próxima)

    /// <summary>Quanto o painel acrescenta à altura da ilha, com o vão.</summary>
    double TraySpan => _trayOn ? RailGap + _trayRect.Height : 0;

    void InitTray()
    {
        var photo = new Canvas();
        photo.Children.Add(_trayBackdrop);
        _trayOutline.Data = _trayInner.Data = _trayClip;
        _trayInner.Stroke = InnerRimBrush;
        var stage = _trayStage;
        stage.Clip = _trayClip;
        foreach (var layer in new UIElement[] { photo, _trayTint, _traySheen, _trayGrain, _trayOutline, _trayInner })
            stage.Children.Add(layer);
        _trayHost.Children.Add(stage);
        _trayHost.Children.Add(_trayBody);
        _trayHost.RenderTransform = _trayShift;
        _trayHost.MouseEnter += (_, _) => _collapseT.Stop();
        _root.Children.Add(_trayHost);
    }

    /// <summary>A página avisa que a edição começou ou terminou; a janela põe o painel no palco ou o tira.</summary>
    internal void SyncTray()
    {
        if (!_closed && _st == St.Expanded && CurrentPage() is HomePage { TrayView: { } view } home) OpenTray(home, view);
        else CloseTray();
    }

    bool TrayMotion => S.Animate && !SystemMotion.Snap && !RenderOnly && IsVisible;

    void OpenTray(HomePage home, FrameworkElement view)
    {
        bool fresh = !_trayOn;
        if (_trayBody.Child != view) { ReleaseTrayContent(); _trayBody.Child = view; }
        _trayPage = home;
        _trayOn = true; _trayLeaving = false; _trayRested = false;
        _trayHost.Visibility = Visibility.Visible;
        _trayHost.IsHitTestVisible = true;
        PlaceTray();
        if (!TrayMotion)
        {
            MotionEngine.Jump(_trayHost, UIElement.OpacityProperty, 1);
            MotionEngine.Jump(_trayShift, TranslateTransform.YProperty, 0);
            RestTray();
            return;
        }
        if (fresh)
        {
            MotionEngine.Jump(_trayHost, UIElement.OpacityProperty, 0);
            MotionEngine.Jump(_trayShift, TranslateTransform.YProperty, -TrayRise);
        }
        MotionEngine.To(_trayShift, TranslateTransform.YProperty, 0, Tz.Springs.Content, Tz.Delays.PageIn);
        MotionEngine.To(_trayHost, UIElement.OpacityProperty, 1, Tz.Springs.Fade, Tz.Delays.PageIn, RestTray);
    }

    void RestTray()
    {
        if (!_trayOn || _trayLeaving || _trayRested) return;
        _trayRested = true;
        SyncShadowWindow(true);
    }

    void CloseTray()
    {
        if (!_trayOn || _trayLeaving) return;
        _trayLeaving = true; _trayRested = false;
        _trayHost.IsHitTestVisible = false;
        if (!TrayMotion || (_st == St.Collapsed && S.CollapseSpeed == CollapseMode.Instant)) { DropTray(); return; }
        SyncShadowWindow(true);
        MotionEngine.To(_trayShift, TranslateTransform.YProperty, -TrayRise, Tz.Springs.Content);
        MotionEngine.To(_trayHost, UIElement.OpacityProperty, 0, Tz.Springs.Rapid, 0, () => { if (_trayLeaving) DropTray(); });
    }

    /// <summary>Fim da saída: solta as prévias e devolve a área do painel ao app de baixo.</summary>
    void DropTray()
    {
        if (!_trayOn) return;
        _trayOn = _trayLeaving = _trayRested = false;
        MotionEngine.Jump(_trayHost, UIElement.OpacityProperty, 0);
        MotionEngine.Jump(_trayShift, TranslateTransform.YProperty, 0);
        _trayHost.Visibility = Visibility.Collapsed;
        _trayBackdrop.Source = null;
        ReleaseTrayContent();
        _trayRoom = 0;
        if (_closed) return;
        UpdateRegion();          // antes de encolher: a região não pode passar da janela
        ResizeCanvas();
        SyncShadowWindow(true);
        if (_trayPushed) { _trayPushed = false; Place(); }
        QueueGlassCapture();
    }

    void ReleaseTrayContent()
    {
        _trayBody.Child = null;
        _trayPage?.ReleaseTray();
        _trayPage = null;
    }

    /// <summary>
    /// Lugar e tamanho do painel: a largura do corpo (sem os ombros do Clássico), um vão abaixo dele e a altura do
    /// conteúdo, até onde a tela deixa.
    /// </summary>
    void PlaceTray()
    {
        if (!_trayOn || _trayLeaving || _trayPage is not { } home) return;
        double width = PageWidth - 2 * Ear, top = BodyTop + PageHeight + RailGap;
        double height = Math.Ceiling(home.TrayHeight(width));
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        // O monitor é o do corpo da ilha, não o da janela: com o canvas alto, a maior parte dela pode estar no monitor de baixo.
        var screen = RenderOnly || _hwnd == IntPtr.Zero || !Native.GetWindowRect(_hwnd, out var at) ? null
            : System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((at.Left + at.Right) / 2, at.Top + (int)((BodyTop + PageHeight / 2) * dpi)));
        if (screen != null)
            height = Math.Max(TrayMinHeight, Math.Min(height, Math.Floor((screen.WorkingArea.Bottom - screen.Bounds.Top) / dpi - top - TrayFoot)));
        _trayRoom = top + height + TrayHaloRoom;
        ResizeCanvas();
        _trayRect = new Rect((CanvasWidth - PageWidth) / 2 + Ear, top, width, height);
        _trayHost.Width = width; _trayHost.Height = height;
        _trayHost.Margin = new Thickness(_trayRect.Left, top, 0, 0);
        _trayClip.Rect = new Rect(0, 0, width, height);
        if (screen != null && Native.GetWindowRect(_hwnd, out var rc))
        {
            // Ilha solta na parte de baixo da tela: sobe o que faltar para o painel caber.
            int over = rc.Top + (int)Math.Ceiling((top + height) * dpi) - screen.WorkingArea.Bottom;
            if (over > 0)
            {
                _trayPushed = true;
                Native.SetWindowPos(_hwnd, IntPtr.Zero, rc.Left, rc.Top - over, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            }
        }
        if (_shotBehind) ShotBehind(_behindKind);
        SyncTrayGlass();
        SyncTrayMaterial();
        UpdateRegion();
        SyncShadowWindow(true);
        QueueGlassCapture();
    }

    /// <summary>A foto é a da ilha, no mesmo lugar da tela: começa GlassPad à esquerda do corpo e no topo dele.</summary>
    void SyncTrayGlass()
    {
        if (!_trayOn) return;
        _trayBackdrop.Width = _backdrop.Width; _trayBackdrop.Height = _backdrop.Height;
        Canvas.SetLeft(_trayBackdrop, -(GlassPad + Ear));
        Canvas.SetTop(_trayBackdrop, -(PageHeight + RailGap));
    }

    /// <summary>Repete no painel o material da ilha, como a barra faz (ver SyncRailMaterial).</summary>
    void SyncTrayMaterial()
    {
        if (!_trayOn) return;
        // Foto tirada antes do painel não chega até ele: fica só o tom até a próxima.
        _trayBackdrop.Source = _photoTray > 0 ? _backdrop.Source : null;
        _trayBackdrop.Visibility = _backdrop.Visibility;
        _trayTint.Fill = _tint.Fill; _trayTint.Opacity = _tint.Opacity;
        _traySheen.Fill = _sheen.Fill; _traySheen.Opacity = _sheen.Opacity;
        _traySheen.Visibility = _sheen.Visibility; _traySheen.Height = _sheen.Height;
        _trayOutline.Stroke = _outline.Stroke;
        _trayInner.Visibility = _innerRim.Visibility; _trayInner.Opacity = _innerRim.Opacity;
    }

    /// <summary>Retângulo do painel na janela, ou vazio sem ele (teste em tela real).</summary>
    internal bool GlassBusy => _capturing;
    /// <summary>Ponto da tela dentro do realce do ícone ativo da barra (teste em tela real).</summary>
    internal Point NavSpot(string id) => _navBtns[id].PointToScreen(new Point(5, _navBtns[id].ActualHeight / 2));
    internal Rect TrayBox() => _trayOn ? _trayRect : Rect.Empty;

    bool OnTray(Point p)
        => _trayOn && !_trayLeaving && InsideSilhouette(p.X - _trayRect.X, p.Y - _trayRect.Y, _trayRect.Width, _trayRect.Height, TrayRadius);
}
