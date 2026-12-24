using System.Windows;

namespace TzOrbity;

/// <summary>
/// Mantém a ilha dentro da área de trabalho. A posição livre era salva como veio: arrastar a ilha para um
/// monitor que depois foi desconectado — ou uma coordenada fora da tela — deixava uma janela viva e invisível,
/// sem caminho de volta dentro do app quando a bandeja está oculta.
/// </summary>
public static class Placement
{
    /// <summary>
    /// Encaixa a caixa inteira na área. Se ela for maior que a área, encosta no canto superior esquerdo em vez
    /// de gerar limites invertidos (o mesmo cuidado de <see cref="HitRegion"/> com caixas degeneradas).
    /// </summary>
    public static Int32Rect Clamp(Int32Rect area, int x, int y, int w, int h)
    {
        if (w <= 0 || h <= 0) return new Int32Rect(x, y, Math.Max(0, w), Math.Max(0, h));
        if (area.Width <= 0 || area.Height <= 0) return new Int32Rect(x, y, w, h);
        int cx = Math.Clamp(x, area.X, Math.Max(area.X, area.X + area.Width - w));
        int cy = Math.Clamp(y, area.Y, Math.Max(area.Y, area.Y + area.Height - h));
        return new Int32Rect(cx, cy, w, h);
    }

    /// <summary>
    /// A posição salva ainda cai em algum monitor? Um ponto na borda direita/inferior já está fora (a área é
    /// meio aberta), o que é o certo para decidir se a ilha some.
    /// </summary>
    public static bool OnAnyScreen(IReadOnlyList<Int32Rect> screens, double x, double y)
        => screens.Any(s => s.Width > 0 && s.Height > 0
            && x >= s.X && x < s.X + s.Width && y >= s.Y && y < s.Y + s.Height);

    /// <summary>
    /// No Clássico o notch é colado na borda de cima por desenho. Uma fresta de poucos pixels entre a ilha e o topo
    /// da tela parece defeito, e ela aparece sozinha quando a posição livre é gravada "quase" encostada (o DPI de
    /// outro monitor muda o tamanho da ilha em pixels) ou quando o monitor foi remanejado. Devolve o quanto a ilha
    /// precisa subir para colar no topo, ou zero quando a distância é grande ou ela já está encostada/passou.
    /// </summary>
    public static int NotchTopSnap(int areaTop, int islandTop, int slack)
    {
        int gap = islandTop - areaTop;
        return slack > 0 && gap > 0 && gap <= slack ? -gap : 0;
    }

    // ---------------- Modo livre (Configurações → Dimensões) ----------------

    /// <summary>
    /// Faixa do modo livre. Fica aqui porque os campos das Configurações, o ajuste por monitor e o tamanho de
    /// medição do `--bench` precisam do mesmo limite — três cópias divergem na primeira mudança.
    /// </summary>
    public const double ManualMinWidth = 460, ManualMinHeight = 240;
    public const double ManualMinCollapsedWidth = 90, ManualMinCollapsedHeight = 20;
    public const double ManualMaxWidth = 900, ManualMaxHeight = 520;
    public const double ManualMaxCollapsedWidth = 360, ManualMaxCollapsedHeight = 56;

    /// <summary>
    /// Maior tamanho que cabe na área de trabalho. A área chega em pixels físicos e os ajustes estão em DIPs:
    /// sem converter pelo DPI do monitor a conta erra em 125/150/200% (a ilha "cabia" e metade ficava fora).
    /// Nunca devolve menos que o mínimo do modo livre — num monitor pequeno demais, encolher abaixo disso
    /// quebraria o conteúdo em vez de resolver.
    /// </summary>
    public static (double w, double h) FitSize(double w, double h, Int32Rect area, double dpi, double minW, double minH)
    {
        if (dpi <= 0) dpi = 1;
        if (area.Width <= 0 || area.Height <= 0) return (w, h);          // área desconhecida: não mexe
        double maxW = Math.Max(minW, area.Width / dpi);
        double maxH = Math.Max(minH, area.Height / dpi);
        return (Math.Clamp(w, minW, maxW), Math.Clamp(h, minH, maxH));
    }

    /// <summary>
    /// Ajusta expandida e recolhida ao que cabe na área quando o modo livre está ligado. Devolve true quando
    /// algum valor mudou — quem chama então salva e reposiciona. O proporcional não passa por aqui: as
    /// porcentagens 86–118% são a garantia de encaixe dele.
    /// </summary>
    public static bool FitManualSizes(AppSettings s, Int32Rect area, double dpi)
    {
        if (!s.ManualSize) return false;
        var (ew, eh) = FitSize(s.ExpandedWidth, s.ExpandedHeight, area, dpi, ManualMinWidth, ManualMinHeight);
        var (cw, ch) = FitSize(s.CollapsedWidth, s.CollapsedHeight, area, dpi, ManualMinCollapsedWidth, ManualMinCollapsedHeight);
        bool changed = ew != s.ExpandedWidth || eh != s.ExpandedHeight || cw != s.CollapsedWidth || ch != s.CollapsedHeight;
        s.ExpandedWidth = ew; s.ExpandedHeight = eh; s.CollapsedWidth = cw; s.CollapsedHeight = ch;
        return changed;
    }
}
