using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace TzOrbity;

public enum LyricsState { Idle, Loading, Synced, Plain, Instrumental, NotFound, Error }

public sealed record LyricLine(double Time, string Text);

/// <summary>
/// Letras sincronizadas buscadas no LRCLIB (https://lrclib.net) — API gratuita, aberta e sem chave.
/// Só busca quando a página de Mídia pede (e se a opção estiver ligada). Resultados ficam em cache em disco.
/// </summary>
public sealed class LyricsService
{
    static readonly HttpClient Http = CreateHttp();
    static HttpClient CreateHttp()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 1 << 20 };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("TzOrbity/2.4 (app pessoal para Windows)");
        return h;
    }

    static string CacheDir => Path.Combine(Settings.DataDir, "lyrics");
    string _key = "";
    readonly object _requestGate = new();
    CancellationTokenSource? _request;
    bool _watchingSettings;
    volatile bool _stopped;

    public LyricsState State { get; private set; } = LyricsState.Idle;
    public IReadOnlyList<LyricLine> Lines { get; private set; } = Array.Empty<LyricLine>();
    public string Plain { get; private set; } = "";
    public string ForTitle { get; private set; } = "";
    public event Action? Changed;

    /// <summary>Pede a letra da faixa. Chamadas repetidas para a mesma faixa não refazem a busca.</summary>
    public void Request(string title, string artist, string album, double durationSec)
    {
        if (_stopped) return;
        if (!_watchingSettings) { Settings.Changed += OnSettings; _watchingSettings = true; }
        if (!Enabled || string.IsNullOrWhiteSpace(title)) { ResetRequest(); return; }
        var (t, a) = Clean(title, artist);
        string key = (t + "|" + a).ToLowerInvariant();
        if (key == _key && State != LyricsState.Error) return;
        CancelRequest();
        _key = key; ForTitle = title;
        if (TryCache(key, out var cached)) { Apply(cached!); return; }
        var request = new CancellationTokenSource();
        lock (_requestGate) _request = request;
        Set(LyricsState.Loading, null, "", "");
        _ = Task.Run(() => Fetch(request, key, t, a, album, durationSec));
    }

    bool Enabled => !_stopped && !Settings.Ephemeral && Settings.Current.LyricsOn;

    void OnSettings() { if (!Enabled) ResetRequest(); }

    void ResetRequest()
    {
        CancelRequest();
        _key = ForTitle = "";
        if (State != LyricsState.Idle) Set(LyricsState.Idle, null, "", "");
    }

    void CancelRequest()
    {
        lock (_requestGate)
        {
            _request?.Cancel();
            _request = null;
        }
    }

    public void Stop()
    {
        _stopped = true;
        if (_watchingSettings) Settings.Changed -= OnSettings;
        _watchingSettings = false;
        CancelRequest();
    }

    /// <summary>Índice da linha atual para a posição dada (−1 antes da primeira).</summary>
    public int IndexAt(double pos)
    {
        var l = Lines;
        int lo = 0, hi = l.Count - 1, r = -1;
        while (lo <= hi) { int m = (lo + hi) / 2; if (l[m].Time <= pos) { r = m; lo = m + 1; } else hi = m - 1; }
        return r;
    }

    // ---------------- busca ----------------
    sealed class Dto { public double Duration { get; set; } public bool Instrumental { get; set; } public string? PlainLyrics { get; set; } public string? SyncedLyrics { get; set; } }

    async Task Fetch(CancellationTokenSource request, string key, string title, string artist, string album, double dur)
    {
        var token = request.Token;
        try
        {
            token.ThrowIfCancellationRequested();
            Dto? hit = null;
            string q = $"track_name={Uri.EscapeDataString(title)}&artist_name={Uri.EscapeDataString(artist)}";
            if (album.Length > 0) q += $"&album_name={Uri.EscapeDataString(album)}";
            if (dur > 0) q += $"&duration={(int)Math.Round(dur)}";
            using (var r = await Http.GetAsync("https://lrclib.net/api/get?" + q, token))
            {
                if (r.IsSuccessStatusCode) hit = JsonSerializer.Deserialize<Dto>(await r.Content.ReadAsStringAsync(token), Json);
                else if ((int)r.StatusCode != 404) throw new HttpRequestException("LRCLIB " + (int)r.StatusCode);
            }
            if (hit == null || (string.IsNullOrWhiteSpace(hit.SyncedLyrics) && string.IsNullOrWhiteSpace(hit.PlainLyrics) && !hit.Instrumental))
            {
                // busca aproximada (título do YouTube costuma vir diferente do cadastro da música)
                string sq = $"track_name={Uri.EscapeDataString(title)}" + (artist.Length > 0 ? $"&artist_name={Uri.EscapeDataString(artist)}" : "");
                var arr = JsonSerializer.Deserialize<List<Dto>>(await Http.GetStringAsync("https://lrclib.net/api/search?" + sq, token), Json) ?? new();
                hit = arr.Where(x => !string.IsNullOrWhiteSpace(x.SyncedLyrics) || !string.IsNullOrWhiteSpace(x.PlainLyrics) || x.Instrumental)
                         .OrderBy(x => string.IsNullOrWhiteSpace(x.SyncedLyrics) ? 1 : 0)
                         .ThenBy(x => dur > 0 ? Math.Abs(x.Duration - dur) : 0)
                         .FirstOrDefault(x => dur <= 0 || Math.Abs(x.Duration - dur) <= 8);
            }
            var res = hit == null ? new Cached { Kind = "none" }
                    : hit.Instrumental ? new Cached { Kind = "instrumental" }
                    : !string.IsNullOrWhiteSpace(hit.SyncedLyrics) ? new Cached { Kind = "synced", Text = hit.SyncedLyrics }
                    : new Cached { Kind = "plain", Text = hit.PlainLyrics };
            token.ThrowIfCancellationRequested();
            SaveCache(request, key, res);
            await PublishAsync(request, () => Apply(res));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e)
        {
            if (token.IsCancellationRequested || !Enabled) return;
            Log.Write("letra: " + e.Message);
            await PublishAsync(request, () => Set(LyricsState.Error, null, "", ""));
        }
        finally
        {
            lock (_requestGate)
            {
                if (ReferenceEquals(_request, request)) _request = null;
                request.Dispose();
            }
        }
    }

    async Task PublishAsync(CancellationTokenSource request, Action publish)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.HasShutdownStarted) return;
        try
        {
            await dispatcher.InvokeAsync(() =>
            {
                if (!request.IsCancellationRequested && Enabled) publish();
            }, DispatcherPriority.Normal, request.Token);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested || dispatcher.HasShutdownStarted) { }
        catch (Exception e) { Log.Write(e); }
    }

    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    void Apply(Cached c)
    {
        switch (c.Kind)
        {
            case "synced": { var l = ParseLrc(c.Text ?? ""); if (l.Count > 0) Set(LyricsState.Synced, l, "", ""); else Set(LyricsState.Plain, null, StripTimes(c.Text ?? ""), ""); break; }
            case "plain": Set(LyricsState.Plain, null, c.Text ?? "", ""); break;
            case "instrumental": Set(LyricsState.Instrumental, null, "", ""); break;
            default: Set(LyricsState.NotFound, null, "", ""); break;
        }
    }

    void Set(LyricsState s, List<LyricLine>? lines, string plain, string _)
    {
        State = s; Lines = lines ?? (IReadOnlyList<LyricLine>)Array.Empty<LyricLine>(); Plain = plain;
        Changed?.Invoke();
    }

    // ---------------- LRC ----------------
    static readonly Regex Stamp = new(@"\[(\d{1,3}):(\d{2})(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled);
    static readonly Regex Offset = new(@"^\[offset:\s*([+-]?\d+)\]", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static List<LyricLine> ParseLrc(string lrc)
    {
        var res = new List<LyricLine>();
        double off = 0;
        foreach (var raw in lrc.Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            var om = Offset.Match(line);
            if (om.Success) { off = Number(om.Groups[1].Value) / 1000.0; continue; }
            var ms = Stamp.Matches(line);
            if (ms.Count == 0) continue;
            string text = Stamp.Replace(line, "").Trim();
            foreach (Match m in ms)
            {
                double t = Number(m.Groups[1].Value) * 60 + Number(m.Groups[2].Value);
                if (m.Groups[3].Success) { var f = m.Groups[3].Value; t += Number(f) / Math.Pow(10, f.Length); }
                res.Add(new LyricLine(Math.Max(0, t - off), text));
            }
        }
        return res.OrderBy(x => x.Time).ToList();
    }

    // A letra vem da internet: um número grande demais não pode derrubar a leitura.
    static double Number(string digits) => double.TryParse(digits, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out double n) ? n : 0;

    static string StripTimes(string s) => string.Join("\n", s.Replace("\r", "").Split('\n').Select(l => Stamp.Replace(l, "").Trim()));

    // ---------------- limpeza do título (YouTube etc.) ----------------
    static readonly Regex Junk = new(@"\s*[\(\[][^\)\]]*(official|video|lyrics?|letra|audio|áudio|clipe|visuali[sz]er|hd|4k|remaster|ao vivo|live)[^\)\]]*[\)\]]", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));   // folga: a primeira execução compila a regex

    // Título e artista vêm da página aberta no navegador: um texto armado não pode travar a interface nas regex.
    const int MaxName = 300;

    public static (string title, string artist) Clean(string title, string artist)
    {
        if (title.Length > MaxName) title = title[..MaxName];
        if (artist?.Length > MaxName) artist = artist[..MaxName];
        string t;
        try { t = Junk.Replace(title, "").Trim(); }
        catch (RegexMatchTimeoutException) { t = title.Trim(); }   // fica o título como veio
        string a = Regex.Replace(artist ?? "", @"\s*-\s*Topic$|VEVO$", "", RegexOptions.IgnoreCase).Trim();
        int dash = t.IndexOf(" - ", StringComparison.Ordinal);
        if (dash > 0 && (a.Length == 0 || t.StartsWith(a, StringComparison.OrdinalIgnoreCase) || a.Length > 0 && dash < t.Length - 3))
        {
            // "Artista - Música" no título: usa essa divisão
            string left = t[..dash].Trim(), right = t[(dash + 3)..].Trim();
            if (a.Length == 0 || left.Contains(a, StringComparison.OrdinalIgnoreCase) || a.Contains(left, StringComparison.OrdinalIgnoreCase)) { a = left; t = right; }
        }
        t = Regex.Replace(t, @"\s*(feat\.?|ft\.?)\s.*$", "", RegexOptions.IgnoreCase).Trim();
        return (t, a);
    }

    // ---------------- cache em disco ----------------
    sealed class Cached { public string Kind { get; set; } = "none"; public string? Text { get; set; } }

#pragma warning disable CA5350 // só o nome do arquivo de cache; trocar o hash perderia as letras já guardadas
    static string CachePath(string key) => Path.Combine(CacheDir, Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)))[..16] + ".json");
#pragma warning restore CA5350

    static bool TryCache(string key, out Cached? c)
    {
        c = null;
        try
        {
            var p = CachePath(key);
            if (!File.Exists(p)) return false;
            // "não achou" expira em 3 dias (a letra pode ser cadastrada depois)
            c = JsonSerializer.Deserialize<Cached>(File.ReadAllText(p), Json);
            if (c == null) return false;
            if (c.Kind == "none" && (DateTime.Now - File.GetLastWriteTime(p)).TotalDays > 3) return false;
            return true;
        }
        catch { return false; }
    }

    void SaveCache(CancellationTokenSource request, string key, Cached c)
    {
        try
        {
            lock (Settings.WriteGate)
            lock (_requestGate)
            {
                // Cancelamento e fechamento não podem recriar o cache de uma busca obsoleta.
                if (!Enabled || request.IsCancellationRequested || !ReferenceEquals(_request, request)) return;
                Directory.CreateDirectory(CacheDir);
                File.WriteAllText(CachePath(key), JsonSerializer.Serialize(c));
            }
        }
        catch (Exception e) { Log.Write(e); }
    }
}
