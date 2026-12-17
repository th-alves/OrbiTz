using System.Text.Json.Serialization;

namespace TzIsland;

public enum IslandStyle { Classic, Floating }
public enum IslandLook { LiquidGlass, DarkGlass, SolidBlack }
public enum IslandAnchor { TopCenter, TopLeft, TopRight, Custom }
public enum FullscreenMode { Hide, NoExpand, Keep }
public enum CollapseMode { Instant, Fast, Smooth }

/// <summary>Intensidade global do movimento (Etapa 7): os estilos viram presets sobre a mesma física.</summary>
public enum MotionIntensity { Discreet, Natural, Expressive }

public class ShortcutItem
{
    public string Name { get; set; } = "";
    public string Command { get; set; } = "";
    public string Args { get; set; } = "";
}

public class EndpointItem
{
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
}

/// <summary>Todas as preferências do usuário. Persistidas em %AppData%\TzIsland\settings.json.</summary>
public class AppSettings
{
    // Aparência
    public IslandStyle Style { get; set; } = IslandStyle.Classic;
    public IslandLook Look { get; set; } = IslandLook.SolidBlack;
    public double ExpandedWidth { get; set; } = 760;
    public double ExpandedHeight { get; set; } = 356;
    public double CollapsedWidth { get; set; } = 150;
    public double CollapsedHeight { get; set; } = 36;
    /// <summary>Configurações &gt; Aparência: largura e altura editadas separadamente (em vez do controle proporcional).</summary>
    public bool ManualSize { get; set; }
    public double Opacity { get; set; } = 0.85;     // transparência do vidro (0.3 a 1)
    public double BlurAmount { get; set; } = 36;    // desfoque do vidro (0 desliga)
    public bool Animations { get; set; } = true;
    /// <summary>Animações valem quando o usuário quer E o Windows não pediu movimento reduzido.</summary>
    [JsonIgnore] public bool Animate => Animations && !SystemMotion.Reduced;
    public IslandAnim IslandAnim { get; set; } = IslandAnim.Fluid;
    /// <summary>Halo de sombra em volta da ilha (a região da janela cresce e o halo é click-through).</summary>
    public bool WindowShadow { get; set; } = true;
    /// <summary>Discreto / Natural / Expressivo — escala amplitude, defasagem e firmeza das molas.</summary>
    public MotionIntensity MotionIntensity { get; set; } = MotionIntensity.Natural;
    public bool MediaBlurBackground { get; set; } = true;
    /// <summary>Mídia: mostra a capa inteira (Uniform) em vez de preencher a coluna cortando retrato/ultrawide.</summary>
    public bool CoverContain { get; set; }
    /// <summary>Espelho: inverte a imagem na horizontal (padrão, como um espelho de verdade).</summary>
    public bool MirrorFlip { get; set; } = true;

    // Posição
    public IslandAnchor Anchor { get; set; } = IslandAnchor.TopCenter;
    public double CustomX { get; set; }             // centro X absoluto, em pixels
    public double CustomY { get; set; }             // topo, em pixels
    public int Monitor { get; set; } = PrimaryScreenIndex();   // padrão: monitor principal (só vale para quem ainda não tem settings.json)
    static int PrimaryScreenIndex()
    {
        try { return Math.Max(0, Array.FindIndex(System.Windows.Forms.Screen.AllScreens, s => s.Primary)); }
        catch { return 0; }
    }

    // Comportamento
    // Padrão novo: só clique. O hover estava abrindo a ilha mesmo com "clicar" ligado e atrapalhava os gestos da ilha recolhida.
    public bool ExpandOnHover { get; set; } = false;
    public bool ExpandOnClick { get; set; } = true;
    /// <summary>Cartão de boas-vindas do Início: some para sempre depois do primeiro "Entendi".</summary>
    public bool WelcomeDone { get; set; }
    /// <summary>Versão do arquivo de configurações (usada para migrar valores antigos uma única vez).</summary>
    public int SettingsVersion { get; set; }

    // Ilha recolhida: gestos, downloads e agenda
    public bool CollapsedGestures { get; set; } = true;      // rolar = volume · botão do meio = play/pause · arrastar de lado = trocar faixa
    public bool ShowDownloadProgress { get; set; } = true;
    public int AgendaAlertMinutes { get; set; } = 10;        // 0 = não avisar

    // Mídia
    public bool LyricsEnabled { get; set; } = true;          // busca letras na internet (LRCLIB) quando a página de Mídia está aberta
    public bool DynamicCoverColor { get; set; } = true;

    // Área de transferência
    public int ClipboardMax { get; set; } = 40;

    // Não perturbar
    public bool FocusDnd { get; set; } = true;
    /// <summary>Não perturbar ligado à mão (pela paleta ou por `--dnd on`), fora do Pomodoro.</summary>
    public bool ManualDnd { get; set; }

    // Energia e dados
    /// <summary>Em bateria fraca (menos de 20%) ou com a economia do Windows, espaça o tique e suspende clima/calendário.</summary>
    public bool AutoEco { get; set; } = true;
    /// <summary>Um backup automático por dia em %AppData%\TzIsland\backups (mantém os 7 últimos).</summary>
    public bool AutoBackup { get; set; } = true;

    // Atualizações (GitHub Releases)
    public bool UpdateCheckEnabled { get; set; } = true;
    public int UpdateHours { get; set; } = 6;
    public string UpdateNotifiedTag { get; set; } = "";
    /// <summary>Versão que abriu o app por último (gravada a cada abertura): revela que acabou de atualizar ou de voltar.</summary>
    public string LastRunVersion { get; set; } = "";
    /// <summary>Versão que abriu o app antes da atual (destino do botão "Voltar").</summary>
    public string PreviousVersion { get; set; } = "";
    /// <summary>Versão da qual o usuário voltou: não é oferecida de novo (senão a volta seria desfeita na próxima verificação).</summary>
    public string UpdateHoldVersion { get; set; } = "";

    // Sons
    public bool SoundsEnabled { get; set; } = true;
    public double SoundVolume { get; set; } = 0.35;
    public bool AllowDrag { get; set; }   // padrão: ilha travada; o usuário libera em Configurações > Posicionamento
    public int HoverDelayMs { get; set; } = 140;
    public int CollapseDelayMs { get; set; } = 250;          // espera depois que o mouse sai da ilha
    public double IdleCollapseSeconds { get; set; } = 8;     // recolhe se o mouse ficar parado em cima (0 = nunca)
    public CollapseMode CollapseSpeed { get; set; } = CollapseMode.Fast;
    public FullscreenMode Fullscreen { get; set; } = FullscreenMode.Hide;
    public bool StartWithWindows { get; set; }
    public bool ShowTrayIcon { get; set; } = true;
    public Dictionary<string, bool> Modules { get; set; } = new();
    /// <summary>Ordem dos itens na barra lateral da ilha (ids de Modules). Vazio = ordem padrão.</summary>
    public List<string> NavOrder { get; set; } = new();
    /// <summary>Ordem dos cartões da página Início (ids de HomeWidgets). Vazio = ordem padrão.</summary>
    public List<string> HomeOrder { get; set; } = new();
    /// <summary>Cartões do Início que o usuário escondeu (id =&gt; true). Ausente = aparece.</summary>
    public Dictionary<string, bool> HomeHidden { get; set; } = new();
    /// <summary>Posição dos cartões arrastáveis: seção ("home", "system") =&gt; ids em ordem ("home.clock"). Cartão fora de toda lista fica na seção de origem.</summary>
    public Dictionary<string, List<string>> CardOrder { get; set; } = new();

    // Ambientação
    public double AmbienceVolume { get; set; } = 0.7;
    public int AmbienceFadeMinutes { get; set; }                       // 0 = sem fade-out automático
    public Dictionary<string, double> AmbienceLevels { get; set; } = new();

    // Notificações
    public bool BannerEnabled { get; set; } = true;
    public double BannerSeconds { get; set; } = 4;
    public bool ListenWindowsNotifications { get; set; } = true;
    public bool NotificationPreview { get; set; } = true;

    // Foco
    public int FocusMinutes { get; set; } = 25;
    public int ShortBreakMinutes { get; set; } = 5;
    public int LongBreakMinutes { get; set; } = 15;
    public int SessionsBeforeLongBreak { get; set; } = 4;
    public int TimerMinutes { get; set; } = 10;
    public int TimerSeconds { get; set; }                // segundos extras do timer (0–59): 1m30s, 0m45s…
    public bool AutoStartNextPhase { get; set; }

    // Clima / agenda / integrações
    public string City { get; set; } = "São Paulo";
    public double Latitude { get; set; } = -23.55;
    public double Longitude { get; set; } = -46.63;
    public List<string> IcsUrls { get; set; } = new();
    public List<EndpointItem> Endpoints { get; set; } = new();
    public List<ShortcutItem> Shortcuts { get; set; } = new()
    {
        new() { Name = "Configurações", Command = "ms-settings:" },
        new() { Name = "Gerenciador de Tarefas", Command = "taskmgr" },
        new() { Name = "Calculadora", Command = "calc" },
        new() { Name = "Recorte de Tela", Command = "ms-screenclip:" },
        new() { Name = "Bloquear PC", Command = "rundll32.exe", Args = "user32.dll,LockWorkStation" },
        new() { Name = "Explorador", Command = "explorer.exe" },
    };

    // Arquivos
    public bool WatchDownloads { get; set; } = true;
    public bool WatchScreenshots { get; set; } = true;
    public string DownloadsPath { get; set; } = "";
    public string ScreenshotsPath { get; set; } = "";

    // Privacidade / voz / atalhos
    public bool MonitorMicrophone { get; set; } = true;
    /// <summary>Microfone em uso (chamada, reunião) liga o Não perturbar e segura os banners até o app soltar o microfone.</summary>
    public bool MicDnd { get; set; } = true;
    public string DictationLanguage { get; set; } = "pt-BR";
    public string DictationHotkey { get; set; } = "Ctrl+Alt+D";
    public string ToggleHotkey { get; set; } = "Ctrl+Alt+Space";
    /// <summary>Atalho global da captura rápida (nova nota sem abrir a ilha por inteiro). Vazio desliga.</summary>
    public string CaptureHotkey { get; set; } = "Ctrl+Alt+N";
    /// <summary>Rotinas salvas, uma por linha: "Nome = dnd on; page focus". Viram comandos na paleta (Ctrl+K).</summary>
    public string Routines { get; set; } = "Foco = dnd on; timer 25m start; page focus";
    public string LastCameraId { get; set; } = "";

    public bool IsOn(string module) => !Modules.TryGetValue(module, out var v) || v;
}

/// <summary>
/// O que mudou nas configurações. Serve para não reconstruir a interface inteira (nem matar animações)
/// quando o usuário só arrasta um slider.
/// </summary>
[Flags]
public enum SettingsChange
{
    None = 0,
    Look = 1,        // vidro, opacidade, desfoque
    Layout = 2,      // tamanhos, posição, monitor, estilo da ilha
    Motion = 4,      // animações, estilo de animação, velocidade de recolher
    Modules = 8,     // módulos, ordem da barra, cartões do Início
    Behavior = 16,   // abrir ao clicar/passar, atalhos, tela cheia, bandeja
    All = ~0
}

public static class Settings
{
    public static AppSettings Current { get; private set; } = new();
    public static event Action? Changed;
    /// <summary>Versão tipada de <see cref="Changed"/>: quem precisa de precisão assina esta.</summary>
    public static event Action<SettingsChange>? ChangedKind;
    /// <summary>Pede à ilha para abrir e fechar sozinha, para o usuário ver o estilo de animação escolhido.</summary>
    public static event Action? PreviewAnimation;
    public static void RequestPreview() => PreviewAnimation?.Invoke();
    public static string DataDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TzIsland");

    public static readonly JsonSerializerOptions JsonOpt = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    static string FilePath => Path.Combine(DataDir, "settings.json");
    static System.Threading.Timer? _timer;
    // A gravação adiada e o Flush podem se cruzar (thread do timer × thread da interface): dois WriteAllText no
    // mesmo arquivo ao mesmo tempo deixariam um JSON pela metade.
    static readonly object WriteGate = new();

    /// <param name="safe">
    /// Modo seguro: ignora o arquivo e começa dos padrões, guardando o original como `settings.bad.json`.
    /// É o que evita que um ajuste quebrado tranque o app fora das Configurações (ver <see cref="BootGuard"/>).
    /// </param>
    public static void Load(bool safe = false)
    {
        Directory.CreateDirectory(DataDir);
        try
        {
            if (File.Exists(FilePath))
            {
                if (safe)
                {
                    try { File.Copy(FilePath, Path.Combine(DataDir, "settings.bad.json"), true); }
                    catch (Exception e) { Log.Write("settings backup: " + e.Message); }
                    Current = new();
                }
                else Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOpt) ?? new();
            }
        }
        catch (Exception e) { Log.Write(e); }
        if (Current.SettingsVersion < 1)
        {
            // v2.4: quem já usava "Expandir ao clicar" não quer que o hover continue abrindo a ilha.
            if (Current.ExpandOnClick) Current.ExpandOnHover = false;
            if (!Current.ExpandOnClick && !Current.ExpandOnHover) Current.ExpandOnClick = true;
            Current.SettingsVersion = 1;
            Save();
        }
        if (Current.SettingsVersion < 3)
        {
            // Redesign "Dark Luxury": o painel passou a seguir a composição da referência
            // (relógio + clima | sistema na linha 1; player | controles na linha 2). A nova grade depende dessa
            // ordem, então ela é aplicada uma única vez; depois disso arrastar cartões continua mandando.
            Current.HomeOrder = new List<string> { "clock", "weather", "system", "nowplaying", "sound", "battery", "agenda" };
            Current.SettingsVersion = 3;
            Save();
        }
        if (Current.SettingsVersion < 4)
        {
            // A composição da referência usa duas linhas de cartões altos e a barra como cápsula flutuante: com
            // 356 DIP de altura a grade do Início ficava cortada. Também é o formato flutuante (com respiro acima
            // da ilha), que é o da imagem. Uma vez só: depois disso quem manda é Aparência (tamanho e formato).
            if (!Current.ManualSize)
            {
                Current.ExpandedHeight = Math.Max(Current.ExpandedHeight, 430);
                Current.Style = IslandStyle.Floating;
            }
            Current.SettingsVersion = 4;
            Save();
        }
        if (Current.SettingsVersion < 5)
        {
            // v3.10: ferramentas de medição antigas gravaram "media": false nos ajustes. Repara uma vez,
            // devolvendo a página Mídia a quem foi afetado; desligar de novo é em Configurações > Módulos.
            if (Current.Modules.TryGetValue("media", out var media) && !media)
            {
                Current.Modules["media"] = true;
                Log.Write("ajustes: módulo Mídia religado (reparo de versão)");
            }
            Current.SettingsVersion = 5;
            Save();
        }
        // Piso do controle proporcional (86% do padrão). Quem já tinha um tamanho menor salvo abria a ilha com o
        // conteúdo cortado e um slider marcando 86% enquanto a ilha continuava pequena.
        if (!Current.ManualSize)
        {
            Current.ExpandedWidth = Math.Max(Current.ExpandedWidth, 760 * 0.86);
            Current.ExpandedHeight = Math.Max(Current.ExpandedHeight, 356 * 0.86);
        }
        // Posição livre fora de todas as telas (monitor desconectado, coordenada antiga): a âncora NÃO é desfeita.
        // O Place já encaixa a ilha na área do monitor (FitIsland), então ela aparece na borda da tela mais próxima e
        // a coordenada original fica guardada. Desfazer a âncora aqui e gravar no próximo Save era o que apagava a
        // escolha do usuário — e é o que acontece quando a lista de monitores chega incompleta, o que é comum logo
        // depois de uma atualização (o app reinicia em segundos).
        try { Current.Monitor = Math.Clamp(Current.Monitor, 0, Math.Max(0, System.Windows.Forms.Screen.AllScreens.Length - 1)); }
        catch (Exception e) { Log.Write(e); }
        // Itens que ainda não existem na ordem salva entram no fim, na ordem padrão (módulos novos aparecem para todo mundo).
        var known = Current.NavOrder.Where(id => Modules.All.Any(m => m.Id == id)).Distinct().ToList();
        known.AddRange(Modules.All.Select(m => m.Id).Where(id => !known.Contains(id)));
        Current.NavOrder = known;
        var home = Current.HomeOrder.Where(id => HomeWidgets.All.Any(w => w.Id == id)).Distinct().ToList();
        home.AddRange(HomeWidgets.All.Select(w => w.Id).Where(id => !home.Contains(id)));
        Current.HomeOrder = home;
        Current.CardOrder ??= new();
        // A ordem do Início está no arquivo duas vezes (HomeOrder e CardOrder["home"]) e só a primeira era
        // normalizada aqui. Um arquivo gravado com as duas metades diferentes — por outra versão, por um reset, ou
        // por outro processo salvando entre duas aberturas — deixava a lista de Configurações e a grade contando
        // coisas diferentes. Reconciliar antes de qualquer tela existir faz as duas nascerem iguais.
        CardCatalog.SyncHomeNatives();
        if (string.IsNullOrWhiteSpace(Current.DownloadsPath))
            Current.DownloadsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (string.IsNullOrWhiteSpace(Current.ScreenshotsPath))
            Current.ScreenshotsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
    }

    /// <summary>Chame depois de alterar qualquer valor: salva (com debounce) e avisa a interface.</summary>
    public static void Apply(SettingsChange kind = SettingsChange.All)
    {
        ChangedKind?.Invoke(kind);
        Changed?.Invoke();
        Save();
    }

    /// <summary>
    /// Sessão de ferramenta (--bench, --doctor, --shot): os ajustes valem só em memória e nunca vão para o disco.
    /// Sem isso, um --no-media ou --size de medição ficava gravado e desligava a mídia do usuário.
    /// </summary>
    public static bool Ephemeral { get; set; }

    /// <summary>Só grava em disco (com debounce), sem avisar a interface — para ajustes que não mudam o layout.</summary>
    public static void Save()
    {
        if (Ephemeral) return;
        _timer?.Dispose();
        _timer = new System.Threading.Timer(_ =>
        {
            try { lock (WriteGate) File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, JsonOpt)); }
            catch (Exception e) { Log.Write(e); }
        }, null, 400, System.Threading.Timeout.Infinite);
    }

    /// <summary>
    /// Grava agora, sem esperar o adiamento de <see cref="Save"/>. A posição da ilha e a saída do app não podem
    /// depender de o processo continuar vivo mais 400 ms: mover a ilha e fechar em seguida (uma atualização
    /// reinicia o app na hora) deixava o arquivo com a posição antiga e a ilha voltava para o lugar anterior.
    /// </summary>
    public static void Flush()
    {
        if (Ephemeral) return;
        _timer?.Dispose(); _timer = null;
        try { lock (WriteGate) File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, JsonOpt)); }
        catch (Exception e) { Log.Write(e); }
    }

    public static void Reset()
    {
        // Antes: Current = new(); Load(); — o Load() relia o settings.json do disco e desfazia o reset.
        try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch (Exception e) { Log.Write(e); }
        Current = new();
        Load();
        Apply();
    }

    public static void WipeData()
    {
        // O cofre dos fixados e os PNGs não são arquivos .json: antes o nome era montado como
        // "clipboard.bin" + ".json", então o arquivo real nunca era apagado e o "apagar dados"
        // deixava o cofre DPAPI e as imagens em clips\ no disco.
        try { File.Delete(Path.Combine(DataDir, "clipboard.bin")); } catch { }
        try { var clips = Path.Combine(DataDir, "clips"); if (Directory.Exists(clips)) Directory.Delete(clips, true); } catch { }
        // Sem limpar a memória, o próximo fixar/desafixar regravaria o cofre com os itens antigos.
        try { Svc.Clipboard.Items.Clear(); } catch { }
        foreach (var n in new[] { "notes.json", "tasks.json", "events.json", "tray.json", "water.json", "clipboard.json" })
        {
            try { File.Delete(Path.Combine(DataDir, n)); } catch { }
        }
    }
}

/// <summary>Persistência simples em JSON, com gravação adiada.</summary>
public sealed class JsonStore<T> where T : new()
{
    readonly string _path;
    readonly object _lock = new();
    System.Threading.Timer? _timer;
    string _pending = "";
    public T Data { get; private set; }

    public JsonStore(string name)
    {
        _path = Path.Combine(Settings.DataDir, name + ".json");
        Data = new T();
        try
        {
            if (File.Exists(_path))
                Data = JsonSerializer.Deserialize<T>(File.ReadAllText(_path), Settings.JsonOpt) ?? new T();
        }
        catch (Exception e) { Log.Write(e); }
    }

    public void Save()
    {
        lock (_lock)
        {
            _pending = JsonSerializer.Serialize(Data, Settings.JsonOpt);
            _timer?.Dispose();
            _timer = new System.Threading.Timer(_ =>
            {
                try { lock (_lock) File.WriteAllText(_path, _pending); }
                catch (Exception e) { Log.Write(e); }
            }, null, 500, System.Threading.Timeout.Infinite);
        }
    }
}

public static class Log
{
    // Rotação: um app sempre-ligado enchia o log.txt por semanas, e cada evento pagava uma escrita
    // crescente. ~1 MB, mantendo log.txt + log.1.txt + log.2.txt (3 arquivos).
    const long MaxBytes = 1_000_000;
    static readonly object Gate = new();
    static long _size = -1;

    public static void Write(object? o)
    {
        try
        {
            string path = Path.Combine(Settings.DataDir, "log.txt");
            string line = $"[{DateTime.Now:s}] {o}\n";
            lock (Gate)
            {
                if (_size < 0) _size = File.Exists(path) ? new FileInfo(path).Length : 0;
                if (_size >= MaxBytes) { Rotate(path); _size = 0; }
                File.AppendAllText(path, line);
                _size += line.Length;
            }
        }
        catch { }
        // Exceção também vira sinal visível: Configurações → Diagnóstico (antes ficava só no txt).
        if (o is Exception ex) Diagnostics.Record(ex);
    }

    /// <summary>log.txt → log.1.txt → log.2.txt. Público para o teste de rotação.</summary>
    public static void Rotate(string path)
    {
        try
        {
            string second = path + ".2";
            if (File.Exists(second)) File.Delete(second);
            string first = path + ".1";
            if (File.Exists(first)) File.Move(first, second, true);
            if (File.Exists(path)) File.Move(path, first, true);
        }
        catch { }
    }
}

public record ModuleInfo(string Id, string Glyph, string Title);

/// <summary>
/// As regras de ordem das listas arrastáveis (barra da ilha e cartões do Início). Ficam num lugar só para a
/// matemática do índice existir uma vez.
/// </summary>
public static class Ordering
{
    /// <summary>Ordem efetiva: a salva, sem ids desconhecidos nem repetidos, completada com os que faltam no padrão.</summary>
    public static List<string> Resolve(IEnumerable<string>? saved, IEnumerable<string> defaults)
    {
        var all = defaults.ToList();
        if (saved == null) return all;
        var list = saved.Where(all.Contains).Distinct().ToList();
        if (list.Count == 0) return all;
        list.AddRange(all.Where(id => !list.Contains(id)));
        return list;
    }

    /// <summary>Troca o item com o vizinho (delta ±1). Nulo quando o movimento não muda nada.</summary>
    public static List<string>? Swap(IEnumerable<string> order, string id, int delta)
    {
        var list = order.ToList();
        int i = list.IndexOf(id), j = i + delta;
        if (i < 0 || j < 0 || j >= list.Count) return null;
        (list[i], list[j]) = (list[j], list[i]);
        return list;
    }

    /// <summary>
    /// Move o item para a posição final <paramref name="index"/> da lista atual (com o próprio item dentro). Tirar o
    /// item desloca o alvo uma casa para a esquerda quando ele estava antes — sem isso, "depois do último" caía no
    /// fim errado. Nulo quando nada muda.
    /// </summary>
    public static List<string>? MoveTo(IEnumerable<string> order, string id, int index)
    {
        var list = order.ToList();
        int i = list.IndexOf(id);
        if (i < 0) return null;
        index = Math.Clamp(index, 0, list.Count);
        if (index > i) index--;
        if (index == i) return null;
        list.RemoveAt(i); list.Insert(index, id);
        return list;
    }
}

public static class Modules
{
    public static readonly ModuleInfo[] All =
    {
        new("home", "\uE80F", "Início"),
        new("media", "\uE8D6", "Mídia"),
        new("focus", "\uE916", "Foco"),
        new("ambience", "\uE995", "Ambientação"),
        new("inbox", "\uE715", "Inbox"),
        new("productivity", "\uE70F", "Produtividade"),
        new("clipboard", "\uE77F", "Área de transferência"),
        new("mixer", "\uE767", "Mixer de volume"),
        new("system", "\uE772", "Sistema"),
        new("files", "\uE8B7", "Arquivos"),
        new("ai", "AI", "Agentes de IA"),
        new("mirror", "\uE722", "Mirror"),
        new("dictation", "\uE720", "Ditado"),
    };

    public static string Title(string id) => All.FirstOrDefault(m => m.Id == id)?.Title ?? id;

    /// <summary>Ids na ordem escolhida pelo usuário (Configurações &gt; Módulos).</summary>
    public static IEnumerable<string> Order() => Ordering.Resolve(Settings.Current.NavOrder, All.Select(m => m.Id));

    public static void Move(string id, int delta)
    {
        if (Ordering.Swap(Order(), id, delta) is not { } list) return;
        Commit(list);
    }

    /// <summary>Move o módulo para uma posição final da barra (arrastar em Configurações &gt; Módulos).</summary>
    public static void MoveTo(string id, int index)
    {
        if (Ordering.MoveTo(Order(), id, index) is not { } list) return;
        Commit(list);
    }

    /// <summary>Grava a ordem inteira: arrastar, menu e o Desfazer passam todos por aqui.</summary>
    public static void Commit(IEnumerable<string> order)
    {
        Settings.Current.NavOrder = order.ToList();
        Settings.Apply(SettingsChange.Modules);
    }
}

/// <summary>Cartões da página Início, que o usuário liga, desliga e reordena (Configurações &gt; Módulos).</summary>
public static class HomeWidgets
{
    public static readonly (string Id, string Title)[] All =
    {
        // Ordem padrão do painel: composição da referência (relógio + clima | sistema; player | controles).
        // Relógio e clima são um cartão só, como na foto.
        ("clock", "Relógio e clima"),
        ("system", "Sistema"),
        ("nowplaying", "Tocando agora"),
        ("sound", "Controles"),
        ("battery", "Bateria"),
        ("agenda", "Agenda"),
    };

    public static string Title(string id) => All.FirstOrDefault(w => w.Id == id).Title ?? id;

    /// <summary>O cartão aparece no Início? (ausente em HomeHidden = sim)</summary>
    public static bool IsOn(string id) => !Settings.Current.HomeHidden.TryGetValue(id, out var hidden) || !hidden;

    public static IEnumerable<string> Order() => Ordering.Resolve(Settings.Current.HomeOrder, All.Select(w => w.Id));

    public static void Move(string id, int delta)
    {
        if (Ordering.Swap(Order(), id, delta) is not { } list) return;
        Commit(list);
    }

    /// <summary>Move o cartão para uma posição da ordem (arrastar em Configurações &gt; Módulos &gt; Cartões da página Início).</summary>
    public static void MoveTo(string id, int index)
    {
        if (Ordering.MoveTo(Order(), id, index) is not { } list) return;
        Commit(list);
    }

    /// <summary>
    /// Grava a ordem inteira e reescreve junto a ordem dos cartões nativos na seção Início. É o único caminho de
    /// escrita: com a gravação espalhada era possível a lista de Configurações dizer uma ordem e a grade mostrar outra.
    /// </summary>
    public static void Commit(IEnumerable<string> order)
    {
        Settings.Current.HomeOrder = order.ToList();
        CardCatalog.SyncHomeNatives();
        Settings.Apply(SettingsChange.Modules);
    }


    /// <summary>Seção onde o cartão está hoje ("home" = a grade do Início), para a lista não mentir sobre ele.</summary>
    public static string Section(string id) => CardCatalog.HostOf("home." + id);
}

public class InboxItem
{
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string Source { get; set; } = "";
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTime Time { get; set; } = DateTime.Now;
    public bool Important { get; set; }
    /// <summary>Ação ao tocar no banner (ex.: "update"); vazio = abrir o Inbox.</summary>
    public string Action { get; set; } = "";
}

/// <summary>Barramento central: qualquer módulo publica notificações e eventos de agentes aqui.</summary>
public static class Hub
{
    public static ObservableCollection<InboxItem> Inbox { get; } = new();
    public static event Action<InboxItem>? Banner;
    public static event Action<AgentEvent>? AgentEventRaised;

    // ---- Não perturbar (Pomodoro ou chamada): enquanto está ligado os banners ficam retidos; as notificações continuam indo para o Inbox.
    static readonly List<InboxItem> _held = new();
    static bool _dndWas;

    /// <summary>
    /// A regra do Não perturbar, sem tocar em serviço: manual (`--dnd on`, paleta), foco do Pomodoro ou
    /// microfone em uso (chamada, reunião). É pura para dar para testar no runner.
    /// </summary>
    public static bool DndRule(bool manual, bool focusDnd, bool pomoFocus, bool micDnd, bool micInUse)
        => manual || (focusDnd && pomoFocus) || (micDnd && micInUse);

    /// <summary>true quando alguma das regras do <see cref="DndRule"/> está valendo agora.</summary>
    public static bool DndActive => DndRule(Settings.Current.ManualDnd, Settings.Current.FocusDnd,
        Svc.Focus.Pomo.Running && Svc.Focus.Pomo.Phase == FocusPhase.Focus, Settings.Current.MicDnd, Svc.Audio.MicInUse);
    public static int HeldCount => _held.Count;
    public static event Action? HeldChanged;

    public static void Notify(string source, string title, string text, bool important = false, bool banner = true, bool bypassDnd = false)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var it = new InboxItem { Source = source, Title = title, Text = text, Important = important, Action = source == "Atualização" && title.StartsWith("Nova versão") ? "update" : "" };
            Inbox.Insert(0, it);
            while (Inbox.Count > 200) Inbox.RemoveAt(Inbox.Count - 1);
            if (!banner || !Settings.Current.BannerEnabled) return;
            if (!bypassDnd && source != "Bateria" && DndActive)   // bateria crítica nunca fica retida
             { _held.Add(it); _dndWas = true; HeldChanged?.Invoke(); return; }
            SoundFx.Alarm();
            Banner?.Invoke(it);
        });
    }

    /// <summary>
    /// Chamado a cada mudança que mexe no Não perturbar (foco, microfone, manual): se ele acabou, entrega o
    /// resumo do que chegou. Ligar é só marcar: nada é entregue.
    /// </summary>
    public static void EvaluateDnd()
    {
        bool now = DndActive;
        if (_dndWas && !now) { var held = TakeHeld(); if (held.Count > 0) Banner?.Invoke(Summary(held)); }
        _dndWas = now;
    }

    /// <summary>Esvazia a fila de retidos (usado quando o próprio aviso de fim de foco vai carregar o resumo).</summary>
    public static List<InboxItem> TakeHeld()
    {
        var l = _held.ToList(); _held.Clear(); _dndWas = DndActive;
        if (l.Count > 0) HeldChanged?.Invoke();
        return l;
    }

    public static InboxItem Summary(List<InboxItem> held)
    {
        var names = held.Select(h => h.Source).Where(x => x.Length > 0).GroupBy(x => x).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
        string who = names.Count switch { 0 => "", 1 => names[0], 2 => $"{names[0]} e {names[1]}", _ => $"{names[0]}, {names[1]} e mais {names.Count - 2}" };
        return new InboxItem
        {
            Source = "Não perturbar",
            Title = held.Count == 1 ? "1 notificação esperando" : $"{held.Count} notificações esperando",
            Text = who.Length > 0 ? $"{who} — toque para abrir o Inbox" : "Toque para abrir o Inbox",
            Important = true
        };
    }

    public static void HandleIpc(IpcMessage m)
    {
        switch (m.Type)
        {
            case "notify":
                Notify("Mensagem", m.Title ?? "", m.Text ?? "");
                break;
            case "agent":
                if (!string.IsNullOrWhiteSpace(m.Agent))
                    AgentEventRaised?.Invoke(new AgentEvent(m.Agent!.ToLowerInvariant(), m.State, m.Text, m.Progress, m.UsageSession, m.UsageWeekly));
                break;
            // ---- Controle local (scripts, AutoHotkey, Stream Deck, atalhos do Windows)
            case "timer":
            {
                // m.Value chega em SEGUNDOS da CLI (--timer 90s = 1:30). Dividir e arredondar perdia a parte
                // certa: 90 s viravam 2:30 e 45 s viravam 1:45. O total é decomposto em minutos + segundos.
                int total = (int)Math.Round(m.Value ?? 1500);
                Svc.Focus.TimerSet(total / 60, total % 60);
                if (m.Mode is null or "start") Svc.Focus.Timer.Start();
                else if (m.Mode == "pause") Svc.Focus.Timer.Pause();
                else if (m.Mode == "stop") Svc.Focus.TimerReset();
                IslandWindow.Instance?.OpenPage("focus");
                break;
            }
            case "volume":
            {
                double v = m.Value ?? 0.4;
                if (m.Mode is "up" or "down")
                    v = Svc.Audio.Volume + (m.Mode == "up" ? v : -v);
                Svc.Audio.Volume = (float)Math.Clamp(v, 0, 1);
                break;
            }
            case "mute":
                Svc.Audio.Muted = m.Mode == "off" ? false : m.Mode == "on" ? true : !Svc.Audio.Muted;
                break;
            case "dnd":
            {
                bool on = m.Mode switch { "on" => true, "off" => false, _ => !Settings.Current.ManualDnd };
                Settings.Current.ManualDnd = on;
                Settings.Save();
                EvaluateDnd();
                Notify("Não perturbar", on ? "Ativado" : "Desativado", on ? "Os banners ficam retidos até você desligar." : "Banners voltam a aparecer.", false, true, true);
                break;
            }
            case "page":
                if (!string.IsNullOrWhiteSpace(m.Mode)) IslandWindow.Instance?.OpenPage(m.Mode!);
                break;
            case "routine":
                RunRoutine(m.Mode);
                break;
            case "media":
                switch (m.Mode)
                {
                    case "next": Svc.Media.Next(); break;
                    case "prev": Svc.Media.Prev(); break;
                    case "play": if (!Svc.Media.Playing) Svc.Media.PlayPause(); break;
                    case "pause": if (Svc.Media.Playing) Svc.Media.PlayPause(); break;
                    default: Svc.Media.PlayPause(); break;
                }
                break;
        }
    }

    /// <summary>Roda uma rotina: nome salvo em Configurações → Atalhos, ou os passos escritos na hora.</summary>
    public static void RunRoutine(string? text)
    {
        var steps = Routine.Resolve(text, Settings.Current.Routines);
        if (steps.Count == 0)
        {
            Notify("Rotina", "Nada para executar", "Escreva comandos como \"dnd on; page focus\".", true, true, true);
            return;
        }
        foreach (var s in steps) HandleIpc(s);
    }
}
