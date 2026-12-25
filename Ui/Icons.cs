namespace TzOrbity;

/// <summary>Ícones de linha 24×24 (traço fino, pontas arredondadas) para combinar com o estilo das referências.</summary>
public sealed class IconHost : Viewbox
{
    readonly System.Windows.Shapes.Path _p;
    // Geometrias da mesma chave são imutáveis quando congeladas: compartilhar evita um Geometry.Parse
    // (e um objeto nativo) por ícone em cada página construída.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Geometry> GeoCache = new();

    static Geometry GeometryFor(string data)
    {
        if (GeoCache.TryGetValue(data, out var cached)) return cached;
        Geometry g;
        try { g = Geometry.Parse(data); }
        catch { g = new EllipseGeometry(new Point(12, 12), 7, 7); }     // nunca derruba a interface por causa de um ícone
        g.Freeze();
        GeoCache[data] = g;
        return g;
    }

    public IconHost(string data, double size, Brush stroke, double thickness)
    {
        _p = new System.Windows.Shapes.Path
        {
            Data = GeometryFor(data), Stroke = stroke, StrokeThickness = thickness, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
        };
        var c = new Canvas { Width = 24, Height = 24 };
        c.Children.Add(_p);
        Child = c; Width = Height = size; IsHitTestVisible = false; Stretch = Stretch.Uniform;
    }
    public Brush Stroke { get => _p.Stroke; set => _p.Stroke = value; }

    /// <summary>Caixa da TINTA do desenho dentro da própria caixa do ícone (o Viewbox escala o Canvas 24×24
    /// com o mesmo fator nos dois eixos, então a tinta não começa no canto). Serve para centralizar pelo desenho.
    /// </summary>
    public Rect InkBox()
    {
        var b = _p.Data.Bounds;
        double t = _p.StrokeThickness;
        double s = Math.Min(Width, Height) / 24.0;
        double ox = (Width - 24 * s) / 2, oy = (Height - 24 * s) / 2;
        return new Rect(ox + (b.X - t / 2) * s, oy + (b.Y - t / 2) * s, (b.Width + t) * s, (b.Height + t) * s);
    }
}

public static class Ico
{
    static readonly Dictionary<string, string> D = new()
    {
        ["rain"] = "M4 14.9 A7 7 0 1 1 15.7 8 h1.8 a4.5 4.5 0 0 1 2.5 8.2 M16 14 v6 M8 14 v6 M12 16 v6",
        ["forest"] = "M17 14 l3 3.3 a1 1 0 0 1 -.7 1.7 H4.7 a1 1 0 0 1 -.7 -1.7 L7 14 h-.3 a1 1 0 0 1 -.7 -1.7 L9 9 h-.2 A1 1 0 0 1 8 7.3 L12 3 l4 4.3 a1 1 0 0 1 -.8 1.7 H15 l3 3.3 a1 1 0 0 1 -.7 1.7 H17 Z M12 22 v-3",
        ["cafe"] = "M10 2 v2 M14 2 v2 M6 2 v2 M16 8 a1 1 0 0 1 1 1 v8 a4 4 0 0 1 -4 4 H7 a4 4 0 0 1 -4 -4 V9 a1 1 0 0 1 1 -1 h14 a4 4 0 1 1 0 8 h-1",
        ["office"] = "M4 4 h16 a2 2 0 0 1 2 2 v12 a2 2 0 0 1 -2 2 H4 a2 2 0 0 1 -2 -2 V6 a2 2 0 0 1 2 -2 z M6 8 h.01 M10 8 h.01 M14 8 h.01 M18 8 h.01 M8 12 h.01 M12 12 h.01 M16 12 h.01 M7 16 h10",
        ["lofi"] = "M3 14 h3 a2 2 0 0 1 2 2 v3 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 v-7 a9 9 0 0 1 18 0 v7 a2 2 0 0 1 -2 2 h-1 a2 2 0 0 1 -2 -2 v-3 a2 2 0 0 1 2 -2 h3",
        ["fire"] = "M8.5 14.5 A2.5 2.5 0 0 0 11 12 c0 -1.38 -.5 -2 -1 -3 -1.072 -2.143 -.224 -4.054 2 -6 .5 2.5 2 4.9 4 6.5 2 1.6 3 3.5 3 5.5 a7 7 0 1 1 -14 0 c0 -1.153 .433 -2.294 1 -3 a2.5 2.5 0 0 0 2.5 2.5 z",
        ["stream"] = "M7 16.3 c2.2 0 4 -1.83 4 -4.05 0 -1.16 -.57 -2.26 -1.71 -3.19 S7.29 6.75 7 5.3 c-.29 1.45 -1.14 2.84 -2.29 3.76 S3 11.1 3 12.25 c0 2.22 1.8 4.05 4 4.05 z M12.56 6.6 A10.97 10.97 0 0 0 14 3.02 c.5 2.5 2 4.9 4 6.5 s3 3.5 3 5.5 a6.98 6.98 0 0 1 -11.91 4.97",
        ["waves"] = "M2 6 c.6 .5 1.2 1 2.5 1 C7 7 7 5 9.5 5 c2.6 0 2.4 2 5 2 2.5 0 2.5 -2 5 -2 1.3 0 1.9 .5 2.5 1 M2 12 c.6 .5 1.2 1 2.5 1 2.5 0 2.5 -2 5 -2 2.6 0 2.4 2 5 2 2.5 0 2.5 -2 5 -2 1.3 0 1.9 .5 2.5 1 M2 18 c.6 .5 1.2 1 2.5 1 2.5 0 2.5 -2 5 -2 2.6 0 2.4 2 5 2 2.5 0 2.5 -2 5 -2 1.3 0 1.9 .5 2.5 1",
        // ---- seções da barra
        ["home"] = "M15 21 v-8 a1 1 0 0 0 -1 -1 h-4 a1 1 0 0 0 -1 1 v8 M3 10 a2 2 0 0 1 .709 -1.528 l7 -5.999 a2 2 0 0 1 2.582 0 l7 5.999 A2 2 0 0 1 21 10 v9 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 z",
        ["sparkle"] = "M11 4 C11.7 9 15 12.3 20 13 C15 13.7 11.7 17 11 22 C10.3 17 7 13.7 2 13 C7 12.3 10.3 9 11 4 Z M19.5 2 v4 M17.5 4 h4",
        ["timer"] = "M10 2 h4 M12 14 l3 -3 M12 22 a8 8 0 1 0 0 -16 a8 8 0 0 0 0 16 z",
        ["hourglass"] = "M5 22 h14 M5 2 h14 M17 22 v-4.172 a2 2 0 0 0 -.586 -1.414 L12 12 l-4.414 4.414 A2 2 0 0 0 7 17.828 V22 M7 2 v4.172 a2 2 0 0 0 .586 1.414 L12 12 l4.414 -4.414 A2 2 0 0 0 17 6.172 V2",
        ["mail"] = "M22 7 l-8.991 5.727 a2 2 0 0 1 -2.009 0 L2 7 M4 4 h16 a2 2 0 0 1 2 2 v12 a2 2 0 0 1 -2 2 H4 a2 2 0 0 1 -2 -2 V6 a2 2 0 0 1 2 -2 z",
        ["pen"] = "M21.174 6.812 a1 1 0 0 0 -3.986 -3.987 L3.842 16.174 a2 2 0 0 0 -.5 .83 l-1.321 4.352 a.5 .5 0 0 0 .623 .622 l4.353 -1.32 a2 2 0 0 0 .83 -.497 z M15 5 l4 4",
        ["monitor"] = "M20 3 H4 a2 2 0 0 0 -2 2 v10 a2 2 0 0 0 2 2 h16 a2 2 0 0 0 2 -2 V5 a2 2 0 0 0 -2 -2 z M8 21 h8 M12 17 v4",
        ["cpu"] = "M9 2 v3 M15 2 v3 M9 19 v3 M15 19 v3 M2 9 h3 M2 15 h3 M19 9 h3 M19 15 h3 M7 5 h10 a2 2 0 0 1 2 2 v10 a2 2 0 0 1 -2 2 H7 a2 2 0 0 1 -2 -2 V7 a2 2 0 0 1 2 -2 z M9 9 h6 v6 H9 z",
        ["memory"] = "M3 6 h18 v7 H3 z M3 18 h18 M7 13 v5 M12 13 v5 M17 13 v5 M7 9 h.01 M11 9 h.01 M15 9 h.01",
        ["hard-drive"] = "M4 4 h16 a2 2 0 0 1 2 2 v12 a2 2 0 0 1 -2 2 H4 a2 2 0 0 1 -2 -2 V6 a2 2 0 0 1 2 -2 z M2 12 h20 M7 16 h.01 M11 16 h.01",
        ["shuffle"] = "M16 3 h5 v5 M4 20 L21 3 M21 16 v5 h-5 M15 15 l6 6 M4 4 l5 5",
        ["repeat"] = "M17 2 l4 4 -4 4 M3 11 V9 a4 4 0 0 1 4 -4 h14 M7 22 l-4 -4 4 -4 M21 13 v2 a4 4 0 0 1 -4 4 H3",
        ["folder"] = "M20 20 a2 2 0 0 0 2 -2 V8 a2 2 0 0 0 -2 -2 h-7.9 a2 2 0 0 1 -1.69 -.9 L9.6 3.9 A2 2 0 0 0 7.93 3 H4 a2 2 0 0 0 -2 2 v13 a2 2 0 0 0 2 2 z",
        ["camera"] = "M13.997 4 a2 2 0 0 1 1.76 1.05 l.486 .9 A2 2 0 0 0 18.003 7 H20 a2 2 0 0 1 2 2 v9 a2 2 0 0 1 -2 2 H4 a2 2 0 0 1 -2 -2 V9 a2 2 0 0 1 2 -2 h1.997 a2 2 0 0 0 1.759 -1.048 l.489 -.904 A2 2 0 0 1 10.004 4 z M12 17 a4 4 0 1 0 0 -8 a4 4 0 0 0 0 8 z",
        ["camera-off"] = "M2 2 L22 22 M7 7 H4 a2 2 0 0 0 -2 2 v9 a2 2 0 0 0 2 2 h16 M9.5 4 h5 L17 7 h3 a2 2 0 0 1 2 2 v7.5 M14.121 15.121 A3 3 0 1 1 9.88 10.88",
        ["flip"] = "M3 7 l5 5 l-5 5 z M21 7 l-5 5 l5 5 z M12 20 v2 M12 14 v2 M12 8 v2 M12 2 v2",
        ["orb"] = "M12 3 a9 9 0 1 0 0 18 a9 9 0 0 0 0 -18 z M7 9.6 l3.6 3.4 M17 9.6 l-3.6 3.4",
        ["mic"] = "M12 2 a3 3 0 0 0 -3 3 v7 a3 3 0 0 0 6 0 V5 a3 3 0 0 0 -3 -3 z M19 10 v2 a7 7 0 0 1 -14 0 v-2 M12 19 v3",
        ["gear"] = "M12.22 2 h-.44 a2 2 0 0 0 -2 2 v.18 a2 2 0 0 1 -1 1.73 l-.43 .25 a2 2 0 0 1 -2 0 l-.15 -.08 a2 2 0 0 0 -2.73 .73 l-.22 .38 a2 2 0 0 0 .73 2.73 l.15 .1 a2 2 0 0 1 1 1.72 v.51 a2 2 0 0 1 -1 1.74 l-.15 .09 a2 2 0 0 0 -.73 2.73 l.22 .38 a2 2 0 0 0 2.73 .73 l.15 -.08 a2 2 0 0 1 2 0 l.43 .25 a2 2 0 0 1 1 1.73 V20 a2 2 0 0 0 2 2 h.44 a2 2 0 0 0 2 -2 v-.18 a2 2 0 0 1 1 -1.73 l.43 -.25 a2 2 0 0 1 2 0 l.15 .08 a2 2 0 0 0 2.73 -.73 l.22 -.39 a2 2 0 0 0 -.73 -2.73 l-.15 -.08 a2 2 0 0 1 -1 -1.74 v-.5 a2 2 0 0 1 1 -1.74 l.15 -.09 a2 2 0 0 0 .73 -2.73 l-.22 -.38 a2 2 0 0 0 -2.73 -.73 l-.15 .08 a2 2 0 0 1 -2 0 l-.43 -.25 a2 2 0 0 1 -1 -1.73 V4 a2 2 0 0 0 -2 -2 z M12 9 a3 3 0 1 0 0 6 a3 3 0 0 0 0 -6 z",
        ["settings"] = "M4 6 h10 M18 6 h2 M4 12 h4 M12 12 h8 M4 18 h12 M20 18 h0 M16 4 v4 M10 10 v4 M18 16 v4",
        ["pulse"] = "M2 12 h3 l2.5 -6.5 l3.5 13 l3 -8.5 l2 2 h6",
        // ---- Sistema
        ["wifi"] = "M12 20 h.01 M2 8.82 a15 15 0 0 1 20 0 M5 12.859 a10 10 0 0 1 14 0 M8.5 16.429 a5 5 0 0 1 7 0",
        ["wifi-off"] = "M12 20 h.01 M8.5 16.429 a5 5 0 0 1 7 0 M5 12.859 a10 10 0 0 1 5.17 -2.69 M19 12.859 a10 10 0 0 0 -2.007 -1.523 M2 8.82 a15 15 0 0 1 4.177 -2.643 M22 8.82 a15 15 0 0 0 -11.288 -3.764 M2 2 l20 20",
        ["bluetooth"] = "M7 7 l10 10 l-5 5 V2 l5 5 L7 17",
        ["volume"] = "M11 5 L6 9 H2 v6 h4 l5 4 z M15.5 8.5 a5 5 0 0 1 0 7 M18.8 5.2 a9.5 9.5 0 0 1 0 13.6",
        ["volume-low"] = "M11 5 L6 9 H2 v6 h4 l5 4 z M15.5 8.5 a5 5 0 0 1 0 7",
        ["volume-off"] = "M11 5 L6 9 H2 v6 h4 l5 4 z M22 9 l-6 6 M16 9 l6 6",
        ["sliders"] = "M4 21 v-7 M4 10 V3 M12 21 v-9 M12 8 V3 M20 21 v-5 M20 12 V3 M1 14 h6 M9 8 h6 M17 16 h6",
        ["sun"] = "M12 8 a4 4 0 1 0 0 8 a4 4 0 0 0 0 -8 z M12 2 v2 M12 20 v2 M4.93 4.93 l1.41 1.41 M17.66 17.66 l1.41 1.41 M2 12 h2 M20 12 h2 M6.34 17.66 l-1.41 1.41 M19.07 4.93 l-1.41 1.41",
        ["search"] = "M11 19 a8 8 0 1 0 0 -16 a8 8 0 0 0 0 16 z M21 21 l-4.35 -4.35",
        ["lock"] = "M5 11 h14 a2 2 0 0 1 2 2 v7 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 v-7 a2 2 0 0 1 2 -2 z M7 11 V7 a5 5 0 0 1 10 0 v4",
        ["user"] = "M20 21 v-1.5 a4.5 4.5 0 0 0 -4.5 -4.5 h-7 A4.5 4.5 0 0 0 4 19.5 V21 M16 7.5 a4 4 0 1 1 -8 0 a4 4 0 0 1 8 0",
        ["refresh"] = "M21 12 a9 9 0 1 1 -9 -9 c2.52 0 4.93 1 6.74 2.74 L21 8 M21 3 v5 h-5",
        ["zap"] = "M13 2 L4 14 h7 l-1 8 l9 -12 h-7 z",
        ["headphones"] = "M3 14 h3 a2 2 0 0 1 2 2 v3 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 v-7 a9 9 0 0 1 18 0 v7 a2 2 0 0 1 -2 2 h-1 a2 2 0 0 1 -2 -2 v-3 a2 2 0 0 1 2 -2 h3",
        // ---- Dispositivos Bluetooth
        ["earbuds"] = "M6 4 a3.5 3.5 0 0 1 3.5 3.5 v2 a3.5 3.5 0 0 1 -2 3.16 V19 a1.5 1.5 0 0 1 -3 0 V7.5 A3.5 3.5 0 0 1 6 4 z M18 4 a3.5 3.5 0 0 0 -3.5 3.5 v2 a3.5 3.5 0 0 0 2 3.16 V19 a1.5 1.5 0 0 0 3 0 V7.5 A3.5 3.5 0 0 0 18 4 z",
        ["speaker"] = "M7 2 h10 a2 2 0 0 1 2 2 v16 a2 2 0 0 1 -2 2 H7 a2 2 0 0 1 -2 -2 V4 a2 2 0 0 1 2 -2 z M12 18 a4 4 0 1 0 0 -8 a4 4 0 0 0 0 8 z M12 6 h.01",
        ["mouse"] = "M12 2 a6 6 0 0 1 6 6 v8 a6 6 0 0 1 -12 0 V8 a6 6 0 0 1 6 -6 z M12 6 v4",
        ["keyboard"] = "M4 5 h16 a2 2 0 0 1 2 2 v10 a2 2 0 0 1 -2 2 H4 a2 2 0 0 1 -2 -2 V7 a2 2 0 0 1 2 -2 z M6 9 h.01 M10 9 h.01 M14 9 h.01 M18 9 h.01 M6 13 h.01 M18 13 h.01 M10 13 h4 M7 16 h10",
        ["gamepad"] = "M6 11 h4 M8 9 v4 M15 12 h.01 M18 10 h.01 M17.32 5 H6.68 a4 4 0 0 0 -3.978 3.59 l-.7 6.3 A2.6 2.6 0 0 0 4.6 18 c.9 0 1.7 -.5 2.15 -1.3 L8 15 h8 l1.25 1.7 c.45 .8 1.25 1.3 2.15 1.3 a2.6 2.6 0 0 0 2.6 -3.11 l-.7 -6.3 A4 4 0 0 0 17.32 5 z",
        ["smartphone"] = "M7 2 h10 a2 2 0 0 1 2 2 v16 a2 2 0 0 1 -2 2 H7 a2 2 0 0 1 -2 -2 V4 a2 2 0 0 1 2 -2 z M12 18 h.01",
        ["watch"] = "M12 18 a6 6 0 1 0 0 -12 a6 6 0 0 0 0 12 z M12 10 v2 l1 1 M16.13 7.66 l-.81 -4.05 a2 2 0 0 0 -2 -1.61 h-2.68 a2 2 0 0 0 -2 1.61 l-.78 4.05 M7.88 16.36 l.8 4 a2 2 0 0 0 2 1.61 h2.72 a2 2 0 0 0 2 -1.61 l.81 -4.05",
        ["laptop"] = "M20 16 V7 a2 2 0 0 0 -2 -2 H6 a2 2 0 0 0 -2 2 v9 m16 0 H4 m16 0 l1.28 2.55 a1 1 0 0 1 -.9 1.45 H3.62 a1 1 0 0 1 -.9 -1.45 L4 16",
        ["pen-tool"] = "M15.707 21.293 a1 1 0 0 1 -1.414 0 l-1.586 -1.586 a1 1 0 0 1 0 -1.414 l5.586 -5.586 a1 1 0 0 1 1.414 0 l1.586 1.586 a1 1 0 0 1 0 1.414 z M18 13 l-1.375 -6.874 a1 1 0 0 0 -.746 -.776 L3.235 2.028 a1 1 0 0 0 -1.207 1.207 L5.35 15.879 a1 1 0 0 0 .776 .746 L13 18 M2.3 2.3 l7.286 7.286 M11 13 a2 2 0 1 0 0 -4 a2 2 0 0 0 0 4 z",
        ["contrast"] = "M12 22 a10 10 0 1 0 0 -20 a10 10 0 0 0 0 20 z M12 18 a6 6 0 0 0 0 -12 v12 z",
        ["clock"] = "M12 22 a10 10 0 1 0 0 -20 a10 10 0 0 0 0 20 z M12 6 v6 l4 2",
        ["globe"] = "M12 22 a10 10 0 1 0 0 -20 a10 10 0 0 0 0 20 z M2 12 h20 M12 2 a14.5 14.5 0 0 0 0 20 a14.5 14.5 0 0 0 0 -20",
        ["battery"] = "M4 7 h12 a2 2 0 0 1 2 2 v6 a2 2 0 0 1 -2 2 H4 a2 2 0 0 1 -2 -2 V9 a2 2 0 0 1 2 -2 z M22 11 v2",
        ["file-text"] = "M15 2 H6 a2 2 0 0 0 -2 2 v16 a2 2 0 0 0 2 2 h12 a2 2 0 0 0 2 -2 V7 z M14 2 v4 a2 2 0 0 0 2 2 h4 M10 9 H8 M16 13 H8 M16 17 H8",
        ["cloud"] = "M17.5 19 H9 a7 7 0 1 1 6.71 -9 h1.79 a4.5 4.5 0 1 1 0 9 z",
        ["calendar"] = "M8 2 v4 M16 2 v4 M5 4 h14 a2 2 0 0 1 2 2 v14 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 V6 a2 2 0 0 1 2 -2 z M3 10 h18",
        ["music"] = "M9 18 V5 l12 -2 v13 M9 18 a3 3 0 1 1 -6 0 a3 3 0 0 1 6 0 z M21 16 a3 3 0 1 1 -6 0 a3 3 0 0 1 6 0 z",
        ["video"] = "M4 5 h16 a2 2 0 0 1 2 2 v10 a2 2 0 0 1 -2 2 H4 a2 2 0 0 1 -2 -2 V7 a2 2 0 0 1 2 -2 z M10 9 l5 3 l-5 3 z",
        ["chevron-left"] = "M15 6 l-6 6 l6 6",
        ["chevron-right"] = "M9 6 l6 6 l-6 6",
        ["chevron-up"] = "M6 15 l6 -6 l6 6",
        ["chevron-down"] = "M6 9 l6 6 l6 -6",
        ["grip"] = "M9 6 h.01 M9 12 h.01 M9 18 h.01 M15 6 h.01 M15 12 h.01 M15 18 h.01",
        // ---- v2.4
        ["clipboard"] = "M8 2 h8 a1 1 0 0 1 1 1 v2 a1 1 0 0 1 -1 1 H8 a1 1 0 0 1 -1 -1 V3 a1 1 0 0 1 1 -1 z M16 4 h2 a2 2 0 0 1 2 2 v14 a2 2 0 0 1 -2 2 H6 a2 2 0 0 1 -2 -2 V6 a2 2 0 0 1 2 -2 h2",
        ["pin"] = "M12 17 v5 M9 10.76 a2 2 0 0 1 -1.11 1.79 l-1.78 .9 A2 2 0 0 0 5 15.24 V16 a1 1 0 0 0 1 1 h12 a1 1 0 0 0 1 -1 v-.76 a2 2 0 0 0 -1.11 -1.79 l-1.78 -.9 A2 2 0 0 1 15 10.76 V7 a1 1 0 0 1 1 -1 a2 2 0 0 0 0 -4 H8 a2 2 0 0 0 0 4 a1 1 0 0 1 1 1 z",
        ["x"] = "M18 6 L6 18 M6 6 l12 12",
        ["download"] = "M21 15 v4 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 v-4 M7 10 l5 5 5 -5 M12 15 V3",
        ["check"] = "M20 6 L9 17 l-5 -5",
        ["bulb"] = "M15 14 c.2 -1 .7 -1.7 1.5 -2.5 1 -.9 1.5 -2.2 1.5 -3.5 A6 6 0 0 0 6 8 c0 1 .2 2.2 1.5 3.5 .8 .8 1.3 1.5 1.5 2.5 M9 18 h6 M10 22 h4",
        ["lyrics"] = "M4 6 h16 M4 12 h10 M4 18 h13",
        ["copy"] = "M10 8 h8 a2 2 0 0 1 2 2 v8 a2 2 0 0 1 -2 2 h-8 a2 2 0 0 1 -2 -2 v-8 a2 2 0 0 1 2 -2 z M4 16 c-1.1 0 -2 -.9 -2 -2 V4 c0 -1.1 .9 -2 2 -2 h10 c1.1 0 2 .9 2 2",
        ["image"] = "M5 3 h14 a2 2 0 0 1 2 2 v14 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 V5 a2 2 0 0 1 2 -2 z M9 8.5 a1.5 1.5 0 1 1 -3 0 a1.5 1.5 0 0 1 3 0 z M21 15 l-3.086 -3.086 a2 2 0 0 0 -2.828 0 L6 21",
        ["trash"] = "M3 6 h18 M19 6 v14 a2 2 0 0 1 -2 2 H7 a2 2 0 0 1 -2 -2 V6 M8 6 V4 a2 2 0 0 1 2 -2 h4 a2 2 0 0 1 2 2 v2 M10 11 v6 M14 11 v6",
        ["file"] = "M15 2 H6 a2 2 0 0 0 -2 2 v16 a2 2 0 0 0 2 2 h12 a2 2 0 0 0 2 -2 V7 z M14 2 v4 a2 2 0 0 0 2 2 h4",
        ["play"] = "M6 3 L20 12 L6 21 z",
        ["pause"] = "M6 4 h4 v16 H6 z M14 4 h4 v16 h-4 z",
        ["skip-forward"] = "M5 4 L15 12 L5 20 z M19 5 v14",
        ["skip-back"] = "M19 20 L9 12 L19 4 z M5 19 V5",
        ["move"] = "M5 9 l-3 3 3 3 M9 5 l3 -3 3 3 M15 19 l-3 3 -3 -3 M19 9 l3 3 -3 3 M2 12 h20 M12 2 v20",
        ["code"] = "M16 18 l6 -6 -6 -6 M8 6 l-6 6 6 6",
        ["list"] = "M9 6 h12 M9 12 h12 M9 18 h12 M4 6 h.01 M4 12 h.01 M4 18 h.01",
        ["list-ordered"] = "M10 6 h11 M10 12 h11 M10 18 h11 M4 4 h1 v5 M3.5 9 h3 M6.5 20 H3.5 c0 -1.2 3 -2.2 3 -3.6 a1.5 1.5 0 0 0 -3 -.4",
        ["maximize"] = "M15 3 h6 v6 M9 21 H3 v-6 M21 3 l-7 7 M3 21 l7 -7",
        ["minimize"] = "M4 14 h6 v6 M20 10 h-6 V4 M14 10 l7 -7 M3 21 l7 -7",
        ["flag"] = "M4 15 s1 -1 4 -1 5 2 8 2 4 -1 4 -1 V3 s-1 1 -4 1 -5 -2 -8 -2 -4 1 -4 1 z M4 22 v-7",
        ["info"] = "M12 22 a10 10 0 1 0 0 -20 a10 10 0 0 0 0 20 z M12 16 v-4 M12 8 h.01",
        ["plus"] = "M12 5 v14 M5 12 h14",
        ["chat"] = "M7.9 20 a9 9 0 1 0 -3.9 -3.9 L2 22 z",
        ["send"] = "M22 2 L11 13 M22 2 l-7 20 -4 -9 -9 -4 z",
        ["minus"] = "M5 12 h14",
        ["check-circle"] = "M12 22 a10 10 0 1 0 0 -20 a10 10 0 0 0 0 20 z M8 12.5 l2.7 2.7 L16 9.5",
        ["bell"] = "M6 8 a6 6 0 0 1 12 0 c0 7 3 9 3 9 H3 s3 -2 3 -9 M10.3 21 a1.94 1.94 0 0 0 3.4 0",
        ["drop"] = "M12 22 a7 7 0 0 0 7 -7 c0 -2 -1 -3.9 -3 -5.5 s-3.5 -3.5 -4 -7.5 c-.5 4 -2 5.9 -4 7.5 S5 13 5 15 a7 7 0 0 0 7 7 z",
        // ---- Clima (traço único, no lugar dos emojis coloridos)
        ["partly"] = "M12 2 v2 M5.2 5.2 l1.4 1.4 M2 12 h2 M19 5.2 l-1.4 1.4 M17.5 19 H9 a7 7 0 1 1 6.71 -9 h1.79 a4.5 4.5 0 1 1 0 9 z",
        ["fog"] = "M4 14.9 A7 7 0 1 1 15.7 8 h1.8 a4.5 4.5 0 0 1 2.5 8.2 M16 17 H7 M17 21 H9",
        ["drizzle"] = "M20 16.6 A5 5 0 0 0 18 7 h-1.26 A8 8 0 1 0 4 15.25 M8 14 v.01 M12 15 v.01 M16 16 v.01",
        ["snow"] = "M4 14.9 A7 7 0 1 1 15.7 8 h1.8 a4.5 4.5 0 0 1 2.5 8.2 M8 15 h.01 M8 19 h.01 M12 17 h.01 M12 21 h.01 M16 15 h.01 M16 19 h.01",
        ["storm"] = "M6 16.3 A7 7 0 1 1 15.7 8 h1.8 a4.5 4.5 0 0 1 2.5 8.2 M13 12 l-3 5 h4 l-3 5",
        // ---- Plataformas de vídeo (ícone de fallback quando a página não entrega uma miniatura)
        ["netflix"] = "M6 3 v18 M18 3 v18 M6 3 l12 18",
        ["primevideo"] = "M4 8 a11 10 0 0 0 16 0 M9 4 l6 4 l-6 4 z",
        ["crunchyroll"] = "M12 3 a9 9 0 1 0 0 18 a9 9 0 0 0 0 -18 z M10 8 l6 4 l-6 4 z",
        ["disneyplus"] = "M12 3 a8 8 0 1 0 0 16 a8 8 0 0 0 0 -16 z M12 8 v6 M9 11 h6",
        ["max"] = "M4 18 V6 l8 7 l8 -7 v12",
        ["globoplay"] = "M12 3 a9 9 0 1 0 0 18 a9 9 0 0 0 0 -18 z M10 8 l6 4 l-6 4 z",
        ["twitch"] = "M4 3 h16 v11 l-4 4 h-4 l-3 3 v-3 H4 z M10 8 v4 M15 8 v4",
        ["paramountplus"] = "M3 18 l6 -10 l3 5 l2 -3 l7 8 z M12 4 v2",
        ["plutotv"] = "M12 3 a9 9 0 1 0 0 18 a9 9 0 0 0 0 -18 z M9 9 v6 M15 9 v6",
        ["viki"] = "M4 5 l8 14 l8 -14",
        ["starplus"] = "M12 3 l2.7 5.7 6.3 .8 -4.6 4.3 1.2 6.2 -5.6 -3.1 -5.6 3.1 1.2 -6.2 -4.6 -4.3 6.3 -.8 z",
        ["discoveryplus"] = "M12 3 a9 9 0 1 0 0 18 a9 9 0 0 0 0 -18 z M8 12 h8 M12 8 v8",
    };

    // Módulo da ilha -> ícone da mesma família usada na barra lateral. Fica aqui para a ilha e as Configurações
    // (que agora mostram o ícone ao lado do nome) desenharem exatamente o mesmo símbolo.
    static readonly Dictionary<string, string> ModuleIcons = new()
    {
        ["home"] = "home", ["media"] = "music", ["focus"] = "timer", ["ambience"] = "waves",
        ["inbox"] = "mail", ["productivity"] = "pen", ["system"] = "monitor", ["files"] = "folder",
        ["clipboard"] = "clipboard", ["mixer"] = "sliders", ["mirror"] = "camera", ["orb"] = "orb"
    };

    // Origem da notificação -> ícone do banner. O que não estiver aqui (mensagens, Não perturbar, apps do sistema) usa o sino.
    static readonly Dictionary<string, string> NotificationIcons = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Timer"] = "timer", ["Foco"] = "hourglass", ["Tarefas"] = "pen",
        ["Água"] = "drop", ["Downloads"] = "download", ["Capturas"] = "image", ["Bateria"] = "battery",
        ["Atualização"] = "download", ["Novidades"] = "sparkle", ["Boas-vindas"] = "sparkle", ["Atalhos"] = "zap", ["Área de transferência"] = "clipboard",
        ["Captura rápida"] = "pen", ["Agenda"] = "calendar", ["TzOrbity"] = "info", ["Orb"] = "orb"
    };

    public static string Path(string id) => D.TryGetValue(id, out var d) ? d : D["music"];

    /// <summary>Ícone do banner de notificação pela origem (<c>InboxItem.Source</c>).</summary>
    public static string Notification(string source) => NotificationIcons.GetValueOrDefault(source, "bell");

    internal static bool Has(string id) => D.ContainsKey(id);
    public static IconHost Make(string id, double size = 16, Brush? stroke = null, double thickness = 1.7)
        => new(D.TryGetValue(id, out var d) ? d : D["music"], size, stroke ?? K.Fg, thickness);

    /// <summary>Ícone de um módulo da ilha ("ai" usa a faísca da marca e é tratado por quem chama).</summary>
    public static IconHost Module(string id, double size = 16, Brush? stroke = null, double thickness = 1.7)
        => Make(ModuleIcons.TryGetValue(id, out var n) ? n : id, size, stroke, thickness);

    /// <summary>Id do ícone de fallback de uma plataforma de vídeo (vazio para None).</summary>
    public static string PlatformIcon(VideoPlatform p) => p switch
    {
        VideoPlatform.YouTube => "video",
        VideoPlatform.Netflix => "netflix",
        VideoPlatform.PrimeVideo => "primevideo",
        VideoPlatform.Crunchyroll => "crunchyroll",
        VideoPlatform.DisneyPlus => "disneyplus",
        VideoPlatform.Max => "max",
        VideoPlatform.Globoplay => "globoplay",
        VideoPlatform.Twitch => "twitch",
        VideoPlatform.AppleTv => "monitor",
        VideoPlatform.ParamountPlus => "paramountplus",
        VideoPlatform.PlutoTv => "plutotv",
        VideoPlatform.Viki => "viki",
        VideoPlatform.StarPlus => "starplus",
        VideoPlatform.DiscoveryPlus => "discoveryplus",
        VideoPlatform.Vimeo => "video",
        VideoPlatform.Dailymotion => "video",
        _ => ""
    };

    /// <summary>Nome visível (pt-BR) da plataforma para dica/descrição acessível.</summary>
    public static string PlatformName(VideoPlatform p) => p switch
    {
        VideoPlatform.YouTube => "YouTube",
        VideoPlatform.Netflix => "Netflix",
        VideoPlatform.PrimeVideo => "Prime Video",
        VideoPlatform.Crunchyroll => "Crunchyroll",
        VideoPlatform.DisneyPlus => "Disney+",
        VideoPlatform.Max => "Max",
        VideoPlatform.Globoplay => "Globoplay",
        VideoPlatform.Twitch => "Twitch",
        VideoPlatform.AppleTv => "Apple TV",
        VideoPlatform.ParamountPlus => "Paramount+",
        VideoPlatform.PlutoTv => "Pluto TV",
        VideoPlatform.Viki => "Viki",
        VideoPlatform.StarPlus => "Star+",
        VideoPlatform.DiscoveryPlus => "Discovery+",
        VideoPlatform.Vimeo => "Vimeo",
        VideoPlatform.Dailymotion => "Dailymotion",
        _ => ""
    };
}

/// <summary>
/// Ícone de bateria moderno: contorno fino arredondado, preenchimento proporcional à carga (verde carregando, laranja/vermelho
/// quando baixa) e um raio sobre o preenchimento quando está carregando. Desenhado em código, nítido em qualquer tamanho.
/// </summary>
public sealed class BatteryGlyph : FrameworkElement
{
    static readonly Geometry Bolt = Geometry.Parse("M13 2 L5.5 13 H11 L10 22 L18.5 10 H13 Z");
    int _pct = 100; bool _charging;

    public BatteryGlyph() { Width = 34; Height = 18; IsHitTestVisible = false; }

    public void Set(int percent, bool charging)
    {
        percent = Math.Clamp(percent, 0, 100);
        if (percent == _pct && charging == _charging) return;
        _pct = percent; _charging = charging; InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, nub = Math.Max(2.5, h * 0.16), bw = w - nub - 1, bh = h - 1;
        var edge = new Pen(K.Muted, Math.Max(1.2, h * 0.075)) { LineJoin = PenLineJoin.Round };
        double r = h * 0.3;
        dc.DrawRoundedRectangle(null, edge, new Rect(0.5, 0.5, bw, bh), r, r);
        dc.DrawRoundedRectangle(K.Muted, null, new Rect(bw + 1.5, h * 0.34, nub - 0.5, h * 0.32), nub / 2, nub / 2);

        Brush fill = _charging ? K.Green : _pct <= 15 ? K.Red : _pct <= 30 ? K.Orange : K.White;
        double pad = h * 0.16, iw = (bw - pad * 2) * Math.Max(0.04, _pct / 100.0), ih = bh - pad * 2;
        dc.DrawRoundedRectangle(fill, null, new Rect(0.5 + pad, 0.5 + pad, iw, ih), Math.Max(1.5, r - pad * 0.8), Math.Max(1.5, r - pad * 0.8));

        if (_charging)
        {
            double s = h * 0.7 / 24;
            dc.PushTransform(new TranslateTransform(bw / 2 + 0.5 - 12 * s, h / 2 - 12 * s));
            dc.PushTransform(new ScaleTransform(s, s));
            dc.DrawGeometry(K.Ink, new Pen(Brushes.Transparent, 0), Bolt);
            dc.Pop(); dc.Pop();
        }
    }
}
