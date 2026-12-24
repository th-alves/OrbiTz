using System.Text;

namespace TzOrbity;

/// <summary>
/// Relato único de diagnóstico (<c>TzOrbity.exe --doctor</c>): DPI e monitores, região da janela, afinidade de
/// captura, sessão SMTC, câmeras, saúde dos serviços e quem está pedindo quadros. Reúne, num comando, o que antes
/// exigia log TZFRAME, script de captura e bench.txt — o texto padrão para todo relato de bug.
/// </summary>
public static class Doctor
{
    public static async Task<string> ReportAsync(IslandWindow? win)
    {
        var b = new StringBuilder();
        b.AppendLine($"TzOrbity {UpdateService.CurrentText} · doctor · {DateTime.Now:s}");
        b.AppendLine();

        // Monitores e DPI
        b.AppendLine("## Monitores");
        try
        {
            var screens = System.Windows.Forms.Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                var r = screens[i].Bounds;
                double dpi = Native.ScaleFor(r) ?? 1;
                b.AppendLine($"- {i + 1}/{screens.Length} {r.Width}×{r.Height} em ({r.X},{r.Y}) · DPI {dpi * 100:0}%{(screens[i].Primary ? " · principal" : "")}");
            }
            b.AppendLine($"- ajuste: monitor {Settings.Current.Monitor + 1} · {Settings.Current.Anchor} · janela em {win?.Left:0},{win?.Top:0} {win?.Width:0}×{win?.Height:0} DIP");
        }
        catch (Exception e) { b.AppendLine("- erro: " + e.Message); }
        b.AppendLine();

        // Janela
        b.AppendLine("## Janela");
        b.AppendLine("- " + (win?.Describe() ?? "sem ilha"));
        if (win != null)
        {
            b.AppendLine("- saúde: " + win.Health().Text);
            b.AppendLine("- afinidade de captura: " + win.CaptureAffinity());
        }
        b.AppendLine();

        // Mídia (SMTC)
        b.AppendLine("## Mídia (SMTC)");
        var m = Svc.Media;
        b.AppendLine($"- sessão: {(m.HasSession ? "sim" : "não")} · app: {(m.App.Length > 0 ? m.App : "—")}");
        b.AppendLine($"- título: {(m.Title.Length > 0 ? m.Title : "—")} · artista: {(m.Artist.Length > 0 ? m.Artist : "—")}");
        b.AppendLine($"- capa: {(m.Cover is { PixelHeight: > 0 } c ? $"{c.PixelWidth}×{c.PixelHeight} ({c.PixelWidth / (double)c.PixelHeight:0.###}:1)" : "sem capa")} · tocando: {(m.Playing ? "sim" : "não")}");
        b.AppendLine();

        // Câmeras
        b.AppendLine("## Câmeras");
        try
        {
            var cams = await Svc.Camera.ListAsync();
            if (cams.Count == 0) b.AppendLine("- nenhum dispositivo encontrado");
            foreach (var (_, name) in cams) b.AppendLine("- " + name);
            b.AppendLine($"- estado: {(Svc.Camera.IsOn ? "ligada" : "desligada")} · formato: {(Svc.Camera.Format is { } f ? f.Label : "automático")}");
            if (Svc.Camera.Formats.Count > 0)
                b.AppendLine("- formatos: " + string.Join(", ", Svc.Camera.Formats.Take(12).Select(f => f.Label)));
        }
        catch (Exception e) { b.AppendLine("- erro: " + e.Message); }
        b.AppendLine();

        // Serviços
        b.AppendLine("## Serviços");
        foreach (var w in Health.All) b.AppendLine("- " + w.Summary(DateTime.Now));
        b.AppendLine();

        // Quadros e custo
        b.AppendLine("## Quadros");
        b.AppendLine($"- consumidores: {MotionHost.SinksCount} · {MotionHost.Active}");
        b.AppendLine($"- {Perf.Line()} · aloca {Perf.AllocMbPerSec:0.00} MB/s · pico {Perf.PeakRamMb:0} MB · {Perf.GdiHandles} GDI / {Perf.UserHandles} USER");
        b.AppendLine($"- erros agrupados: {Diagnostics.Errors}");
        var top = Diagnostics.Top(5);
        if (top.Count > 0)
        {
            b.AppendLine();
            b.AppendLine("## Últimos erros");
            foreach (var g in top) b.AppendLine($"- {g.Count}× {g.Signature}");
        }
        return b.ToString();
    }
}
