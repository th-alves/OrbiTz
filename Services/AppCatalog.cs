namespace TzOrbity;

/// <summary>Um programa do menu Iniciar. <paramref name="Id"/> é o identificador do Windows em shell:AppsFolder.</summary>
public sealed record InstalledApp(string Name, string Id);

/// <summary>Os programas instalados, como o menu Iniciar os mostra. É daqui que o Orb abre: nada digitado ou vindo da IA vira comando.</summary>
public static class AppCatalog
{
    static readonly object Sync = new();
    static Task<IReadOnlyList<InstalledApp>>? _load;
    static long _at;
    static volatile IReadOnlyList<InstalledApp> _known = Array.Empty<InstalledApp>();

    /// <summary>A última lista lida, sem esperar.</summary>
    public static IReadOnlyList<InstalledApp> Known => _known;

    /// <summary>Lê a lista (uns décimos de segundo, fora da interface) e a guarda por 10 minutos.</summary>
    public static Task<IReadOnlyList<InstalledApp>> LoadAsync()
    {
        lock (Sync)
        {
            if (_load is { IsFaulted: false } && Environment.TickCount64 - _at < 600_000) return _load;
            _at = Environment.TickCount64;
            return _load = Read();
        }
    }

    // O Shell só responde numa thread STA.
    static Task<IReadOnlyList<InstalledApp>> Read()
    {
        var done = new TaskCompletionSource<IReadOnlyList<InstalledApp>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!)!;
                var found = new List<InstalledApp>();
                foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items())
                {
                    string name = item.Name, id = item.Path;
                    if (Usable(name, id)) found.Add(new(name, id));
                }
                done.SetResult(_known = found);
            }
            catch (Exception e) { Log.Write(e); done.SetResult(_known); }
        }) { IsBackground = true, Name = "TzOrbity.Apps" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    static readonly string[] Skip = { "uninstall", "desinstalar", "readme", "release notes", "documentation", "manual", "license" };

    /// <summary>Fora: desinstaladores, documentos e links de site que os instaladores deixam no menu.</summary>
    internal static bool Usable(string name, string id) => name.Length > 0 && id.Length > 0
        && !id.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !Skip.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase));

    /// <summary>O programa que melhor responde pelo nome dito: igual, começo igual, ou todas as palavras presentes.</summary>
    internal static InstalledApp? Find(IReadOnlyList<InstalledApp> apps, string said)
    {
        string want = OrbGrammar.Plain(said);
        if (want.Length < 2) return null;
        var named = apps.Select(a => (App: a, Name: OrbGrammar.Plain(a.Name))).OrderBy(a => a.Name.Length).ToList();
        var words = want.Split(' ');
        return named.FirstOrDefault(a => a.Name == want).App
            ?? named.FirstOrDefault(a => OrbGrammar.AppNames(a.App.Name).Any(n => OrbGrammar.Plain(n) == want)).App
            ?? named.FirstOrDefault(a => a.Name.StartsWith(want + " ", StringComparison.Ordinal)).App
            ?? named.FirstOrDefault(a => words.All(a.Name.Split(' ').Contains)).App;
    }

    public static void Open(InstalledApp app) =>
        Process.Start(new ProcessStartInfo(Native.Explorer) { ArgumentList = { "shell:AppsFolder\\" + app.Id } })?.Dispose();
}
