using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TzIsland;

/// <summary>
/// Descolar e grudar ao arrastar (modo Clássico). O arraste continua sendo do Windows (DragMove); aqui um consumidor
/// do relógio único lê a posição a cada quadro, muda os cantos de cima da ilha e desenha o pescoço até a borda.
/// Solta com o pescoço inteiro, a ilha é puxada de volta por mola; solta depois de romper, fica onde caiu.
/// O Flutuante não participa: ele nunca encosta na borda.
/// </summary>
public sealed partial class IslandWindow
{
    sealed class BondSink : IFrameSink
    {
        readonly IslandWindow _w;
        public BondSink(IslandWindow w) { _w = w; }
        public bool Step(double dt) => _w.BondStep(dt);
    }

    readonly EdgeBond _bond = new();
    readonly Spring _glue = new Spring(0).Tune(0.1, 1);    // distância até a borda na volta por mola (DIP)
    BondSink? _bondSink;
    EdgeNeckWindow? _neck;
    bool _bonding, _gluing;
    int _glueX;
    (IslandAnchor, int, double, double) _gluePlace;   // posição configurada quando a volta começou
    double _edgeGap;                 // distância atual entre a ilha e a borda (DIP): decide ombro ou canto redondo
    System.Drawing.Rectangle _bondArea;
    double _bondDpi = 1, _bondLast;

    /// <summary>Ilha do Clássico longe da borda e parada: é um cartão solto, sem os ombros do notch.</summary>
    bool Detached => !Floating && !_bonding && _edgeGap >= Tz.Bond.EarFade;

    void SetEdgeGap(double gap)
    {
        gap = Floating || RenderOnly ? 0 : Math.Max(0, gap);
        if (Math.Abs(gap - _edgeGap) < 0.01) return;
        _edgeGap = gap;
        if (_layW > 1) ApplyShape(Math.Max(1, _w.Value), Math.Max(1, _h.Value));
    }

    /// <summary>Distância da ilha até o topo do monitor em que ela está, em DIPs desse monitor.</summary>
    double ReadGap(out Native.RECT rc)
    {
        if (!Native.GetWindowRect(_hwnd, out rc)) return _edgeGap;
        var mid = new System.Drawing.Point((rc.Left + rc.Right) / 2, rc.Top + (int)(Math.Max(1, _h.Value) * _bondDpi / 2));
        if (!_bondArea.Contains(mid))
        {
            _bondArea = System.Windows.Forms.Screen.FromPoint(mid).Bounds;
            _bondDpi = Native.ScaleFor(_bondArea) ?? VisualTreeHelper.GetDpi(this).DpiScaleX;
        }
        return Math.Max(0, (rc.Top - _bondArea.Top) / _bondDpi);
    }

    /// <summary>Meia largura do corpo desenhado (sem os ombros).</summary>
    double BondBody() => Math.Max(1, _w.Value) / 2 - HitRegion.Ear(Math.Max(1, _h.Value));

    void BeginBond()
    {
        _gluing = false;
        if (Floating || RenderOnly || !S.Animate || SystemMotion.Snap || _hwnd == IntPtr.Zero) return;
        try
        {
            _bondArea = default;
            double gap = ReadGap(out var rc);
            _bondLast = gap;
            if (!_bonding) _bond.Reset(gap);      // pegou a ilha no meio da volta: o pescoço continua de onde está
            _neck ??= new EdgeNeckWindow(_bond);
            _neck.Dress(NeckFill(), _outline.Stroke);
            _neck.Busy = true;
            _neck.Follow(_bondArea, _bondDpi, _hwnd, ((rc.Left + rc.Right) / 2.0 - _bondArea.Left) / _bondDpi, BondBody());
            _bonding = true;
            UpdateRegion();              // a região do notch contém todas as formas do gesto: uma troca só
            MotionHost.Attach(_bondSink ??= new BondSink(this));
        }
        catch (Exception e) { Log.Write(e); StopBond(); }
    }

    /// <summary>
    /// Cor do material no topo da ilha, em faixas: o vidro é um bitmap desfocado, e uma cor única deixaria emenda
    /// visível sobre papel de parede com degradê. Lido uma vez por gesto.
    /// </summary>
    Brush NeckFill()
    {
        const int stops = 8;
        int w = Math.Max(stops, (int)Math.Round(_layW)), h = 4;
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(_shell);
        var px = new byte[w * h * 4];
        rtb.CopyPixels(px, w * 4, 0);
        // Largura DESENHADA, não a de layout: pegar a ilha no meio do recolhimento lia o vazio dos lados.
        double drawn = Math.Clamp(_w.Value, 1, w), body = Math.Max(1, drawn - 2 * HitRegion.Ear(Math.Max(1, _h.Value))), left = (w - body) / 2;
        // Absoluto, em volta do centro da ilha: cada ponto do pescoço tem a cor do vidro logo abaixo dele.
        var g = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(-body / 2, 0), EndPoint = new Point(body / 2, 0) };
        for (int i = 0; i < stops; i++)
        {
            // Média da faixa, não um pixel: o grão do vidro faria cada parada sortear um tom.
            int from = Math.Clamp((int)(left + body * i / stops), 0, w - 1), to = Math.Clamp((int)(left + body * (i + 1) / stops), from + 1, w);
            int r = 0, gr = 0, b = 0, n = 0;
            for (int y = 1; y < h; y++)
                for (int x = from; x < to; x++)
                {
                    int at = (y * w + x) * 4;
                    if (px[at + 3] < 250) continue;      // borda do material: ainda não é a cor dele
                    b += px[at]; gr += px[at + 1]; r += px[at + 2]; n++;
                }
            if (n > 0) g.GradientStops.Add(new GradientStop(Color.FromRgb((byte)(r / n), (byte)(gr / n), (byte)(b / n)), (i + 0.5) / stops));
        }
        if (g.GradientStops.Count == 0) return K.Bg;
        g.Freeze();
        return g;
    }

    bool BondStep(double dt)
    {
        if (!_bonding) return false;
        if (_gluing)
        {
            _glue.Step(dt);
            int y = _bondArea.Top + (int)Math.Round(Math.Max(0, _glue.Value) * _bondDpi);
            Native.SetWindowPos(_hwnd, IntPtr.Zero, _glueX, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            // Gravar mexe em layout e em outras janelas: fora do passo do relógio.
            if (_glue.Settled) { Dispatcher.InvokeAsync(EndGlue); return false; }
        }
        double gap = ReadGap(out var rc);
        _bond.Step(gap, dt);
        SetEdgeGap(gap);
        double w = Math.Max(1, _w.Value), h = Math.Max(1, _h.Value), ear = HitRegion.Ear(h);
        double corner = Math.Max(0, -EdgeBond.Shoulder(gap, ear, HitRegion.NotchBottom(_r.Value, w, h, ear)));
        double cx = ((rc.Left + rc.Right) / 2.0 - _bondArea.Left) / _bondDpi;
        _neck?.Follow(_bondArea, _bondDpi, _hwnd, cx, BondBody());
        // A janela da ilha anda na hora e a do pescoço só no quadro seguinte: descendo, o desenho se adianta pelo
        // passo do último quadro (o excesso fica escondido embaixo da ilha).
        double lead = Math.Clamp(gap - _bondLast, 0, Tz.Bond.Under);
        _bondLast = gap;
        _neck?.Update(cx, gap + lead, BondBody(), corner);
        if (_moving || _gluing || !_bond.Settled) return true;
        StopBond();
        return false;
    }

    /// <summary>Soltou com o pescoço inteiro: a mola leva a ilha até a borda. Devolve false quando ela fica onde caiu.</summary>
    bool StartGlue()
    {
        if (!_bonding) return false;
        // Sem quadros (oculta, bloqueada) a mola não andaria: fica onde caiu.
        if (_closed || !IsVisible || MotionHost.Paused) { StopBond(); return false; }
        double gap = ReadGap(out var rc);
        _bond.Step(gap, 0);
        // Ponteiro já em outro monitor: a ilha vai para lá (ver SaveDraggedPosition), então não há borda a que voltar.
        bool same = _bondArea.Contains(System.Windows.Forms.Cursor.Position);
        if (!same) _bond.Cut();
        if (!same || !_bond.Pulls(gap)) return false;
        _glueX = rc.Left;
        _gluePlace = (S.Anchor, S.Monitor, S.CustomX, S.CustomY);
        _glue.Snap(gap);
        _glue.To(0, 0, Tz.Springs.BondPull);
        _gluing = true;
        MotionHost.Attach(_bondSink!);
        return true;
    }

    void EndGlue()
    {
        if (!_gluing) return;            // pegou a ilha de novo antes de ela chegar
        _gluing = false;
        Native.SetWindowPos(_hwnd, IntPtr.Zero, _glueX, _bondArea.Top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        StopBond();
        SaveDraggedPosition(glued: true);
    }

    void StopBond()
    {
        if (_bondSink != null) MotionHost.Detach(_bondSink);
        _bonding = false;
        if (_neck is { IsVisible: true } n) { n.Busy = false; n.Clear(_closed); }
        UpdateRegion();
    }

    /// <summary>Ilha escondida ou fechando, mesmo com o botão apertado: sem quadros nada terminaria, então acaba na hora.</summary>
    void FinishBond()
    {
        if (_gluing) EndGlue();
        else if (_bonding) StopBond();
    }

    /// <summary>Outra posição foi pedida no meio da volta: ela vale, e a volta não grava nada.</summary>
    void CancelGlue()
    {
        if (!_gluing) return;
        _gluing = false;
        StopBond();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel) FinishBond();     // antes de o HWND morrer: a posição da volta ainda precisa ser lida e gravada
    }

    internal bool NeckVisible => _neck is { IsVisible: true };

    /// <summary>
    /// Harness (--shot pasta --bond): o mesmo gesto do arraste com a posição ditada por <paramref name="path"/>
    /// (distância em DIPs), sem tocar no mouse do usuário. Devolve se a ilha foi puxada de volta ao soltar.
    /// </summary>
    internal async Task<bool> BondHarness(IEnumerable<double> path, Func<string, Task> snap)
    {
        Native.GetWindowRect(_hwnd, out var rc);
        _moving = true;
        BeginBond();
        foreach (double g in path)
        {
            Native.SetWindowPos(_hwnd, IntPtr.Zero, rc.Left, _bondArea.Top + (int)Math.Round(g * _bondDpi), 0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            await Task.Delay(30);
            await snap($"g{g:000}-{(_bond.Linked ? "preso" : "solto")}");
        }
        _moving = false;
        bool pulled = StartGlue();
        if (!pulled) SaveDraggedPosition(glued: true);
        for (int i = 0; i < 12; i++) { await snap($"fim{i:00}-{_edgeGap:000}"); await Task.Delay(16); }
        await Task.Delay(500);
        await snap($"repouso-{_edgeGap:000}-{(_bonding ? "ATIVO" : "parado")}");
        return pulled;
    }
}
