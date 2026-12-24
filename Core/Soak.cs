namespace TzOrbity;

/// <summary>
/// Régua do <c>--soak</c> (estabilidade): compara a amostra depois do aquecimento com a do fim das rodadas.
/// Handles GDI/USER, heap gerenciado e erros precisam ficar estáveis — um vazamento por rodada aparece como
/// crescimento contínuo. Pura para ser testada sem abrir janela.
/// </summary>
public static class Soak
{
    /// <summary>GDI/USER, heap gerenciado depois do GC (MB) e erros acumulados na sessão.</summary>
    public readonly record struct Sample(int Gdi, int User, double HeapMb, long Errors);

    /// <summary>Folga de handles: a primeira volta reserva alguns a mais; vazamento de verdade cresce por rodada.</summary>
    public const int MaxHandleGrowth = 8;
    /// <summary>Folga do heap gerenciado depois do GC (MB): cache e textos de layout não são vazamento.</summary>
    public const double MaxHeapGrowthMb = 8;

    /// <summary>Parecer legível: passou quando handles, heap e erros ficam dentro da folga.</summary>
    public static (bool Ok, string Text) Compare(Sample baseline, Sample end)
    {
        int gdi = end.Gdi - baseline.Gdi, user = end.User - baseline.User;
        double heap = end.HeapMb - baseline.HeapMb;
        long errors = end.Errors - baseline.Errors;
        var bad = new List<string>();
        if (baseline.Errors > 0) bad.Add($"{baseline.Errors} erro(s) no aquecimento");
        if (baseline.Gdi <= 0 || baseline.User <= 0 || end.Gdi <= 0 || end.User <= 0)
            bad.Add("amostra de recursos gráficos inválida");
        if (gdi > MaxHandleGrowth) bad.Add($"GDI +{gdi}");
        if (user > MaxHandleGrowth) bad.Add($"USER +{user}");
        if (heap > MaxHeapGrowthMb) bad.Add($"heap +{heap:0.0} MB");
        if (errors > 0) bad.Add($"{errors} erro(s)");
        string text = $"GDI {gdi:+0;-0;0} · USER {user:+0;-0;0} · heap {heap:+0.0;-0.0;0.0} MB · erros +{errors}";
        bool ok = bad.Count == 0;
        return (ok, ok ? text : text + " — FALHOU: " + string.Join("; ", bad));
    }
}
