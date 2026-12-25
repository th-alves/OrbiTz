using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace TzOrbity;

/// <summary>
/// Desenho do pescoço entre a borda da tela e a ilha (<see cref="EdgeBond"/>). A janela da ilha é recortada na
/// silhueta e anda com o mouse, então a ligação mora aqui: uma janela pequena colada no topo do monitor, que segue
/// a ilha na horizontal, transparente ao mouse, sem ativação e logo abaixo dela na ordem Z. Pequena de propósito:
/// janela em camadas custa pela área. Só aparece durante o gesto.
/// </summary>
sealed class EdgeNeckWindow : Window
{
    sealed class Stage : FrameworkElement
    {
        public Action<DrawingContext>? Paint;
        protected override void OnRender(DrawingContext dc) => Paint?.Invoke(dc);
    }

    readonly Stage _stage = new() { IsHitTestVisible = false };
    readonly EdgeBond _bond;
    IntPtr _hwnd;
    System.Drawing.Rectangle _area;
    double _dpi = 1;
    Brush _fill = Brushes.Black;
    Pen? _rim;
    IntPtr _island;
    int _left, _wpx;                 // posição e largura atuais em pixels do sistema
    double _cx, _gap, _body, _corner;
    bool _drawn;

    public EdgeNeckWindow(EdgeBond bond)
    {
        _bond = bond;
        _stage.Paint = Draw;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
        Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Focusable = false;
        IsHitTestVisible = false; Topmost = true; WindowStartupLocation = WindowStartupLocation.Manual;
        Left = 0; Top = 0; Width = 1; Height = 1; Content = _stage;
        ScreenCapture.Watch(this);
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            int ex = Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE);
            Native.SetWindowLong(_hwnd, Native.GWL_EXSTYLE, ex | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
        };
    }

    /// <summary>Material da ilha no começo do gesto (o vidro não é recapturado durante o arraste).</summary>
    public void Dress(Brush fill, Brush? rim)
    {
        _fill = fill;
        _rim = rim == null ? null : new Pen(rim, 0.8);
        _rim?.Freeze();
    }

    /// <summary>Segue a ilha: mesmo centro, topo do monitor, logo abaixo dela na ordem Z. Pixels do sistema, imunes ao DPI de origem.</summary>
    public void Follow(System.Drawing.Rectangle area, double dpi, IntPtr island, double cx, double bodyHalf)
    {
        int wpx = (int)Math.Ceiling(2 * (bodyHalf + Tz.Bond.Margin) * dpi), left = area.Left + (int)Math.Round(cx * dpi - wpx / 2.0);
        bool size = wpx != _wpx || dpi != _dpi;
        if (IsVisible && !size && area == _area && left == _left) return;
        _area = area; _dpi = dpi; _island = island; _wpx = wpx; _left = left;
        if (size) { Width = wpx / dpi; Height = Tz.Bond.Strip; }
        if (!IsVisible) Show();
        Snap();
    }

    void Snap() => Native.SetWindowPos(_hwnd, _island, _left, _area.Top, _wpx, (int)Math.Ceiling(Tz.Bond.Strip * _dpi), Native.SWP_NOACTIVATE);

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        // O Windows reescala a janela ao trocar de monitor; quem manda no retângulo é o Follow. Depois do tratamento
        // do WPF, que ainda pode aplicar o retângulo sugerido.
        if (_wpx > 0) Dispatcher.InvokeAsync(() => { if (IsVisible) Snap(); }, System.Windows.Threading.DispatcherPriority.Render);
    }

    /// <summary>
    /// Some. O conteúdo é apagado e só depois a janela é escondida: escondida com o desenho, ela reapresentaria o
    /// pescoço velho por um quadro no gesto seguinte.
    /// </summary>
    public void Clear(bool now)
    {
        _drawn = false;
        _stage.InvalidateVisual();
        if (now) Hide();
        else Dispatcher.InvokeAsync(() => { if (!_drawn && !Busy) Hide(); }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Há um gesto em curso (a janela fica pronta mesmo sem nada desenhado).</summary>
    public bool Busy { get; set; }

    /// <summary>Novo quadro: centro da ilha e distância da borda em DIPs do monitor.</summary>
    public void Update(double cx, double gap, double bodyHalf, double corner)
    {
        bool any = _bond.Linked ? gap > 0.25 : _bond.Tip > 0;
        if (!any && !_drawn) return;      // nada na tela e nada a desenhar
        _drawn = any;
        _cx = cx; _gap = gap; _body = bodyHalf; _corner = corner;
        _stage.InvalidateVisual();
    }

    void Draw(DrawingContext dc)
    {
        if (!_drawn) return;
        dc.PushTransform(new TranslateTransform(_cx - (_left - _area.Left) / _dpi, 0));      // x = 0 é o centro da ilha, como no pincel
        if (_bond.Linked) Neck(dc);
        else
        {
            Nub(dc, 0, 1);           // ponta presa à borda da tela
            Nub(dc, _gap, -1);       // ponta presa à ilha
        }
        dc.Pop();
    }

    void Neck(DrawingContext dc)
    {
        double f = EdgeBond.Fillet(_gap);
        double n = Math.Min(EdgeBond.Half(_gap, _body, _corner, _bond.Reach) * _bond.Joint, Math.Max(0, _body - _corner - f));
        double under = _gap + Tz.Bond.Under;      // entra por baixo da ilha: cobre o quadro de atraso entre as duas janelas
        var arc = new Size(Math.Max(0.01, f), Math.Max(0.01, f));
        var fill = new StreamGeometry();
        using (var c = fill.Open())
        {
            c.BeginFigure(new Point(-n - f, 0), true, true);
            c.ArcTo(new Point(-n, f), arc, 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(-n, _gap - f), true, false);
            c.ArcTo(new Point(-n - f, _gap), arc, 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(-n - f, under), false, false);
            c.LineTo(new Point(n + f, under), false, false);
            c.LineTo(new Point(n + f, _gap), false, false);
            c.ArcTo(new Point(n, _gap - f), arc, 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(n, f), true, false);
            c.ArcTo(new Point(n + f, 0), arc, 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(-n - f, 0), false, false);
        }
        fill.Freeze();
        dc.DrawGeometry(_fill, _rim, fill);
    }

    /// <summary>Metade de um pescoço rompido, presa em <paramref name="y"/> e apontando para <paramref name="dir"/>.</summary>
    void Nub(DrawingContext dc, double y, int dir)
    {
        double k = _bond.Tip;
        if (k <= 0) return;
        double m = Tz.Bond.MinHalf * k, b = m + Math.Min(Tz.Bond.FilletMax, _bond.Reach / 2) * k, h = _bond.Reach / 2 * k;
        double tip = y + dir * h, back = y - dir;      // base rasa: num atraso ela não pode aparecer como um bloco sobre a ilha
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(-b, back), true, true);
            c.LineTo(new Point(-b, y), false, false);
            c.BezierTo(new Point(-m, y), new Point(-m, y + dir * h * 0.35), new Point(-m, tip - dir * m), true, false);
            c.BezierTo(new Point(-m, tip + dir * m * 0.33), new Point(m, tip + dir * m * 0.33), new Point(m, tip - dir * m), true, false);
            c.BezierTo(new Point(m, y + dir * h * 0.35), new Point(m, y), new Point(b, y), true, false);
            c.LineTo(new Point(b, back), false, false);
        }
        g.Freeze();
        dc.DrawGeometry(_fill, _rim, g);
    }
}
