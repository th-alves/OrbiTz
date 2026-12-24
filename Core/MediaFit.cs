namespace TzOrbity;

/// <summary>
/// Geometria pura das duas telas que dependem da proporção de um bitmap (capa de mídia e moldura do espelho).
/// Fica fora das páginas para ser medida no CI sem abrir janela: eram exatamente os casos que só foram vistos
/// "no estado vazio" — capa 16:9, capa retrato/ultrawide e quadro de câmera 4:3.
/// </summary>
public static class MediaFit
{
    /// <summary>
    /// Altura da caixa da capa numa coluna de <paramref name="column"/> px. A arte de vídeo (16:9) encolhe a
    /// altura para preencher sem corte; retrato e ultrawide batem no piso/teto e ainda cortam — é para isso que
    /// existe o modo "caber inteira" (<see cref="AppSettings.CoverContain"/>).
    /// </summary>
    public static double CoverHeight(double column, double artW, double artH, double min, double max)
    {
        if (artW <= 0 || artH <= 0) return max;
        double ar = artW / artH;
        return Math.Round(Math.Clamp(column / ar, Math.Min(min, max), Math.Max(min, max)));
    }

    /// <summary>Maior retângulo com a proporção <paramref name="ar"/> que cabe em <paramref name="stageW"/>×<paramref name="stageH"/>.</summary>
    public static (double w, double h) FrameIn(double stageW, double stageH, double ar)
    {
        if (stageW <= 0 || stageH <= 0 || ar <= 0 || double.IsNaN(ar) || double.IsInfinity(ar))
            return (Math.Max(0, stageW), Math.Max(0, stageH));
        double w = stageW, h = stageH;
        if (w / h > ar) w = h * ar; else h = w / ar;
        return (w, h);
    }

    /// <summary>Proporção de um quadro; 16:9 quando o tamanho ainda não é conhecido.</summary>
    public static double Aspect(int width, int height) => width > 0 && height > 0 ? width / (double)height : 16.0 / 9;
}
