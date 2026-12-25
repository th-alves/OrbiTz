using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using System.Windows.Media.Imaging;

namespace TzOrbity;

/// <summary>Plataforma de vídeo reconhecida pela URL ativa/sessão do navegador ou pelo aplicativo da sessão.</summary>
public enum VideoPlatform
{
    None, YouTube, Netflix, PrimeVideo, Crunchyroll, DisneyPlus, Max, Globoplay, Twitch,
    AppleTv, ParamountPlus, PlutoTv, Viki, StarPlus, DiscoveryPlus, Vimeo, Dailymotion
}

/// <summary>
/// Miniatura e identidade de vídeos em navegadores. Para o YouTube a arte HD vem de i.ytimg.com a partir
/// do id da barra de endereço/sessão ou da busca pelo título; para plataformas de streaming (Netflix, Prime
/// Video, Crunchyroll etc.) tenta a imagem oficial da própria página e nunca troca por um vídeo homônimo do
/// YouTube; sem miniatura, a plataforma vira o ícone de fallback da interface.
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
    static readonly Regex MetaTagRx = new(@"<meta\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    static readonly Regex MetaKeyRx = new(@"\b(?:property|name)\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex MetaContentRx = new(@"\bcontent\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly string[] AmazonDomains =
    {
        "amazon.com", "amazon.com.br", "amazon.com.mx", "amazon.com.au", "amazon.com.tr", "amazon.com.be", "amazon.co.uk",
        "amazon.co.jp", "amazon.de", "amazon.fr", "amazon.it", "amazon.es", "amazon.nl", "amazon.ca", "amazon.in",
        "amazon.pl", "amazon.se", "amazon.sg", "amazon.ae", "amazon.sa", "amazon.eg", "amazon.ie"
    };
    static readonly string[] ImageMetaKeys = { "og:image", "og:image:secure_url", "twitter:image", "twitter:image:src" };

    static HttpClient CreateHttp()
    {
        // Sem cookies e sem alcançar este PC ou a rede local: o endereço vem de uma página qualquer.
        var c = new HttpClient(PublicWeb.Handler()) { Timeout = TimeSpan.FromSeconds(6), MaxResponseContentBufferSize = 8 << 20 };
        c.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        c.DefaultRequestHeaders.AcceptLanguage.ParseAdd("pt-BR,pt;q=0.9,en;q=0.8");
        return c;
    }

    public static bool IsBrowser(string? appId) =>
        BrowserTokens.Any(t => appId?.Contains(t, StringComparison.OrdinalIgnoreCase) == true);

    /// <summary>Mantido para chamadas antigas: hoje vale para qualquer navegador conhecido.</summary>
    public static bool IsChrome(string? appId) => IsBrowser(appId);

    /// <summary>Plataforma de streaming conhecida pela URL aberta no navegador (None se não for reconhecida).</summary>
    public static VideoPlatform PlatformFromUrl(string? url)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var u)) return VideoPlatform.None;
        if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return VideoPlatform.None;
        string host = u.Host.ToLowerInvariant();
        string path = u.AbsolutePath.ToLowerInvariant();
        bool H(string h) => host == h || host.EndsWith("." + h, StringComparison.Ordinal);
        if (H("youtu.be") || H("youtube.com"))
            return host == "music.youtube.com" ? VideoPlatform.None : VideoPlatform.YouTube;
        if (H("netflix.com")) return VideoPlatform.Netflix;
        if (H("primevideo.com")) return VideoPlatform.PrimeVideo;
        // Domínio exato: "amazon.golpe.com" não é a Amazon.
        bool amazon = AmazonDomains.Any(H);
        if (amazon && (path.Contains("/video", StringComparison.Ordinal) || path.Contains("prime-video", StringComparison.Ordinal)))
            return VideoPlatform.PrimeVideo;
        if (H("crunchyroll.com")) return VideoPlatform.Crunchyroll;
        if (H("disneyplus.com") || H("disney-plus.net") || H("disneyplus.com.br")) return VideoPlatform.DisneyPlus;
        if (H("max.com") || H("hbomax.com") || H("hbomax.eu")) return VideoPlatform.Max;
        if (H("globoplay.globo.com") || H("globoplay.com")) return VideoPlatform.Globoplay;
        if (H("twitch.tv")) return VideoPlatform.Twitch;
        if (host == "tv.apple.com" || host.EndsWith(".tv.apple.com", StringComparison.Ordinal)) return VideoPlatform.AppleTv;
        if (H("paramountplus.com")) return VideoPlatform.ParamountPlus;
        if (H("pluto.tv")) return VideoPlatform.PlutoTv;
        if (H("viki.com")) return VideoPlatform.Viki;
        if (H("starplus.com")) return VideoPlatform.StarPlus;
        if (H("discoveryplus.com")) return VideoPlatform.DiscoveryPlus;
        if (H("vimeo.com")) return VideoPlatform.Vimeo;
        if (H("dailymotion.com") || H("dai.ly")) return VideoPlatform.Dailymotion;
        return VideoPlatform.None;
    }

    /// <summary>Plataforma conhecida pelo nome/AUMID do aplicativo da sessão (apps nativos de streaming).</summary>
    public static VideoPlatform PlatformFromApp(string? app)
    {
        if (string.IsNullOrWhiteSpace(app)) return VideoPlatform.None;
        string a = app.ToLowerInvariant();
        if (a.Contains("netflix", StringComparison.Ordinal)) return VideoPlatform.Netflix;
        if (a.Contains("primevideo", StringComparison.Ordinal) || a.Contains("prime video", StringComparison.Ordinal)
            || a.Contains("prime-video", StringComparison.Ordinal)) return VideoPlatform.PrimeVideo;
        if (a.Contains("crunchyroll", StringComparison.Ordinal)) return VideoPlatform.Crunchyroll;
        if (a.Contains("disney", StringComparison.Ordinal)) return VideoPlatform.DisneyPlus;
        if (a.Contains("globoplay", StringComparison.Ordinal)) return VideoPlatform.Globoplay;
        if (a.Contains("twitch", StringComparison.Ordinal)) return VideoPlatform.Twitch;
        if (a.Contains("appletv", StringComparison.Ordinal) || a.Contains("apple tv", StringComparison.Ordinal)) return VideoPlatform.AppleTv;
        if (a.Contains("paramount", StringComparison.Ordinal)) return VideoPlatform.ParamountPlus;
        if (a.Contains("plutotv", StringComparison.Ordinal) || a.Contains("pluto tv", StringComparison.Ordinal)) return VideoPlatform.PlutoTv;
        if (a.Contains("viki", StringComparison.Ordinal)) return VideoPlatform.Viki;
        if (a.Contains("starplus", StringComparison.Ordinal) || a.Contains("star plus", StringComparison.Ordinal)) return VideoPlatform.StarPlus;
        if (a.Contains("discoveryplus", StringComparison.Ordinal) || a.Contains("discovery plus", StringComparison.Ordinal)) return VideoPlatform.DiscoveryPlus;
        if (a.Contains("vimeo", StringComparison.Ordinal)) return VideoPlatform.Vimeo;
        if (a.Contains("dailymotion", StringComparison.Ordinal)) return VideoPlatform.Dailymotion;
        if (a.Contains("hbomax", StringComparison.Ordinal) || a.Contains("hbo max", StringComparison.Ordinal)
            || a == "max" || a.StartsWith("max.exe", StringComparison.Ordinal)) return VideoPlatform.Max;
        if (a.Contains("youtube music", StringComparison.Ordinal) || a.Contains("youtubemusic", StringComparison.Ordinal))
            return VideoPlatform.None;
        if (a.Contains("youtube", StringComparison.Ordinal)) return VideoPlatform.YouTube;
        return VideoPlatform.None;
    }

    /// <summary>Id de 11 caracteres de URLs do YouTube (watch, shorts, live, embed, youtu.be); null se não for.</summary>
    public static string? ParseVideoId(string? url)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var u)) return null;
        if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return null;
        var host = u.Host;   // o Uri já entrega o host em minúsculas
        string? id = null;
        if (host == "youtu.be") id = u.AbsolutePath.Trim('/');
        else if ((host == "youtube.com" || host.EndsWith(".youtube.com", StringComparison.Ordinal)) && host != "music.youtube.com")
        {
            var seg = u.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (seg.Length > 1 && seg[0].ToLowerInvariant() is "shorts" or "embed" or "live") id = seg[1];
            else
                foreach (var kv in u.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
                    if (kv.StartsWith("v=", StringComparison.Ordinal)) { id = kv[2..]; break; }
        }
        return id is { Length: 11 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') ? id : null;
    }

    static bool IsWebUrl(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return false;
        v = v.Trim();
        return v.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || v.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Endereço http(s) da aba ativa de uma janela de navegador cujo título bate com a sessão de mídia.</summary>
    internal static string? ActiveAddress(string? title, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;
        try
        {
            foreach (string cls in new[] { "Chrome_WidgetWin_1", "MozillaWindowClass" })
            {
                if (token.IsCancellationRequested) return null;
                var wins = AutomationElement.RootElement.FindAll(TreeScope.Children,
                    new PropertyCondition(AutomationElement.ClassNameProperty, cls));
                foreach (AutomationElement w in wins)
                {
                    if (token.IsCancellationRequested) return null;
                    try
                    {
                        if (!IsBrowserProcess(w.Current.ProcessId)) continue;
                        if (w.Current.Name?.Contains(title, StringComparison.OrdinalIgnoreCase) != true) continue;
                        if (AddressFromWindow(w, token) is { } url) return url;
                    }
                    catch { }   // janela fechou no meio da leitura
                }
            }
        }
        catch (Exception e) { Log.Write(e); }
        return null;
    }

    /// <summary>Id do vídeo do YouTube na aba ativa (mantido para chamadas/testes antigos).</summary>
    public static string? ActiveVideoId(string? title) => ParseVideoId(ActiveAddress(title));

    static string? AddressFromWindow(AutomationElement w, CancellationToken token = default)
    {
        foreach (string aid in AddressIds)
        {
            if (token.IsCancellationRequested) return null;
            var box = w.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, aid));
            if (box?.GetCurrentPattern(ValuePattern.Pattern) is ValuePattern vp && IsWebUrl(vp.Current.Value))
                return vp.Current.Value.Trim();
        }
        // Alguns navegadores mudam o id da barra: qualquer campo editável com uma URL http(s) serve.
        try
        {
            var edits = w.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
            foreach (AutomationElement edit in edits)
            {
                if (token.IsCancellationRequested) return null;
                try
                {
                    if (edit.GetCurrentPattern(ValuePattern.Pattern) is ValuePattern vp && IsWebUrl(vp.Current.Value))
                        return vp.Current.Value.Trim();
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
    static (bool Seen, string? Url) SessionAddress(string title, CancellationToken token = default)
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
        string? fallback = null;
        foreach (string dir in dirs)
        {
            if (token.IsCancellationRequested) return (false, null);
            if (!Directory.Exists(dir)) continue;
            try
            {
                var files = new DirectoryInfo(dir).GetFiles("Session_*")
                    .Where(f => f.Length > 0)
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Take(2);
                foreach (var file in files)
                {
                    if (token.IsCancellationRequested) return (false, null);
                    var (found, url) = ScanSessionFileUrl(file.FullName, title, token);
                    if (token.IsCancellationRequested) return (false, null);
                    if (found) seen = true;
                    if (url != null)
                    {
                        if (PlatformFromUrl(url) != VideoPlatform.None) return (true, url);
                        fallback ??= url;
                    }
                }
            }
            catch { }
        }
        return (seen, fallback);
    }

    /// <summary>Id do vídeo do YouTube a partir da sessão gravada (mantido para chamadas/testes antigos).</summary>
    internal static (bool Found, string? Id) ScanSessionFile(string path, string title, CancellationToken token = default)
    {
        var (found, url) = ScanSessionFileUrl(path, title, token);
        return (found, ParseVideoId(url));
    }

    /// <summary>URL mais próxima do título gravado numa sessão do navegador (UTF-16LE); prefere site de vídeo conhecido.</summary>
    internal static (bool Found, string? Url) ScanSessionFileUrl(string path, string title, CancellationToken token = default)
    {
        if (token.IsCancellationRequested) return (false, null);
        byte[] bytes;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length > 32 * 1024 * 1024) return (false, null);
            bytes = new byte[fs.Length];
            fs.ReadExactly(bytes);
        }
        catch { return (false, null); }
        if (token.IsCancellationRequested) return (false, null);

        bool seen = false;
        string? firstUrl = null;
        // Strings da sessão são UTF-16LE; tenta as duas paridades de alinhamento.
        for (int off = 0; off <= 1 && off < bytes.Length; off++)
        {
            if (token.IsCancellationRequested) return (false, null);
            string text = Encoding.Unicode.GetString(bytes, off, bytes.Length - off);
            int from = 0;
            for (int n = 0; n < 40; n++)
            {
                if (token.IsCancellationRequested) return (false, null);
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
                if (PlatformFromUrl(bestUrl) != VideoPlatform.None) return (true, bestUrl);
                firstUrl ??= bestUrl;
            }
        }
        return (seen || firstUrl != null, firstUrl);
    }

    /// <summary>Busca o vídeo pelo título no YouTube quando a sessão/barra de endereço não dá o id.</summary>
    internal static async Task<string?> SearchVideoIdAsync(string title, CancellationToken token)
    {
        if (!Settings.Current.VideoCoversOn) return null;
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

    /// <summary>
    /// Resolve a plataforma do navegador e tenta a miniatura dela. YouTube usa i.ytimg.com; as demais
    /// plataformas leem a imagem oficial da própria página (og:image/twitter:image) e nunca caem na busca
    /// do YouTube. Com as capas de vídeo desligadas só o nome da plataforma é descoberto, sem rede. <c>Seen</c> evita busca por título quando a janela/sessão já apontava para outro site.
    /// </summary>
    internal static async Task<(VideoPlatform Platform, BitmapImage? Cover)> ResolveAsync(
        string? title, CancellationToken token = default)
    {
        try
        {
            bool hasTitle = !string.IsNullOrWhiteSpace(title);
            string? url = null;
            bool seen = false;
            if (hasTitle)
            {
                using (var cts = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    cts.CancelAfter(ScanTimeout);
                    try { url = await Task.Run(() => ActiveAddress(title, cts.Token), cts.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                    catch (OperationCanceledException) { url = null; }
                }
                if (url != null) seen = true;
                else
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    cts.CancelAfter(ScanTimeout);
                    try
                    {
                        var session = await Task.Run(() => SessionAddress(title!, cts.Token), cts.Token).ConfigureAwait(false);
                        seen = session.Seen;
                        url = session.Url;
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                    catch (OperationCanceledException) { seen = false; }
                }
            }
            var platform = PlatformFromUrl(url);
            if (url != null) seen = true;
            if (platform == VideoPlatform.YouTube)
            {
                string? id = ParseVideoId(url);
                return (VideoPlatform.YouTube, id == null ? null : await FetchYouTubeAsync(id, token).ConfigureAwait(false));
            }
            if (platform != VideoPlatform.None)
            {
                var cover = await FetchPlatformThumbAsync(url!, token).ConfigureAwait(false);
                return (platform, cover);
            }
            if (!seen && hasTitle)
            {
                string? id = await SearchVideoIdAsync(title!, token).ConfigureAwait(false);
                if (id != null)
                {
                    var cover = await FetchYouTubeAsync(id, token).ConfigureAwait(false);
                    return (VideoPlatform.YouTube, cover);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (TimeoutException) { }
        catch (Exception e) { Log.Write(e); }
        return (VideoPlatform.None, null);
    }

    /// <summary>Prefere a arte HD do YouTube (ou da plataforma da página); mantido para chamadas antigas.</summary>
    public static async Task<BitmapImage?> CoverAsync(string? title, CancellationToken token = default)
        => (await ResolveAsync(title, token).ConfigureAwait(false)).Cover;

    internal static async Task<BitmapImage?> FetchYouTubeAsync(string id, CancellationToken token)
    {
        if (!Settings.Current.VideoCoversOn) return null;
        try
        {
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
        catch (OperationCanceledException) { }
        catch (Exception e) { Log.Write(e); }
        return null;
    }

    /// <summary>Imagem oficial da página da plataforma (metatag og:image/twitter:image), com limites de tempo/tamanho.</summary>
    internal static async Task<BitmapImage?> FetchPlatformThumbAsync(string pageUrl, CancellationToken token)
    {
        if (!Settings.Current.VideoCoversOn) return null;
        if (ToHttps(pageUrl) is not { } secure) return null;
        pageUrl = secure;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            cts.CancelAfter(TimeSpan.FromSeconds(5));
            var ct = cts.Token;
            using var response = await Http.GetAsync(pageUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            string? html = await ReadTextLimitedAsync(response.Content, 512 * 1024, ct).ConfigureAwait(false);
            if (string.IsNullOrEmpty(html)) return null;
            string? imageUrl = FindMetaImage(html, pageUrl);
            if (imageUrl == null) return null;
            using var imageResp = await Http.GetAsync(imageUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!imageResp.IsSuccessStatusCode) return null;
            byte[] bytes = await ReadBytesLimitedAsync(imageResp.Content, 8 * 1024 * 1024, ct).ConfigureAwait(false);
            if (bytes.Length == 0) return null;
            using var ms = new MemoryStream(bytes);
            var image = MediaService.Decode(ms);
            // Logotipos pequenos e ícones não servem como capa: só arte com alguma resolução.
            return image != null && Math.Max(image.PixelWidth, image.PixelHeight) >= 240 ? image : null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { return null; }
    }

    internal static string? FindMetaImage(string html, string pageUrl)
    {
        string? best = null;
        int bestRank = int.MaxValue;
        foreach (Match tag in MetaTagRx.Matches(html))
        {
            string key = MetaKeyRx.Match(tag.Value) is { Success: true } km ? km.Groups[1].Value.ToLowerInvariant() : "";
            int rank = Array.IndexOf(ImageMetaKeys, key);
            if (rank < 0 || rank >= bestRank) continue;
            if (MetaContentRx.Match(tag.Value) is not { Success: true } cm) continue;
            string raw = WebUtility.HtmlDecode(cm.Groups[1].Value).Trim();
            if (raw.Length == 0 || raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
            string? abs = null;
            if (raw.StartsWith("//", StringComparison.Ordinal)) abs = "https:" + raw;
            else if (Uri.TryCreate(new Uri(pageUrl), raw, out var u)
                     && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps)) abs = u.AbsoluteUri;
            if (abs == null || (abs = ToHttps(abs)) == null) continue;
            best = abs;
            bestRank = rank;
            if (rank == 0) break;
        }
        return best;
    }

    /// <summary>Página e capa só por https; http é promovido, qualquer outro esquema é recusado.</summary>
    internal static string? ToHttps(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return null;
        if (u.Scheme == Uri.UriSchemeHttps) return u.AbsoluteUri;
        return u.Scheme == Uri.UriSchemeHttp ? "https://" + u.AbsoluteUri[7..] : null;
    }

    static async Task<string?> ReadTextLimitedAsync(HttpContent content, int max, CancellationToken token)
    {
        var bytes = await ReadBytesLimitedAsync(content, max, token).ConfigureAwait(false);
        return bytes.Length == 0 ? null : Encoding.UTF8.GetString(bytes);
    }

    static async Task<byte[]> ReadBytesLimitedAsync(HttpContent content, int max, CancellationToken token)
    {
        if (max <= 0) return Array.Empty<byte>();
        using var stream = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var ms = new MemoryStream();
        var buffer = new byte[Math.Min(64 * 1024, max)];
        while (ms.Length < max)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, max - ms.Length)), token).ConfigureAwait(false);
            if (read <= 0) break;
            ms.Write(buffer, 0, read);
        }
        return ms.ToArray();
    }
}
