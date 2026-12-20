using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using System.Windows.Media.Imaging;

namespace TzIsland;

/// <summary>
/// Miniatura HD do YouTube para sessões de navegadores. O navegador costuma mandar o próprio logotipo ou uma
/// miniatura pequena quando o site não publica arte de alta resolução, e o YouTube não publica no SMTC: o id do
/// vídeo vem da barra de endereço (UI Automation), da sessão do navegador ou da busca pelo título, e a arte vem
/// de i.ytimg.com. Só entra para navegadores; outros apps seguem com a arte do SMTC.
/// </summary>
public static class YouTubeArt
{
    static readonly HttpClient Http = CreateHttp();
    static readonly TimeSpan ScanTimeout = TimeSpan.FromSeconds(2);
    static readonly string[] BrowserProcesses =
        { "chrome", "msedge", "opera", "brave", "vivaldi", "chromium", "firefox", "waterfox", "librewolf" };
    static readonly string[] BrowserTokens =
        { "chrome", "chromium", "msedge", "microsoftedge", "opera", "brave", "vivaldi", "firefox", "waterfox", "librewolf" };
    static readonly string[] AddressIds = { "addressEditBox", "urlbar-input", "omnibox-input" };
    static readonly Regex UrlRx = new(@"https?://[A-Za-z0-9\-._~:/?#\[\]@!$&'()*+,;=%]+", RegexOptions.Compiled);
    static readonly Regex ResultRx = new(
        "\"videoRenderer\":\\{\"videoId\":\"([A-Za-z0-9_-]{11})\".{0,2500}?\"title\":\\{\"runs\":\\[\\{\"text\":\"((?:[^\"\\\\]|\\\\.)+)\"",
        RegexOptions.Compiled | RegexOptions.Singleline);

    static HttpClient CreateHttp()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        c.DefaultRequestHeaders.AcceptLanguage.ParseAdd("pt-BR,pt;q=0.9,en;q=0.8");
        return c;
    }

    public static bool IsBrowser(string? appId) =>
        BrowserTokens.Any(t => appId?.Contains(t, StringComparison.OrdinalIgnoreCase) == true);

    /// <summary>Mantido para chamadas antigas: hoje vale para qualquer navegador conhecido.</summary>
    public static bool IsChrome(string? appId) => IsBrowser(appId);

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
    /// Id do vídeo aberto na aba ativa de uma janela de navegador cujo título bate com a sessão de mídia; null se
    /// não houver. Janela de outro vídeo não serve: trocaria a capa de outra mídia do navegador.
    /// </summary>
    public static string? ActiveVideoId(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;
        try
        {
            foreach (string cls in new[] { "Chrome_WidgetWin_1", "MozillaWindowClass" })
            {
                var wins = AutomationElement.RootElement.FindAll(TreeScope.Children,
                    new PropertyCondition(AutomationElement.ClassNameProperty, cls));
                foreach (AutomationElement w in wins)
                {
                    try
                    {
                        if (!IsBrowserProcess(w.Current.ProcessId)) continue;
                        if (w.Current.Name?.Contains(title, StringComparison.OrdinalIgnoreCase) != true) continue;
                        if (AddressFromWindow(w) is { } id) return id;
                    }
                    catch { }   // janela fechou no meio da leitura
                }
            }
        }
        catch (Exception e) { Log.Write(e); }
        return null;
    }

    static string? AddressFromWindow(AutomationElement w)
    {
        foreach (string aid in AddressIds)
        {
            var box = w.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, aid));
            if (box?.GetCurrentPattern(ValuePattern.Pattern) is ValuePattern vp && ParseVideoId(vp.Current.Value) is { } id)
                return id;
        }
        // Alguns navegadores mudam o id da barra: qualquer campo editável com URL do YouTube serve.
        try
        {
            var edits = w.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
            foreach (AutomationElement edit in edits)
            {
                try
                {
                    if (edit.GetCurrentPattern(ValuePattern.Pattern) is ValuePattern vp && ParseVideoId(vp.Current.Value) is { } id)
                        return id;
                }
                catch { }
            }
        }
        catch { }
        return null;
    }

    static bool IsBrowserProcess(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return BrowserProcesses.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>
    /// Lê a sessão gravada pelo navegador (Opera GX, Chrome, Edge...) quando a barra de endereço não está
    /// acessível (janela minimizada/oculta). Devolve Seen=true quando achou o título na sessão, mesmo que a aba
    /// não seja do YouTube, para não trocar a arte por um vídeo homônimo da busca.
    /// </summary>
    static (bool Seen, string? Id) SessionVideoId(string title)
    {
        title = title.Trim();
        if (title.Length < 4) return (false, null);
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] dirs =
        {
            Path.Combine(roaming, "Opera Software", "Opera GX Stable", "Default", "Sessions"),
            Path.Combine(roaming, "Opera Software", "Opera Stable", "Default", "Sessions"),
            Path.Combine(local, "Google", "Chrome", "User Data", "Default", "Sessions"),
            Path.Combine(local, "Microsoft", "Edge", "User Data", "Default", "Sessions"),
            Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data", "Default", "Sessions"),
            Path.Combine(local, "Vivaldi", "User Data", "Default", "Sessions"),
        };
        bool seen = false;
        foreach (string dir in dirs)
        {
            if (!Directory.Exists(dir)) continue;
            try
            {
                var files = new DirectoryInfo(dir).GetFiles("Session_*")
                    .Where(f => f.Length > 0)
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Take(2);
                foreach (var file in files)
                {
                    var (found, id) = ScanSessionFile(file.FullName, title);
                    if (found) seen = true;
                    if (id != null) return (true, id);
                }
            }
            catch { }
        }
        return (seen, null);
    }

    internal static (bool Found, string? Id) ScanSessionFile(string path, string title)
    {
        byte[] bytes;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length > 32 * 1024 * 1024) return (false, null);
            bytes = new byte[fs.Length];
            fs.ReadExactly(bytes);
        }
        catch { return (false, null); }

        bool seen = false;
        // Strings da sessão são UTF-16LE; tenta as duas paridades de alinhamento.
        for (int off = 0; off <= 1 && off < bytes.Length; off++)
        {
            string text = Encoding.Unicode.GetString(bytes, off, bytes.Length - off);
            int from = 0;
            for (int n = 0; n < 40; n++)
            {
                int idx = text.IndexOf(title, from, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) break;
                from = idx + Math.Max(1, title.Length);
                seen = true;
                int start = Math.Max(0, idx - 1500);
                int len = Math.Min(3000, text.Length - start);
                string window = text.Substring(start, len);
                int bestDist = int.MaxValue;
                string? bestUrl = null;
                foreach (Match m in UrlRx.Matches(window))
                {
                    int abs = start + m.Index;
                    int dist = abs >= idx ? abs - idx : idx - abs;
                    if (dist < bestDist) { bestDist = dist; bestUrl = m.Value; }
                }
                if (bestUrl == null) continue;
                if (ParseVideoId(bestUrl) is { } id) return (true, id);
            }
        }
        return (seen, null);
    }

    /// <summary>Busca o vídeo pelo título no YouTube quando a sessão/barra de endereço não dá o id.</summary>
    static async Task<string?> SearchVideoIdAsync(string title, CancellationToken token)
    {
        string norm = NormalizeTitle(title);
        if (norm.Length < 8) return null;   // títulos genéricos ("Netflix") não viram busca
        using var response = await Http.GetAsync(
            "https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(title.Trim())
            + "&sp=EgIQAQ%253D%253D&hl=pt-BR", token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;
        string html = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
        return ParseSearchVideoId(html, title);
    }

    internal static string? ParseSearchVideoId(string html, string title)
    {
        string want = NormalizeTitle(title);
        if (want.Length == 0) return null;
        string? prefix = null;
        foreach (Match m in ResultRx.Matches(html))
        {
            string raw;
            try { raw = JsonSerializer.Deserialize<string>("\"" + m.Groups[2].Value + "\"") ?? m.Groups[2].Value; }
            catch { raw = m.Groups[2].Value; }
            string got = NormalizeTitle(raw);
            if (got == want) return m.Groups[1].Value;
            if (prefix == null && want.Length >= 16 && got.StartsWith(want, StringComparison.Ordinal))
                prefix = m.Groups[1].Value;
        }
        return prefix;
    }

    internal static string NormalizeTitle(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        string t = s.Trim();
        if (t.EndsWith(" - YouTube", StringComparison.OrdinalIgnoreCase)) t = t[..^10];
        string d = t.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        bool space = false;
        foreach (char c in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) { sb.Append(char.ToLowerInvariant(c)); space = false; }
            else if (!space && sb.Length > 0) { sb.Append(' '); space = true; }
        }
        return sb.ToString().Trim();
    }

    /// <summary>Prefere a arte HD. Um vídeo sem essa variante ainda pode ter a miniatura 16:9.</summary>
    public static async Task<BitmapImage?> CoverAsync(string? title, CancellationToken token = default)
    {
        try
        {
            string? id = await Task.Run(() => ActiveVideoId(title), token).WaitAsync(ScanTimeout, token).ConfigureAwait(false);
            if (id == null && !string.IsNullOrWhiteSpace(title))
            {
                var (seen, sessionId) = await Task.Run(() => SessionVideoId(title), token)
                    .WaitAsync(ScanTimeout, token).ConfigureAwait(false);
                id = sessionId;
                if (id == null && !seen)
                    id = await SearchVideoIdAsync(title, token).ConfigureAwait(false);
            }
            if (id == null) return null;
            // 16:9 limpos, do maior para o menor: maxresdefault/hq720 (1280x720) cobrem os vídeos HD;
            // quando a variante HD não existe, mqdefault (320x180) evita faixas pretas de sd/hqdefault 4:3.
            foreach (string variant in new[] { "maxresdefault", "hq720", "mqdefault" })
            {
                using var response = await Http.GetAsync($"https://i.ytimg.com/vi/{id}/{variant}.jpg", token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) continue;
                using var ms = new MemoryStream(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
                var image = MediaService.Decode(ms);
                // Vídeo sem a variante costuma devolver um quadro cinza 120x90: não serve.
                if (image is { PixelWidth: >= 320, PixelHeight: >= 180 }) return image;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (TimeoutException) { }
        catch (Exception e) { Log.Write(e); }
        return null;
    }
}
