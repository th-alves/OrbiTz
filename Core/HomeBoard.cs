namespace OrbiTz;

/// <summary>Widgets do Início: até 4 por aba ("daily" = Diariamente, "work" = Trabalho).</summary>
public static class HomeBoard
{
    public const int Max = 4;

    public readonly record struct Item(string Id, string Title, string Icon, string Hint);

    /// <summary>Ordem da galeria. Icon é um id de <c>Ui/Icons.cs</c>.</summary>
    public static readonly Item[] All =
    {
        new("media", "Mídia", "music", "O que está tocando"),
        new("calendar", "Calendário", "calendar", "Semana e próximo compromisso"),
        new("weather", "Tempo", "cloud", "Clima de agora"),
        new("water", "Água", "drop", "Copos do dia"),
        new("pomodoro", "Pomodoro", "hourglass", "Foco e pausa"),
        new("tasks", "Tarefas", "check", "Próxima tarefa"),
        new("shelf", "Prateleira", "clipboard", "Itens copiados"),
        new("worldclock", "Relógio mundial", "globe", "Três cidades"),
        new("system", "Sistema", "cpu", "CPU, memória e disco"),
        new("timer", "Timer rápido", "timer", "5, 10 ou 25 minutos"),
        new("notes", "Notas", "pen", "Última anotação"),
        new("shortcuts", "Atalhos", "zap", "Abrir apps e pastas"),
        new("sound", "Som", "volume", "Volume do PC"),
        new("ambience", "Ambientação", "waves", "Sons de fundo"),
        new("devices", "Bateria", "battery", "PC e Bluetooth"),
    };

    static readonly string[] DailyDefault = { "media", "calendar", "weather", "water" };
    static readonly string[] WorkDefault = { "pomodoro", "tasks", "calendar", "shelf" };

    public static string TabId(int tab) => tab == 1 ? "work" : "daily";

    public static IReadOnlyList<string> Default(int tab) => tab == 1 ? WorkDefault : DailyDefault;

    public static List<string> Get(int tab)
        => Resolve(tab == 1 ? Settings.Current.HomeWork : Settings.Current.HomeDaily, Default(tab));

    public static List<Item> Available(IEnumerable<string?> used)
    {
        var taken = used.ToHashSet();
        return All.Where(w => !taken.Contains(w.Id)).ToList();
    }

    public static void Save(int tab, IEnumerable<string?> slots)
    {
        // Fallback vazio: sem nenhum widget é uma escolha, não um pedido do padrão.
        var list = Resolve(slots.OfType<string>().ToList(), Array.Empty<string>());
        if (tab == 1) Settings.Current.HomeWork = list;
        else Settings.Current.HomeDaily = list;
        Settings.Apply(SettingsChange.Service);
    }

    /// <summary>null = padrão; lista vazia continua vazia. O arquivo pode trazer null, repetido ou id desconhecido.</summary>
    internal static List<string> Resolve(List<string>? saved, IReadOnlyList<string> fallback)
        => saved == null
            ? fallback.ToList()
            : saved.Where(id => All.Any(w => w.Id == id)).Distinct().Take(Max).ToList();

    /// <summary>Id desconhecido devolve <c>default</c>.</summary>
    public static Item Find(string id) => All.FirstOrDefault(w => w.Id == id);
}
