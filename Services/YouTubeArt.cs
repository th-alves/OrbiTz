using System.Diagnostics;
using System.Net.Http;
using System.Windows.Automation;
using System.Windows.Media.Imaging;

namespace TzIsland;

/// <summary>
/// Miniatura do YouTube para sessões do Chrome. O Chrome manda o próprio logotipo quando o site não publica arte,
/// e o YouTube não publica: a URL da aba ativa (UI Automation) dá o id do vídeo e a arte vem de i.ytimg.com.
/// Só entra para janelas do Chrome; outros apps seguem com a arte do SMTC.
/// </summary>
public static class YouTubeArt
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(6) };
    static readonly TimeSpan ScanTimeout = TimeSpan.FromSeconds(2);

    public static bool IsChrome(string? appId) =>
        appId?.Contains("chrome", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Id de 11 caracteres de URLs do YouTube (watch, shorts, live, embed, youtu.be); null se não for.</summary>
    public static string? ParseVideoId(string? url)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var u)) return null;
        if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return null;
        var host = u.Host;   // o Uri já entrega o host em minúsculas
        string? id = null;
        if (host == "youtu.be") id = u.AbsolutePath.Trim('/');
        else if ((host == "youtube.com" || host.EndsWith(".youtube.com")) && host != "music.youtube.com")
        {
            var seg = u.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (seg.Length > 1 && seg[0].ToLowerInvariant() is "shorts" or "embed" or "live") id = seg[1];
            else
                foreach (var kv in u.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
                    if (kv.StartsWith("v=", StringComparison.Ordinal)) { id = kv[2..]; break; }
        }
        return id is { Length: 11 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') ? id : null;
    }

    /// <summary>
    /// Id do vídeo aberto na aba ativa de uma janela do Chrome cujo título bate com a sessão de mídia; null se
    /// não houver. Janela de outro vídeo não serve: trocaria a capa de outra mídia do Chrome.
    /// </summary>
    public static string? ActiveVideoId(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;
        try
        {
            var wins = AutomationElement.RootElement.FindAll(TreeScope.Children,
                new PropertyCondition(AutomationElement.ClassNameProperty, "Chrome_WidgetWin_1"));
            foreach (AutomationElement w in wins)
            {
                try
                {
                    if (!IsChromeProcess(w.Current.ProcessId)) continue;
                    if (w.Current.Name?.Contains(title, StringComparison.OrdinalIgnoreCase) != true) continue;
                    var box = w.FindFirst(TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.AutomationIdProperty, "addressEditBox"));
                    if (box?.GetCurrentPattern(ValuePattern.Pattern) is not ValuePattern vp) continue;
                    if (ParseVideoId(vp.Current.Value) is { } id) return id;
                }
                catch { }   // janela fechou no meio da leitura
            }
        }
        catch (Exception e) { Log.Write(e); }
        return null;
    }

    static bool IsChromeProcess(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return p.ProcessName.Equals("chrome", StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    /// <summary>Miniatura do vídeo em 16:9 (mqdefault). Último recurso: null mantém o que o SMTC trouxe.</summary>
    public static async Task<BitmapImage?> CoverAsync(string? title)
    {
        try
        {
            var id = await Task.Run(() => ActiveVideoId(title)).WaitAsync(ScanTimeout);
            if (id == null) return null;
            using var ms = new MemoryStream(await Http.GetByteArrayAsync($"https://i.ytimg.com/vi/{id}/mqdefault.jpg"));
            return MediaService.Decode(ms);
        }
        catch (TimeoutException) { return null; }   // Chrome ocupado: o logotipo do SMTC fica
        catch (Exception e) { Log.Write(e); return null; }
    }
}
