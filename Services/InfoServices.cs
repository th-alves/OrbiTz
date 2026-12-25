using System.Net;
using System.Text;
using System.Text.Json.Serialization;

namespace TzOrbity;

public enum CityResult { Ok, NotFound, Offline }

public sealed class WeatherService
{
    public record Day(DateTime Date, int Code, double Max, double Min);
    public bool Ok;
    public double Temp;
    public int Code;
    public List<Day> Days { get; private set; } = new();
    public event Action? Changed;
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 1 << 20 };
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromMinutes(20) };
    bool _started, _stopped;

    public void Start()
    {
        if (_started || _stopped) return;
        _started = true;
        _t.Tick += OnTick;
        _t.Start();
        Settings.Changed += OnSettings;
        _ = RefreshAsync();
    }

    async void OnTick(object? sender, EventArgs e) => await RefreshAsync();

    public void Stop()
    {
        if (!_started || _stopped) return;
        _stopped = true;
        _t.Stop();
        _t.Tick -= OnTick;
        Settings.Changed -= OnSettings;
    }

    /// <summary>Modo economia: para de consultar a rede até voltar à tomada.</summary>
    public void Suspend() { _t.Stop(); }
    public void Resume() { if (_stopped || !_started) return; if (!_t.IsEnabled) _t.Start(); _ = RefreshAsync(); }

    double _lat, _lon;
    bool _on;
    int _request;    // a resposta de uma cidade antiga não pode cobrir a da cidade nova
    void OnSettings()
    {
        var s = Settings.Current;
        if (s.WeatherOn != _on || Math.Abs(s.Latitude - _lat) > 0.001 || Math.Abs(s.Longitude - _lon) > 0.001) _ = RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        var s = Settings.Current;
        _on = s.WeatherOn;
        if (!_on)
        {
            _request++;              // uma resposta a caminho não pode religar o cartão
            bool had = Ok;
            Ok = false;
            Days = new();
            if (had) Changed?.Invoke();
            return;
        }
        if (_stopped || Settings.Ephemeral) return;
        _lat = s.Latitude; _lon = s.Longitude;
        int request = ++_request;
        var url = string.Format(CultureInfo.InvariantCulture,
            "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}&current=temperature_2m,weather_code&daily=weather_code,temperature_2m_max,temperature_2m_min&forecast_days=4&timezone=auto",
            s.Latitude, s.Longitude);
        try
        {
            // Uma segunda tentativa cobre o blip de rede — DNS trocando, Wi-Fi religando ao acordar. Sem ela o
            // cartão ficava em "—" até o tique seguinte, vinte minutos depois.
            try { await LoadAsync(url, request); }
            catch (Exception e) when (Transient(e))
            {
                if (_stopped || Settings.Ephemeral) return;
                await Task.Delay(TimeSpan.FromSeconds(4));   // tempo de a rede voltar
                if (_stopped || Settings.Ephemeral || request != _request) return;
                await LoadAsync(url, request);               // se falhar de novo, sobe para o catch abaixo
            }
            if (_stopped || request != _request) return;
            Ok = true;
        }
        catch (Exception e) when (Transient(e))
        {
            if (_stopped || request != _request) return;
            // Continuar sem rede é um estado normal do computador, não um defeito do app: o cartão mostra "—" e o
            // próximo tique tenta de novo. Registrar isso no diagnóstico fazia um blip de DNS contar como erro e,
            // na terceira vez da mesma assinatura, acender o aviso de erro recorrente na ilha.
            Ok = false;
        }
        catch (Exception e) { if (_stopped || request != _request) return; Log.Write(e); Ok = false; }
        Changed?.Invoke();
    }

    /// <summary>Falha que passa sozinha: não houve resposta do servidor (DNS, conexão, TLS) ou o tempo estourou.
    /// Um 400/429/5xx teve resposta — não é blip, é defeito que precisa aparecer no diagnóstico.</summary>
    public static bool Transient(Exception e) =>
        e is HttpRequestException h ? h.StatusCode is null : e is TaskCanceledException;

    async Task LoadAsync(string url, int request)
    {
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
        if (_stopped || request != _request) return;
        var root = doc.RootElement;
        var cur = root.GetProperty("current");
        Temp = cur.GetProperty("temperature_2m").GetDouble();
        Code = cur.GetProperty("weather_code").GetInt32();
        var d = root.GetProperty("daily");
        var times = d.GetProperty("time").EnumerateArray().Select(x => DateTime.Parse(x.GetString()!, CultureInfo.InvariantCulture)).ToList();
        var codes = d.GetProperty("weather_code").EnumerateArray().Select(x => x.GetInt32()).ToList();
        var max = d.GetProperty("temperature_2m_max").EnumerateArray().Select(x => x.GetDouble()).ToList();
        var min = d.GetProperty("temperature_2m_min").EnumerateArray().Select(x => x.GetDouble()).ToList();
        Days = times.Select((t, i) => new Day(t, codes[i], max[i], min[i])).ToList();
    }

    /// <summary>
    /// Procura a cidade e grava nome e coordenadas. A nova consulta do clima sai do <see cref="Settings.Changed"/>.
    /// Chame na thread da UI.
    /// </summary>
    public static async Task<CityResult> SetCityAsync(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return CityResult.NotFound;
        try
        {
            if (await SearchCityAsync(name) is not { } city) return CityResult.NotFound;
            var s = Settings.Current;
            (s.City, s.Latitude, s.Longitude) = city;
            Settings.Apply(SettingsChange.Service);
            return CityResult.Ok;
        }
        catch (Exception e) when (Transient(e)) { return CityResult.Offline; }
        // O servidor respondeu com erro: para o usuário é o mesmo "tente depois", mas fica no diagnóstico.
        catch (Exception e) { Log.Write(e); return CityResult.Offline; }
    }

    static async Task<(string Name, double Lat, double Lon)?> SearchCityAsync(string q)
    {
        var url = "https://geocoding-api.open-meteo.com/v1/search?count=1&language=pt&name=" + Uri.EscapeDataString(q);
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
        if (!doc.RootElement.TryGetProperty("results", out var r) || r.GetArrayLength() == 0) return null;
        var f = r[0];
        return (f.GetProperty("name").GetString() ?? q, f.GetProperty("latitude").GetDouble(), f.GetProperty("longitude").GetDouble());
    }

    public static string Emoji(int c) => c switch
    {
        0 => "☀️", 1 or 2 => "🌤️", 3 => "☁️", 45 or 48 => "🌫️", >= 51 and <= 57 => "🌦️",
        >= 61 and <= 67 => "🌧️", >= 71 and <= 77 => "❄️", >= 80 and <= 82 => "🌦️", >= 95 => "⛈️", _ => "🌡️"
    };

    /// <summary>Ícone vetorial do clima (mesmo traço dos outros ícones da interface, sem emoji colorido).</summary>
    public static string Icon(int c) => c switch
    {
        0 => "sun", 1 or 2 => "partly", 3 => "cloud", 45 or 48 => "fog", >= 51 and <= 57 => "drizzle",
        >= 61 and <= 67 or >= 80 and <= 82 => "rain", >= 71 and <= 77 => "snow", >= 95 => "storm", _ => "cloud"
    };

    public static string Label(int c) => c switch
    {
        0 => "Céu limpo", 1 or 2 => "Poucas nuvens", 3 => "Nublado", 45 or 48 => "Neblina", >= 51 and <= 57 => "Garoa",
        >= 61 and <= 67 => "Chuva", >= 71 and <= 77 => "Neve", >= 80 and <= 82 => "Pancadas", >= 95 => "Tempestade", _ => "Tempo"
    };
}

public class CalEvent
{
    public string Title { get; set; } = "";
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public bool AllDay { get; set; }
    public string Location { get; set; } = "";
    /// <summary>Link da videochamada achado no convite; vazio = sem link. Leia por <see cref="MeetingLink.Of"/>.</summary>
    public string Link { get; set; } = "";
    public string Source { get; set; } = "Local";
    /// <summary>UID do ICS: identifica o evento mestre e suas exceções (RECURRENCE-ID).</summary>
    public string Uid { get; set; } = "";
    /// <summary>Início original de uma ocorrência remarcada; nulo = evento normal.</summary>
    public DateTime? RecurrenceId { get; set; }
}

/// <summary>Agenda: eventos locais + calendários externos por link ICS (Google, Outlook, iCloud...).</summary>
public sealed class CalendarService
{
    readonly JsonStore<List<CalEvent>> _local = new("events");
    List<CalEvent> _ics = new();
    public event Action? Changed;
    public int ExternalCount => _ics.Count;
    // Teto no tamanho: um link errado ou hostil não pode encher a memória.
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 50 << 20 };
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromMinutes(30) };
    bool _started, _stopped, _suspended;
    string[] _sources = Array.Empty<string>();
    CancellationTokenSource? _refresh;
    Task _refreshTask = Task.CompletedTask;

    public void Start()
    {
        if (_started || _stopped) return;
        _started = true;
        _t.Tick += OnTick;
        _t.Start();
        Settings.Changed += OnSettings;
        _ = RefreshIcsAsync();
    }

    async void OnTick(object? sender, EventArgs e) => await RefreshIcsAsync();

    public void Stop()
    {
        if (!_started || _stopped) return;
        _stopped = true;
        _t.Stop();
        _t.Tick -= OnTick;
        Settings.Changed -= OnSettings;
        CancelRefresh();
        _local.Flush();
    }

    /// <summary>Modo economia: sem busca de ICS em segundo plano; ao sair, atualiza na hora.</summary>
    public void Suspend()
    {
        _suspended = true;
        _t.Stop();
        CancelRefresh();
    }

    public void Resume()
    {
        if (_stopped) return;
        _suspended = false;
        if (_started && !_t.IsEnabled) _t.Start();
        _ = RefreshIcsAsync();
    }

    internal static string[] SourceSnapshot(IEnumerable<string>? urls) => (urls ?? Array.Empty<string>())
        .Where(u => !string.IsNullOrWhiteSpace(u) && !SealedList.Locked(u)).Select(u => Secure(u.Trim())).ToArray();

    // O link secreto e os compromissos não podem viajar abertos pela internet; na rede de casa o http continua.
    static string Secure(string url)
    {
        url = url.Replace("webcal://", "https://", StringComparison.OrdinalIgnoreCase);
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || !Uri.TryCreate(url, UriKind.Absolute, out var u)) return url;
        string host = u.IdnHost.Trim('[', ']').TrimEnd('.');
        bool home = IPAddress.TryParse(host, out var ip) ? !PublicWeb.IsPublic(ip)
            : !host.Contains('.') || new[] { ".local", ".lan", ".home.arpa", ".internal", ".localhost", ".localdomain", ".home", ".fritz.box" }
                .Any(s => host.EndsWith(s, StringComparison.OrdinalIgnoreCase));
        return home ? url : new UriBuilder(u) { Scheme = Uri.UriSchemeHttps, Port = u.IsDefaultPort ? -1 : u.Port }.Uri.AbsoluteUri;
    }

    void OnSettings() { if (UpdateSources()) _ = RefreshIcsAsync(); }

    bool UpdateSources()
    {
        var sources = SourceSnapshot(Settings.Current.IcsUrls);
        if (_sources.SequenceEqual(sources, StringComparer.Ordinal)) return false;
        CancelRefresh();
        _sources = sources;
        // Eventos de um calendário removido não podem permanecer visíveis durante a busca do novo link.
        if (_ics.Count > 0) { _ics = new(); Changed?.Invoke(); }
        return true;
    }

    void CancelRefresh()
    {
        var previous = _refresh;
        _refresh = null;
        previous?.Cancel();
    }

    public Task RefreshIcsAsync()
    {
        if (_stopped || Settings.Ephemeral) return Task.CompletedTask;
        UpdateSources();
        if (_suspended || _sources.Length == 0) return Task.CompletedTask;
        // Tiques e atualizações manuais da mesma lista aguardam a busca já iniciada.
        if (_refresh != null) return _refreshTask;
        var request = new CancellationTokenSource();
        _refresh = request;
        return _refreshTask = RefreshSourcesAsync(_sources, request);
    }

    async Task RefreshSourcesAsync(string[] sources, CancellationTokenSource request)
    {
        var token = request.Token;
        var all = new List<CalEvent>();
        try
        {
            foreach (var url in sources)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var text = await Http.GetStringAsync(url, token);
                    token.ThrowIfCancellationRequested();
                    all.AddRange(await Task.Run(() => ParseIcs(text, "Calendário externo", token), token));
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception e) { if (token.IsCancellationRequested) return; Log.Write(e); }
            }
            if (_stopped || _suspended || Settings.Ephemeral || token.IsCancellationRequested || !ReferenceEquals(_refresh, request)
                || !sources.SequenceEqual(SourceSnapshot(Settings.Current.IcsUrls), StringComparer.Ordinal)) return;
            _ics = all;
            Changed?.Invoke();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(_refresh, request)) _refresh = null;
            request.Dispose();
        }
    }

    public List<CalEvent> Between(DateTime from, DateTime to) =>
        _local.Data.Concat(_ics).Where(e => e.End > from && e.Start < to).OrderBy(e => e.Start).ToList();

    public CalEvent? Next() => Between(DateTime.Now, DateTime.Now.AddDays(14)).FirstOrDefault(e => e.End > DateTime.Now);

    public void AddLocal(CalEvent e) { _local.Data.Add(e); _local.Save(); Changed?.Invoke(); }
    public void RemoveLocal(CalEvent e) { if (_local.Data.Remove(e)) { _local.Save(); Changed?.Invoke(); } }
    public bool IsLocal(CalEvent e) => _local.Data.Contains(e);

    /// <summary>
    /// Janela de expansão das recorrências. A Agenda e a pílula só consultam de agora a ~14 dias;
    /// 90 dias cobrem a grade inteira sem gerar ocorrências demais.
    /// </summary>
    public const int HorizonDays = 90;

    public static List<CalEvent> ParseIcs(string text, string source)
        => ParseIcs(text, source, default(CancellationToken));

    internal static List<CalEvent> ParseIcs(string text, string source, CancellationToken token)
        => Parse(text, source, DateTime.Now.AddDays(-1), DateTime.Now.AddDays(HorizonDays), token);

    // Tetos contra um arquivo hostil (ou estragado): nenhum calendário de verdade chega perto deles.
    const int MaxRaws = 50_000, MaxEvents = 20_000, MaxText = 500;
    const int MaxWalkPerEvent = 500_000, MaxWalk = 2_000_000;   // em dias percorridos pelas regras
    static readonly TimeSpan MaxDuration = TimeSpan.FromDays(3650);

    sealed class Budget { public long Days = MaxWalk; public CancellationToken Token; }

    /// <summary>
    /// Parser ICS com RRULE (DAILY/WEEKLY/MONTHLY/YEARLY, INTERVAL, COUNT, UNTIL, WKST, BYDAY com posição,
    /// BYMONTHDAY, BYMONTH, BYSETPOS), EXDATE, RECURRENCE-ID (ocorrência remarcada), STATUS e TZID.
    /// </summary>
    public static List<CalEvent> ParseIcs(string text, string source, DateTime from, DateTime to)
        => Parse(text, source, from, to, default);

    static List<CalEvent> Parse(string text, string source, DateTime from, DateTime to, CancellationToken token)
    {
        int bad = 0;
        var raws = ParseRaw(text, source, ref bad, token);
        // Índices por UID: procurar na lista inteira a cada evento ficaria quadrático.
        var masters = new Dictionary<string, Raw>(StringComparer.Ordinal);
        foreach (var r in raws) if (!r.RecurrenceId.HasValue) masters.TryAdd(r.Uid, r);
        var overrides = raws.Where(r => r.RecurrenceId.HasValue).ToList();
        var moved = new Dictionary<(string, long), Raw>();
        foreach (var o in overrides)
        {
            moved.TryAdd((o.Uid, Minute(o.RecurrenceId!.Value)), o);
            // Uma exceção sem DTEND herda a duração do evento mestre (é assim que Google/Outlook gravam).
            if (o.End != default || o.Length != default || !masters.TryGetValue(o.Uid, out var master)) continue;
            try { o.End = o.Start + master.Duration; }
            catch (ArgumentOutOfRangeException) { bad++; }
        }

        var used = new HashSet<string>();
        var res = new List<CalEvent>();
        var budget = new Budget { Token = token };
        // Cada evento no seu try: um estragado fica de fora sozinho, sem levar o calendário junto.
        foreach (var r in raws)
        {
            token.ThrowIfCancellationRequested();
            if (res.Count >= MaxEvents) break;
            if (r.RecurrenceId.HasValue || r.Cancelled) continue;
            try
            {
                if (r.Rrule.Length > 0) res.AddRange(Expand(r, from, to, moved, used, budget).ToList());
                else if (Overlaps(r.Start, r.Duration, from, to)) res.Add(r.ToEvent(r.Start));
            }
            catch (Exception e) when (e is not OperationCanceledException) { bad++; }
        }
        foreach (var o in overrides)
        {
            if (res.Count >= MaxEvents) break;
            if (o.Cancelled || used.Contains(o.Key)) continue;
            try { if (Overlaps(o.Start, o.Duration, from, to)) res.Add(o.ToEvent(o.Start)); }
            catch (Exception e) when (e is not OperationCanceledException) { bad++; }
        }
        // Uma linha por leitura, sem nada do conteúdo da agenda.
        if (bad > 0 || budget.Days < 0) Log.Write($"agenda: calendário lido em parte ({bad} item(ns) inválido(s){(budget.Days < 0 ? ", repetições demais" : "")})");
        return res.OrderBy(e => e.Start).Take(MaxEvents).ToList();
    }

    // Subtração em vez de soma: perto do ano 9999, início + duração estoura o DateTime.
    static bool Overlaps(DateTime start, TimeSpan length, DateTime from, DateTime to) => start < to && length > from - start;

    static long Minute(DateTime t) => t.Ticks / TimeSpan.TicksPerMinute;

    static IEnumerable<CalEvent> Expand(Raw e, DateTime from, DateTime to, Dictionary<(string, long), Raw> moved, HashSet<string> used, Budget budget)
    {
        var rule = ParseRule(e.Rrule);
        var ex = new HashSet<DateTime>(e.ExDates);
        int n = 0;
        foreach (var occ in Dates(e, rule, from, to, budget))
        {
            if (n++ >= 400) yield break;                    // uma reunião diária não pode virar 90 eventos
            if (ex.Contains(occ)) continue;
            Raw? ov = null;
            for (long m = Minute(occ) - 1; ov == null && m <= Minute(occ) + 1; m++)
                if (moved.TryGetValue((e.Uid, m), out var o) && SameMinute(o.RecurrenceId!.Value, occ)) ov = o;
            if (ov != null)
            {
                used.Add(ov.Key);
                if (!ov.Cancelled && Overlaps(ov.Start, ov.Duration, from, to)) yield return ov.ToEvent(ov.Start);
                continue;
            }
            yield return e.ToEvent(occ);
        }
    }

    static bool SameMinute(DateTime a, DateTime b) => Math.Abs((a - b).TotalSeconds) < 60;

    /// <summary>
    /// Ocorrências na hora local. A conta é feita na hora de parede do fuso do próprio evento: "toda segunda às 9h em
    /// Londres" muda de hora aqui quando lá entra o horário de verão.
    /// </summary>
    static IEnumerable<DateTime> Dates(Raw e, Rule rule, DateTime from, DateTime to, Budget budget)
    {
        if (rule.Freq == Freq.None) { if (Overlaps(e.Start, e.Duration, from, to)) yield return e.Start; yield break; }
        var start = e.Wall;
        // Um evento diário de 2015 não pode custar 4 mil voltas: pula direto para perto da janela.
        // Com COUNT o pulo é inválido (o número de ocorrências conta desde o início).
        int step = rule.Count > 0 ? 0 : FirstStep(rule, start, from - e.Duration);
        // COUNT desde o ano 1001 é uma volta enorme: cada evento e o arquivo todo têm um limite.
        int cost = rule.Freq switch { Freq.Daily => 1, Freq.Weekly => 7, Freq.Monthly => 31, _ => 366 }, own = MaxWalkPerEvent;
        for (int count = 0; ; step++)
        {
            budget.Token.ThrowIfCancellationRequested();
            if ((own -= cost) < 0 || (budget.Days -= cost) < 0) yield break;
            var period = PeriodOf(rule, start, step);
            if (period >= to.AddDays(2)) yield break;                // a hora de parede de outro fuso difere até um dia
            foreach (var day in DaysOf(rule, start, period))
            {
                if (day < start.Date) continue;
                if (rule.Count > 0 && count >= rule.Count) yield break;
                count++;
                var wall = day + start.TimeOfDay;
                var occ = ToLocal(wall, e.Zone);
                if (rule.Until is { } until && (rule.UntilDay ? wall.Date > until : occ > until)) yield break;
                if (Overlaps(occ, e.Duration, from, to)) yield return occ;
            }
        }
    }

    static int FirstStep(Rule rule, DateTime start, DateTime from)
    {
        double days = (from.Date - start.Date).TotalDays;
        if (days <= 0) return 0;
        int months = (from.Year - start.Year) * 12 + from.Month - start.Month;
        double steps = rule.Freq switch { Freq.Daily => days, Freq.Weekly => days / 7, Freq.Monthly => months, _ => months / 12 };
        return Math.Max(0, (int)(steps / rule.Interval) - 2);
    }

    /// <summary>Primeiro dia do período número <paramref name="step"/> (dia, semana, mês ou ano).</summary>
    static DateTime PeriodOf(Rule rule, DateTime start, int step)
    {
        int n = step * rule.Interval;
        return rule.Freq switch
        {
            Freq.Daily => start.Date.AddDays(n),
            Freq.Weekly => start.Date.AddDays(-(((int)start.DayOfWeek - (int)rule.WeekStart + 7) % 7) + 7 * n),
            Freq.Monthly => new DateTime(start.Year, start.Month, 1).AddMonths(n),
            _ => new DateTime(start.Year, 1, 1).AddYears(n)
        };
    }

    /// <summary>Dias do período que a regra escolhe, em ordem.</summary>
    static IEnumerable<DateTime> DaysOf(Rule rule, DateTime start, DateTime period)
    {
        var next = rule.Freq switch
        {
            Freq.Daily => period.AddDays(1), Freq.Weekly => period.AddDays(7), Freq.Monthly => period.AddMonths(1), _ => period.AddYears(1)
        };
        bool byMonth = rule.Freq >= Freq.Monthly, plain = rule.ByDay.Count == 0 && rule.ByMonthDay.Count == 0;
        // Sem BYDAY nem BYMONTHDAY vale o dia do início. Mês sem dia 31 é pulado, como manda o padrão.
        bool Picked(DateTime day)
        {
            if (rule.ByMonth.Count > 0) { if (!rule.ByMonth.Contains(day.Month)) return false; }
            else if (rule.Freq == Freq.Yearly && plain && day.Month != start.Month) return false;
            if (plain) return rule.Freq == Freq.Daily || (byMonth ? day.Day == start.Day : day.DayOfWeek == start.DayOfWeek);
            int size = DateTime.DaysInMonth(day.Year, day.Month);
            if (rule.ByMonthDay.Count > 0 && !rule.ByMonthDay.Contains(day.Day) && !rule.ByMonthDay.Contains(day.Day - size - 1)) return false;
            if (rule.ByDay.Count == 0) return true;
            // A posição ("2TU", "-1FR") conta dentro do mês, ou do ano numa regra anual sem BYMONTH.
            bool year = rule.Freq == Freq.Yearly && rule.ByMonth.Count == 0;
            int at = year ? day.DayOfYear : day.Day, all = year ? (DateTime.IsLeapYear(day.Year) ? 366 : 365) : size;
            int first = (at - 1) / 7 + 1, last = -((all - at) / 7 + 1);
            return rule.ByDay.Any(d => d.Day == day.DayOfWeek && (d.At == 0 || !byMonth || d.At == first || d.At == last));
        }
        IEnumerable<DateTime> Walk() { for (var day = period; day < next; day = day.AddDays(1)) if (Picked(day)) yield return day; }
        if (rule.BySetPos.Count == 0) return Walk();
        var set = Walk().ToList();
        return set.Where((_, i) => rule.BySetPos.Contains(i + 1) || rule.BySetPos.Contains(i - set.Count));
    }

    static List<Raw> ParseRaw(string text, string source, ref int bad, CancellationToken token)
    {
        var lines = new List<string>();
        // StringBuilder: somar string a string numa linha dobrada milhares de vezes é quadrático.
        var joined = new StringBuilder();
        bool open = false;
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (open && (raw.StartsWith(' ') || raw.StartsWith('\t'))) { joined.Append(raw, 1, raw.Length - 1); continue; }
            if (open) lines.Add(joined.ToString());
            joined.Clear().Append(raw);
            open = true;
        }
        if (open) lines.Add(joined.ToString());
        var res = new List<Raw>();
        Raw? cur = null;
        int nested = 0;
        foreach (var l in lines)
        {
            token.ThrowIfCancellationRequested();
            if (res.Count >= MaxRaws) break;
            // Um lembrete (VALARM) dentro do evento tem SUMMARY, DESCRIPTION e DURATION próprios: não são do evento.
            if (cur != null && l.StartsWith("BEGIN:", StringComparison.Ordinal) && l != "BEGIN:VEVENT") { nested++; continue; }
            if (nested > 0) { if (l.StartsWith("END:", StringComparison.Ordinal)) nested--; continue; }
            if (l == "BEGIN:VEVENT") { cur = new Raw { Source = source }; continue; }
            if (l == "END:VEVENT")
            {
                if (cur != null && cur.Start.Year > 1000) res.Add(cur);
                cur = null; continue;
            }
            if (cur == null) continue;
            int c = Colon(l);
            if (c < 0) continue;
            try { Property(cur, l[..c], l[(c + 1)..]); }
            catch (Exception e) when (e is not OperationCanceledException) { bad++; }   // só essa linha se perde
        }
        return res;
    }

    static void Property(Raw cur, string key, string val)
    {
        switch (key.Split(';')[0].ToUpperInvariant())
        {
            case "UID": cur.Uid = Cut(val.Trim()); break;
            case "SUMMARY": cur.Title = Cut(Unescape(val)); break;
            case "LOCATION": var place = Unescape(val); Join(cur, place); cur.Location = Cut(place); break;
            // O Google e o Teams têm campo próprio; Zoom e outros põem o link na descrição ou no local.
            case "X-GOOGLE-CONFERENCE": case "X-MICROSOFT-SKYPETEAMSMEETINGURL": case "URL": case "DESCRIPTION": case "X-ALT-DESC":
                Join(cur, Unescape(val)); break;
            case "DTSTART": (cur.Wall, cur.Zone, cur.AllDay) = ParseWall(key, val); cur.Start = ToLocal(cur.Wall, cur.Zone); break;
            case "DTEND": cur.End = ParseDt(key, val).dt; break;
            case "DURATION": cur.Length = ParseSpan(val); break;
            case "STATUS": cur.Cancelled = val.Trim().Equals("CANCELLED", StringComparison.OrdinalIgnoreCase); break;
            case "RRULE": cur.Rrule = val.Trim(); break;
            case "EXDATE":
                foreach (var part in val.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    var (d, _) = ParseDt(key, part.Trim());
                    if (d != default) cur.ExDates.Add(d);
                }
                break;
            case "RECURRENCE-ID": cur.RecurrenceId = ParseDt(key, val).dt; break;
        }
    }

    static string Cut(string s) => Outside.Line(s, MaxText) is var line && line.Length > MaxText ? line[..^1] : line;

    /// <summary>Os dois-pontos que separam nome e valor; os de um parâmetro entre aspas (TZID="(UTC-03:00) Brasília") não contam.</summary>
    static int Colon(string line)
    {
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
            if (line[i] == '"') quoted = !quoted;
            else if (line[i] == ':' && !quoted) return i;
        return -1;
    }

    static TimeSpan ParseSpan(string val)
    {
        val = val.Trim().TrimStart('+');
        if (val.EndsWith('W')) return val.Length > 2 && int.TryParse(val.AsSpan(1, val.Length - 2), NumberStyles.None, CultureInfo.InvariantCulture, out int weeks) && weeks < 520 ? TimeSpan.FromDays(7 * weeks) : default;
        try { return System.Xml.XmlConvert.ToTimeSpan(val) is { Ticks: > 0 } span && span.TotalDays < 3650 ? span : default; }
        catch (Exception e) when (e is FormatException or OverflowException) { return default; }
    }

    static void Join(Raw e, string text) { if (e.Link.Length == 0) e.Link = MeetingLink.Find(text); }

    static string Unescape(string s) => s.Replace("\\n", " ").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\");

    /// <summary>Lê DTEND/EXDATE/RECURRENCE-ID/UNTIL já na hora local.</summary>
    static (DateTime dt, bool allDay) ParseDt(string key, string val)
    {
        var (wall, zone, day) = ParseWall(key, val);
        return (ToLocal(wall, zone), day);
    }

    /// <summary>Hora de parede e fuso como estão no arquivo: data pura, UTC (Z) e TZID (IANA ou Windows). Sem fuso = hora local.</summary>
    static (DateTime Wall, TimeZoneInfo? Zone, bool AllDay) ParseWall(string key, string val)
    {
        val = val.Trim();
        bool dateOnly = key.Contains("VALUE=DATE", StringComparison.OrdinalIgnoreCase)
            && !key.Contains("DATE-TIME", StringComparison.OrdinalIgnoreCase)
            || val.Length == 8 && !val.Contains('T');
        if (dateOnly)
            return DateTime.TryParseExact(val[..Math.Min(8, val.Length)], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? (d, null, true) : default;
        if (!DateTime.TryParseExact(val.TrimEnd('Z'), "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)) return default;
        return (dt, val.EndsWith('Z') ? TimeZoneInfo.Utc : Param(key, "TZID") is { Length: > 0 } id ? ZoneOf(id) : null, false);
    }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, TimeZoneInfo?> Zones = new();

    /// <summary>Fuso pelo nome; desconhecido vira hora local e é registrado uma vez só.</summary>
    static TimeZoneInfo? ZoneOf(string id) => Zones.GetOrAdd(id, name =>
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(name); }
        catch (Exception e) { Log.Write("agenda: fuso desconhecido, usando a hora local: " + e.Message); return null; }
    });

    static DateTime ToLocal(DateTime wall, TimeZoneInfo? zone)
    {
        if (zone == null || wall == default) return wall;
        if (zone.IsInvalidTime(wall)) wall = wall.AddHours(1);       // hora que o horário de verão pulou
        return TimeZoneInfo.ConvertTime(wall, zone, TimeZoneInfo.Local);
    }

    static string? Param(string key, string name)
    {
        foreach (var p in key.Split(';').Skip(1))
        {
            int eq = p.IndexOf('=');
            if (eq > 0 && p[..eq].Trim().Equals(name, StringComparison.OrdinalIgnoreCase)) return p[(eq + 1)..].Trim('"');
        }
        return null;
    }

    enum Freq { None, Daily, Weekly, Monthly, Yearly }

    sealed class Rule
    {
        public Freq Freq;
        public int Interval = 1;
        public int Count;
        public DateTime? Until;
        /// <summary>UNTIL veio só com a data: o dia inteiro ainda vale.</summary>
        public bool UntilDay;
        public DayOfWeek WeekStart = DayOfWeek.Monday;
        /// <summary>Dia da semana e a posição dele (0 = todos; 2 = o segundo; -1 = o último).</summary>
        public readonly List<(int At, DayOfWeek Day)> ByDay = new();
        public readonly HashSet<int> ByMonthDay = new(), ByMonth = new(), BySetPos = new();
    }

    static Rule ParseRule(string rrule)
    {
        var r = new Rule();
        foreach (var part in rrule.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            string k = part[..eq].Trim().ToUpperInvariant(), v = part[(eq + 1)..].Trim();
            switch (k)
            {
                case "FREQ":
                    r.Freq = v.ToUpperInvariant() switch
                    {
                        "DAILY" => Freq.Daily, "WEEKLY" => Freq.Weekly, "MONTHLY" => Freq.Monthly, "YEARLY" => Freq.Yearly, _ => Freq.None
                    };
                    break;
                case "INTERVAL": if (int.TryParse(v, out var i)) r.Interval = Math.Clamp(i, 1, 1000); break;
                case "COUNT": if (int.TryParse(v, out var c)) r.Count = Math.Max(0, c); break;
                case "UNTIL":
                    var (until, day) = ParseDt("UNTIL", v);
                    if (until != default) (r.Until, r.UntilDay) = (until, day);
                    break;
                case "BYDAY":
                    foreach (var d in v.Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (Weekday(d) is not { } wd) continue;
                        string at = d.Trim()[..^2];
                        if (r.ByDay.Count >= 100) break;   // é percorrida a cada dia da regra
                        r.ByDay.Add((int.TryParse(at, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) ? n : 0, wd));
                    }
                    break;
                case "BYMONTHDAY": Numbers(v, r.ByMonthDay); break;
                case "BYMONTH": Numbers(v, r.ByMonth); break;
                case "BYSETPOS": Numbers(v, r.BySetPos); break;
                case "WKST": r.WeekStart = Weekday(v) ?? DayOfWeek.Monday; break;
            }
        }
        return r;
    }

    static void Numbers(string list, HashSet<int> into)
    {
        foreach (var part in list.Split(','))
            if (int.TryParse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n)) into.Add(n);
    }

    static DayOfWeek? Weekday(string s)
    {
        s = s.Trim().ToUpperInvariant();
        if (s.Length > 2) s = s[^2..];                       // "1MO", "-1FR"
        return s switch
        {
            "MO" => DayOfWeek.Monday, "TU" => DayOfWeek.Tuesday, "WE" => DayOfWeek.Wednesday,
            "TH" => DayOfWeek.Thursday, "FR" => DayOfWeek.Friday, "SA" => DayOfWeek.Saturday, "SU" => DayOfWeek.Sunday,
            _ => null
        };
    }

    sealed class Raw
    {
        public string Uid = "", Title = "", Location = "", Source = "", Rrule = "", Link = "";
        public DateTime Start, End, Wall;
        /// <summary>Fuso em que o evento foi marcado (null = hora local).</summary>
        public TimeZoneInfo? Zone;
        public TimeSpan Length;
        public bool AllDay, Cancelled;
        public DateTime? RecurrenceId;
        public readonly List<DateTime> ExDates = new();
        public string Key => Uid + "|" + (RecurrenceId?.Ticks ?? 0);
        public TimeSpan Duration => End == default && Length > TimeSpan.Zero ? Length : End == default || End <= Start ? (AllDay ? TimeSpan.FromDays(1) : TimeSpan.FromHours(1))
            : End - Start < MaxDuration ? End - Start : MaxDuration;
        public CalEvent ToEvent(DateTime start) => new()
        {
            Title = Title, Start = start, End = start + Duration, AllDay = AllDay,
            Location = Location, Link = Link, Source = Source, Uid = Uid, RecurrenceId = RecurrenceId
        };
    }
}

public class Note
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";
    /// <summary>Conteúdo formatado (negrito, listas, títulos…) em XAML de FlowDocument. Vazio = nota antiga só com texto.</summary>
    public string? Rich { get; set; }
    public DateTime Updated { get; set; } = DateTime.Now;
    [JsonIgnore]
    public string Title
    {
        get { var l = Text.Split('\n').FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim(); return string.IsNullOrEmpty(l) ? "Nota vazia" : l!; }
    }
}

public enum TaskRepeat { None, Daily, Weekly, Monthly }

public class TaskItem : IJsonOnDeserialized
{
    bool? _firstOccurrencePending;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";
    public bool Done { get; set; }
    public int Priority { get; set; } = 1;   // 0 alta, 1 média, 2 baixa
    public DateTime Created { get; set; } = DateTime.Now;
    /// <summary>None = uma vez · Daily/Semanal/Mensal = repete no mesmo horário.</summary>
    public TaskRepeat Repeat { get; set; }
    /// <summary>Próximo dia/hora do lembrete (local). Null = sem lembrete.</summary>
    public DateTime? RemindAt { get; set; }
    /// <summary>Dia original do ciclo mensal, inclusive quando o mês tem menos dias.</summary>
    public int? MonthlyDay { get; set; }
    /// <summary>Primeira ocorrência ainda não processada pelo lembrete ou pela conclusão antecipada.</summary>
    public bool FirstOccurrencePending
    {
        get => _firstOccurrencePending == true;
        set => _firstOccurrencePending = value;
    }
    /// <summary>Permite desfazer uma conclusão antecipada sem perder o lembrete original.</summary>
    public DateTime? PreviousRemindAt { get; set; }
    /// <summary>Lembrete de tarefa única já avisado (não toca de novo).</summary>
    public bool Alerted { get; set; }

    internal bool IsRecurring => Repeat is TaskRepeat.Daily or TaskRepeat.Weekly or TaskRepeat.Monthly;

    void IJsonOnDeserialized.OnDeserialized()
    {
        if (_firstOccurrencePending.HasValue) return;
        FirstOccurrencePending = false;
        if (Done || !IsRecurring || RemindAt is not { } due || due <= Created) return;

        // A UI antiga agendava para o dia da criação ou para o ciclo seguinte se a hora já passou.
        var first = Created.Date.Add(due.TimeOfDay);
        if (first <= Created) first = TasksStore.NextRepeat(first, Repeat, Created.Day);
        FirstOccurrencePending = due == first;
    }
}

public sealed class NotesStore
{
    readonly JsonStore<List<Note>> _s = new("notes");
    public List<Note> Items => _s.Data;
    public Note Add() { var n = new Note(); Items.Insert(0, n); _s.Save(); return n; }
    public void Remove(Note n) { Items.Remove(n); _s.Save(); }
    public void Save() => _s.Save();
}

public sealed class TasksStore
{
    readonly JsonStore<List<TaskItem>> _s = new("tasks");
    public List<TaskItem> Items => _s.Data;
    public int Pending => Items.Count(t => !t.Done);
    public event Action? Changed;
    /// <summary>Uma tarefa acabou de ser concluída (não quando é desmarcada).</summary>
    public event Action<TaskItem>? Completed;
    DispatcherTimer? _timer;

    public void Add(string text, int prio, TaskRepeat repeat = TaskRepeat.None, DateTime? remindAt = null, int? monthlyDay = null)
    {
        Items.Add(new TaskItem
        {
            Text = text, Priority = prio, Repeat = repeat, RemindAt = remindAt,
            MonthlyDay = repeat == TaskRepeat.Monthly ? monthlyDay ?? remindAt?.Day : null,
            FirstOccurrencePending = repeat != TaskRepeat.None && remindAt.HasValue
        });
        Save();
    }
    public void Remove(TaskItem t) { Items.Remove(t); Save(); }

    /// <summary>
    /// Concluir uma tarefa que repete adianta o lembrete para o próximo ciclo: ela fica riscada até o dia/hora
    /// seguinte, quando volta sozinha com o alarme.
    /// </summary>
    public void ToggleDone(TaskItem t)
    {
        bool was = t.Done;
        ToggleDone(t, DateTime.Now);
        Save();
        if (!was && t.Done) Completed?.Invoke(t);
    }

    public static void ToggleDone(TaskItem t, DateTime now)
    {
        if (t.Done && t.IsRecurring && t.PreviousRemindAt is { } previous)
        {
            t.Done = false;
            // Se a ocorrência original já passou, mantém o próximo vencimento para CheckDue processar o alerta.
            if (previous > now)
            {
                t.RemindAt = previous;
                t.FirstOccurrencePending = true;
            }
            t.PreviousRemindAt = null;
            return;
        }
        t.Done = !t.Done;
        if (t.Done && t.IsRecurring && t.RemindAt is { } due)
        {
            // Depois do primeiro alarme, RemindAt já aponta para a próxima ocorrência.
            // Concluir (ou desfazer e concluir novamente) deve manter esse próximo ciclo.
            if (t.FirstOccurrencePending || due <= now)
            {
                if (t.FirstOccurrencePending && due > now) t.PreviousRemindAt = due;
                Advance(t, due, now);
            }
        }
    }

    /// <summary>Dia fixo do ciclo mensal. Tarefas antigas usam o dia de criação, quando a UI definia a recorrência.</summary>
    public static int MonthlyDayOf(TaskItem t) => t.MonthlyDay is >= 1 and <= 31 ? t.MonthlyDay.Value : t.Created.Day;

    /// <summary>Próxima ocorrência do ciclo, limitando o dia mensal aos dias disponíveis no mês.</summary>
    public static DateTime NextRepeat(DateTime from, TaskRepeat repeat, int? monthlyDay = null) => repeat switch
    {
        TaskRepeat.Daily => from.AddDays(1),
        TaskRepeat.Weekly => from.AddDays(7),
        TaskRepeat.Monthly => NextMonth(from, monthlyDay ?? from.Day),
        _ => from
    };

    static DateTime NextMonth(DateTime from, int day)
    {
        var month = from.AddMonths(1);
        return month.AddDays(Math.Clamp(day, 1, DateTime.DaysInMonth(month.Year, month.Month)) - month.Day);
    }

    static void Advance(TaskItem t, DateTime due, DateTime now)
    {
        if (t.Repeat == TaskRepeat.Monthly) t.MonthlyDay = MonthlyDayOf(t);
        var next = due;
        do { next = NextRepeat(next, t.Repeat, t.MonthlyDay); } while (next <= now);
        t.RemindAt = next;
        t.FirstOccurrencePending = false;
    }

    /// <summary>Tique de 15 s para os lembretes; só dispara com o módulo Produtividade ligado.</summary>
    public void Start()
    {
        if (_timer != null) return;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _timer.Tick += Tick;
        _timer.Dispatcher.ShutdownStarted += DispatcherShutdown;
        _timer.Start();
    }

    void Tick(object? sender, EventArgs e)
    {
        if (Settings.Current.IsOn("productivity")) CheckDue(DateTime.Now);
    }

    void DispatcherShutdown(object? sender, EventArgs e) => Stop();

    public void Stop()
    {
        _s.Flush();
        if (_timer == null) return;
        _timer.Stop();
        _timer.Tick -= Tick;
        _timer.Dispatcher.ShutdownStarted -= DispatcherShutdown;
        _timer = null;
    }

    /// <summary>
    /// Dispara os lembretes vencidos. Tarefa que repete passa direto para a próxima ocorrência futura (sem disparar
    /// vários alarmes de uma vez quando o PC estava desligado); tarefa única fica marcada como avisada. Atraso maior
    /// que 1 h é silencioso, para não tocar um alarme antigo ao abrir o app dias depois.
    /// </summary>
    public void CheckDue(DateTime now)
    {
        bool changed = false;
        foreach (var t in Items.ToList())
        {
            if (t.RemindAt is not { } due || !AdvanceDue(t, now)) continue;
            changed = true;
            if (now - due <= TimeSpan.FromHours(1)) Fire(t);
        }
        if (changed) Save();
    }

    public static bool AdvanceDue(TaskItem t, DateTime now)
    {
        if (t.RemindAt is not { } due || due > now) return false;
        if (!t.IsRecurring)
        {
            if (t.Done || t.Alerted) return false;
            t.Alerted = true;
        }
        else
        {
            t.Done = false;                 // chegou o ciclo seguinte
            Advance(t, due, now);
            t.PreviousRemindAt = null;
        }
        return true;
    }

    static void Fire(TaskItem t)
    {
        string title = t.Repeat switch
        {
            TaskRepeat.Daily => "Tarefa diária",
            TaskRepeat.Weekly => "Tarefa semanal",
            TaskRepeat.Monthly => "Tarefa mensal",
            _ => "Lembrete de tarefa"
        };
        Hub.Notify("Tarefas", title, t.Text, important: true, bypassDnd: true);   // alarme que o próprio usuário armou
    }

    public void Save() { _s.Save(); Changed?.Invoke(); }
    public IEnumerable<TaskItem> Sorted() => Items.OrderBy(t => t.Done).ThenBy(t => t.Priority).ThenBy(t => t.Created);
}
