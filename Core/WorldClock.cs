namespace OrbiTz;

/// <summary>Relógio mundial: três cidades escolhidas pelo usuário, com fusos do próprio Windows.</summary>
public static class WorldClock
{
    /// <param name="Zone">Id de fuso do Windows.</param>
    public readonly record struct City(string Id, string Name, string Zone);

    public static readonly City[] All =
    {
        new("saopaulo", "São Paulo", "E. South America Standard Time"),
        new("newyork", "Nova York", "Eastern Standard Time"),
        new("losangeles", "Los Angeles", "Pacific Standard Time"),
        new("london", "Londres", "GMT Standard Time"),
        new("lisbon", "Lisboa", "GMT Standard Time"),
        new("paris", "Paris", "Romance Standard Time"),
        new("berlin", "Berlim", "W. Europe Standard Time"),
        new("dubai", "Dubai", "Arabian Standard Time"),
        new("newdelhi", "Nova Délhi", "India Standard Time"),
        new("beijing", "Pequim", "China Standard Time"),
        new("tokyo", "Tóquio", "Tokyo Standard Time"),
        new("seoul", "Seul", "Korea Standard Time"),
        new("singapore", "Singapura", "Singapore Standard Time"),
        new("sydney", "Sydney", "AUS Eastern Standard Time"),
        new("mexicocity", "Cidade do México", "Central Standard Time (Mexico)"),
        new("buenosaires", "Buenos Aires", "Argentina Standard Time"),
    };

    public const int Count = 3;

    static readonly string[] Defaults = { "newyork", "london", "tokyo" };

    /// <summary>Exatamente <see cref="Count"/> cidades sem repetir: as salvas válidas, completadas com o padrão.</summary>
    public static List<City> Get()
        => (Settings.Current.WorldClocks ?? new())
            .Concat(Defaults)
            .Concat(All.Select(c => c.Id))
            .Where(id => All.Any(c => c.Id == id))
            .Distinct()
            .Take(Count)
            .Select(id => All.First(c => c.Id == id))
            .ToList();

    /// <summary>Troca a cidade da posição pela próxima da lista que não esteja em uso.</summary>
    public static void Next(int index)
    {
        var ids = Get().Select(c => c.Id).ToList();
        if (index < 0 || index >= ids.Count) return;
        int at = Array.FindIndex(All, c => c.Id == ids[index]);
        for (int step = 1; step < All.Length; step++)
        {
            string id = All[(at + step) % All.Length].Id;
            if (ids.Contains(id)) continue;
            ids[index] = id;
            Settings.Current.WorldClocks = ids;
            Settings.Apply(SettingsChange.Service);
            return;
        }
    }

    /// <summary>Hora na cidade e diferença de dias para o dia local do PC. Fuso ausente mostra UTC.</summary>
    public static (DateTime Time, int DayOffset) At(City city, DateTime utcNow)
    {
        var utc = utcNow.Kind == DateTimeKind.Local ? utcNow.ToUniversalTime() : DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var zone = TimeZoneInfo.TryFindSystemTimeZoneById(city.Zone ?? "", out var found) ? found : TimeZoneInfo.Utc;
        var time = TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
        return (time, (time.Date - utc.ToLocalTime().Date).Days);
    }
}
