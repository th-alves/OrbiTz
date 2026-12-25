namespace TzOrbity;

/// <summary>Widgets do Início: até 4 por aba ("daily" = Diariamente, "work" = Trabalho).</summary>
public static class HomeBoard
{
    public const int Max = 4;

    /// <summary>Kind é o id de um <see cref="Category"/>.</summary>
    public readonly record struct Item(string Id, string Title, string Icon, string Hint, string Kind);
    public readonly record struct Category(string Id, string Title, string Icon);

    /// <summary>Filtros da galeria, na ordem em que aparecem. A cor de cada um é de <c>WidgetInk</c>.</summary>
    public static readonly Category[] Categories =
    {
        new("media", "Mídia", "music"),
        new("plan", "Organização", "calendar"),
        new("focus", "Foco", "hourglass"),
        new("day", "Dia a dia", "sun"),
        new("system", "Sistema", "cpu"),
    };

    /// <summary>Ordem da galeria, por categoria. Icon é um id de <c>Ui/Icons.cs</c>.</summary>
    public static readonly Item[] All =
    {
        new("media", "Mídia", "music", "O que está tocando", "media"),
        new("sound", "Som", "volume", "Volume do PC", "media"),
        new("mirror", "Espelho", "camera", "Abre a câmera", "media"),
        new("calendar", "Calendário", "calendar", "Agenda e reunião", "plan"),
        new("tasks", "Tarefas", "check", "Próxima tarefa", "plan"),
        new("notes", "Notas", "pen", "Última anotação", "plan"),
        new("files", "Arquivos", "folder", "Soltar e guardar", "plan"),
        new("shelf", "Prateleira", "clipboard", "Itens copiados", "plan"),
        new("pomodoro", "Pomodoro", "hourglass", "Foco, pausa e timer", "focus"),
        new("agents", "Agentes de IA", "sparkle", "O que estão fazendo", "focus"),
        new("weather", "Tempo", "cloud", "Clima de agora", "day"),
        new("water", "Água", "drop", "Copos do dia", "day"),
        new("inbox", "Notificações", "bell", "A mais recente", "day"),
        new("system", "Sistema", "cpu", "CPU, RAM, disco", "system"),
        new("controls", "Controles", "sliders", "Volume e brilho", "system"),
        new("monitors", "Monitores", "monitor", "Brilho e contraste", "system"),
        new("shortcuts", "Atalhos", "zap", "Apps e pastas", "system"),
        new("devices", "Bateria", "battery", "PC e Bluetooth", "system"),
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

    /// <summary>Troca o widget de lugar com o que estiver no destino (que pode ser uma vaga). false = nada mudou.</summary>
    public static bool Swap(string?[] slots, int from, int to)
    {
        if (from == to || from < 0 || to < 0 || from >= slots.Length || to >= slots.Length || slots[from] == null) return false;
        (slots[from], slots[to]) = (slots[to], slots[from]);
        return true;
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
            : saved.Select(id => id == "timer" ? "pomodoro" : id)      // o Timer rápido passou a morar no Pomodoro
                .Where(id => All.Any(w => w.Id == id)).Distinct().Take(Max).ToList();

    /// <summary>Id desconhecido devolve <c>default</c>.</summary>
    public static Item Find(string id) => All.FirstOrDefault(w => w.Id == id);
}
