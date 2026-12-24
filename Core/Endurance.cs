namespace TzOrbity;

/// <summary>
/// Régua da corrida longa (<c>--endurance</c>, Fase 11.1): amostra o app offscreen por horas e compara o fim
/// com a linha de base depois do aquecimento. Reaproveita as folgas do <c>--soak</c> para handles, heap e
/// erros; soma RAM privada e threads, e reprova quadros ou consumidores do motor de animação em repouso.
/// Pura para ser testada sem abrir janela.
/// </summary>
public static class Endurance
{
    /// <summary>Uma amostra do processo alvo (segundos desde a abertura, CPU %, RAM privada, heap, handles, threads, quadros e erros).</summary>
    public readonly record struct Sample(long Seconds, double Cpu, double RamMb, double HeapMb,
        int Gdi, int User, int Threads, long Frames, int Sinks, bool Idle, long Errors, string Active);

    /// <summary>Folga da RAM privada (MB) no fim de horas: caches nativos e páginas visitadas não são vazamento.</summary>
    public const double MaxRamGrowthMb = 24;
    /// <summary>Folga de threads: uma thread a mais por serviço novo é normal; vazamento cresce por hora.</summary>
    public const int MaxThreadGrowth = 8;
    /// <summary>CPU média máxima em repouso (%): acima disso algo está desenhando ou sondando sem uso.</summary>
    public const double IdleCpuLimit = 0.5;

    /// <summary>Compara a linha de base (depois do aquecimento) com a última amostra.</summary>
    public static (bool Ok, string Text) Compare(Sample baseline, Sample end)
    {
        int gdi = end.Gdi - baseline.Gdi, user = end.User - baseline.User, threads = end.Threads - baseline.Threads;
        double heap = end.HeapMb - baseline.HeapMb, ram = end.RamMb - baseline.RamMb;
        long errors = end.Errors - baseline.Errors;
        var bad = new List<string>();
        if (baseline.Errors > 0) bad.Add($"{baseline.Errors} erro(s) no aquecimento");
        if (baseline.Gdi <= 0 || baseline.User <= 0 || end.Gdi <= 0 || end.User <= 0)
            bad.Add("amostra de recursos gráficos inválida");
        if (gdi > Soak.MaxHandleGrowth) bad.Add($"GDI +{gdi}");
        if (user > Soak.MaxHandleGrowth) bad.Add($"USER +{user}");
        if (heap > Soak.MaxHeapGrowthMb) bad.Add($"heap +{heap:0.0} MB");
        if (ram > MaxRamGrowthMb) bad.Add($"RAM +{ram:0.0} MB");
        if (threads > MaxThreadGrowth) bad.Add($"threads +{threads}");
        if (errors > 0) bad.Add($"{errors} erro(s)");
        string text = $"GDI {gdi:+0;-0;0} · USER {user:+0;-0;0} · heap {heap:+0.0;-0.0;0.0} MB · RAM {ram:+0.0;-0.0;0.0} MB · threads {threads:+0;-0;0} · erros +{errors}";
        bool ok = bad.Count == 0;
        return (ok, ok ? text : text + " — FALHOU: " + string.Join("; ", bad));
    }

    /// <summary>
    /// Resumo do repouso: nas amostras fora da atividade (recolhida e assentada) não pode haver quadro nem
    /// consumidor no motor de animação, e a CPU média precisa ficar abaixo do teto.
    /// </summary>
    public static (bool Ok, string Text) Idle(IReadOnlyList<Sample> samples)
    {
        var idle = samples.Where(s => s.Idle).ToList();
        if (idle.Count == 0) return (true, "repouso: sem amostras");
        long frames = idle.Sum(s => s.Frames);
        int moving = idle.Count(s => s.Frames > 0 || s.Sinks > 0);
        double cpuAvg = idle.Average(s => s.Cpu), cpuMax = idle.Max(s => s.Cpu);
        var names = idle.Where(s => s.Sinks > 0 && s.Active.Length > 0 && s.Active != "nenhum")
            .Select(s => s.Active).Distinct().OrderBy(n => n).ToList();
        var bad = new List<string>();
        if (moving > 0) bad.Add($"{moving} amostra(s) com quadro/consumidor");
        if (cpuAvg > IdleCpuLimit) bad.Add($"CPU média {cpuAvg:0.00}% > {IdleCpuLimit:0.0}%");
        string text = $"repouso: {idle.Count} amostras · quadros {frames} · consumidores {(names.Count == 0 ? "nenhum" : string.Join(", ", names))} · CPU média {cpuAvg:0.00}% pico {cpuMax:0.00}%";
        bool ok = bad.Count == 0;
        return (ok, ok ? text : text + " — FALHOU: " + string.Join("; ", bad));
    }
}
