using System.Reflection;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace TzOrbity;

/// <summary>
/// Atualizações via Velopack (pacotes gerados por `vpk pack` e publicados como Releases no GitHub).
/// O app baixa o pacote em segundo plano e o aplica ao reiniciar; a troca de arquivos é feita pelo Update.exe
/// do Velopack (não depende mais do Inno Setup). Em modo de desenvolvimento (`dotnet run`) não há instalação.
/// </summary>
public sealed class UpdateService
{
    // Repositório de onde saem os Releases (público; privado funciona com token em TZORBITY_GH_TOKEN)
    // O repositório já mudou de nome: as versões antigas chegam aqui pelo redirecionamento do GitHub.
    public const string RepoUrl = "https://github.com/th-alves/TzOrbity";
    static string? Token() => Environment.GetEnvironmentVariable("TZORBITY_GH_TOKEN") is { Length: > 0 } token ? token : null;
    // Id do `vpk pack -u`: é o prefixo dos pacotes (<id>-3.4.0-full.nupkg).
    const string PackId = Rebrand.InstallId;
    const string Channel = "win";

    readonly DispatcherTimer _t = new();
    readonly DispatcherTimer _first = new() { Interval = TimeSpan.FromSeconds(25) };
    bool _started;
    volatile bool _stopped;
    UpdateManager? _mgr;
    UpdateInfo? _pending;
    /// <summary>Pacote escolhido para aplicar no fechamento: a atualização pendente ou o pacote da versão anterior.</summary>
    VelopackAsset? _apply;
    bool _busy, _installing;

    public static Version Current => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
    public static string CurrentText => $"{Current.Major}.{Current.Minor}.{Math.Max(0, Current.Build)}";

    /// <summary>
    /// Data do executável em execução. É o que distingue duas builds publicadas com o mesmo número — o caso
    /// que deixou a tela dizendo "3.8.2" sem as correções da 3.8.2.
    /// </summary>
    public static DateTime? BuildDate
    {
        get
        {
            try
            {
                var path = Environment.ProcessPath;
                return string.IsNullOrEmpty(path) ? null : File.GetLastWriteTime(path);
            }
            catch { return null; }
        }
    }

    /// <summary>Quando foi a última verificação de atualização nesta sessão (null = ainda não verificou).</summary>
    public DateTime? LastCheck { get; private set; }

    /// <summary>False em `dotnet run` (sem instalação Velopack).</summary>
    public bool IsInstalled { get; private set; }
    public bool Available { get; private set; }
    public string LatestTag { get; private set; } = "";
    public string PageUrl { get; private set; } = RepoUrl + "/releases";
    public string Notes { get; private set; } = "";
    /// <summary>Texto de estado para a tela de Configurações.</summary>
    public string Status { get; private set; } = "";
    public event Action? Changed;

    /// <summary>Destino do "Voltar para a versão anterior"; null quando não há uma anterior mais antiga registrada.</summary>
    public string? RollbackVersion
        => IsInstalled ? UpdatePlan.RollbackTarget(Settings.Current.PreviousVersion, CurrentText) : null;

    public void Start()
    {
        if (_started || _stopped) return;
        _started = true;
        NoteRun();
        if (Packaged.Is) { SetStatus("As atualizações chegam pela Microsoft Store."); return; }
        try
        {
            // AllowVersionDowngrade: um release pode ser retirado publicando-se a versão boa como mais
            // recente; sem esta opção o app instalado ignoraria a versão menor e ninguém voltaria.
            _mgr = new UpdateManager(
                new GithubSource(RepoUrl, Token(), false),
                new UpdateOptions { AllowVersionDowngrade = true });
            IsInstalled = _mgr.IsInstalled;
            if (!IsInstalled) { SetStatus("Modo desenvolvimento (sem instalação Velopack) — atualizações só na versão instalada."); return; }
            if (_mgr.UpdatePendingRestart is { } p) SetStatus($"Atualização {p.Version} baixada: será aplicada ao reiniciar o app.");
        }
        catch (Exception e) { Log.Write("update init: " + e.Message); SetStatus("Velopack não inicializou: " + e.Message); return; }

        _t.Tick += OnTick;
        ApplyInterval();
        // primeira verificação logo depois da abertura (sem competir com a inicialização)
        _first.Tick += OnFirstTick;
        _first.Start();
    }

    async void OnTick(object? sender, EventArgs e) => await CheckAsync(false);

    async void OnFirstTick(object? sender, EventArgs e)
    {
        _first.Stop();
        await CheckAsync(false);
    }

    public void Stop()
    {
        if (!_started || _stopped) return;
        _stopped = true;
        _t.Stop();
        _first.Stop();
        _t.Tick -= OnTick;
        _first.Tick -= OnFirstTick;
    }

    /// <summary>
    /// Guarda a versão que abriu agora. É o que revela "acabei de atualizar" (e dá ao "Voltar" um destino
    /// que existe de verdade) — sem isso o app não sabia de onde tinha vindo.
    /// </summary>
    void NoteRun()
    {
        var cur = CurrentText;
        bool same = Settings.Current.LastRunVersion == cur, noted = Settings.Current.NewsSeen.Length > 0;
        News.Start(Settings.Current.LastRunVersion, cur);
        if (same) { if (!noted) Settings.Save(); return; }
        if (Settings.Current.LastRunVersion.Length > 0) Settings.Current.PreviousVersion = Settings.Current.LastRunVersion;
        Settings.Current.LastRunVersion = cur;
        Settings.Save();
    }

    /// <summary>Modo jogo: nenhuma verificação de atualização em segundo plano enquanto durar.</summary>
    public void SuspendBackground() { _suspended = true; _first.Stop(); _t.Stop(); }
    public void ResumeBackground() { _suspended = false; ApplyInterval(); }
    bool _suspended;

    public void ApplyInterval()
    {
        _t.Stop();
        // Os Ajustes chamam isto a qualquer hora: não pode religar o relógio em modo jogo nem sem instalação.
        if (_stopped || _suspended || !IsInstalled || !Settings.Current.UpdateCheckEnabled) return;
        _t.Interval = TimeSpan.FromHours(Math.Clamp(Settings.Current.UpdateHours, 1, 72));
        _t.Start();
    }

    public async Task CheckAsync(bool manual)
    {
        if (_stopped || _busy) return;
        if (!manual && !Settings.Current.UpdateCheckEnabled) return;
        if (_mgr is not { IsInstalled: true } mgr) { if (manual) SetStatus("Modo desenvolvimento (sem instalação Velopack) — nada a atualizar."); return; }

        _busy = true;
        if (manual) SetStatus("Verificando…");
        try
        {
            var info = await mgr.CheckForUpdatesAsync();
            if (info == null) { Available = false; _pending = null; SetStatus($"Você está na versão mais recente ({CurrentText})."); return; }

            var tag = info.TargetFullRelease.Version.ToString();
            if (info.IsDowngrade)
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
                if (!await UpdatePlan.WithdrawnAsync(http, UpdatePlan.FeedUrl(RepoUrl, Channel, CurrentText)))
                {
                    Log.Write($"update: lista do GitHub ainda na {tag}; a {CurrentText} segue publicada");
                    Available = false; _pending = null;
                    SetStatus($"Você está na versão mais recente ({CurrentText}).");
                    return;
                }
            }

            // O usuário voltou desta versão de propósito: oferecê-la de novo desfaria a volta no minuto seguinte.
            if (UpdatePlan.IsHeld(tag, Settings.Current.UpdateHoldVersion))
            {
                Available = false; _pending = null;
                SetStatus($"Atualizações pausadas: você voltou da versão {Settings.Current.UpdateHoldVersion}. Use \"Retomar atualizações\" para voltar a receber novidades.");
                return;
            }

            // Antes de baixar: um pacote sem o selo de quem publica nem chega à pasta de onde o Velopack aplica.
            UpdateSeal.Package? seal = null;
            if (UpdateKeys.All.Length > 0)
            {
                var full = info.TargetFullRelease;
                seal = await SealAsync(tag);
                if (seal == null || seal.FileName != full.FileName || !string.Equals(seal.Sha256, full.SHA256, StringComparison.OrdinalIgnoreCase))
                {
                    Log.Write($"update: a {tag} não tem um selo válido");
                    Available = false; _pending = null;
                    SetStatus($"A versão {tag} não tem a assinatura do TzOrbity e não foi baixada.");
                    return;
                }
            }

            Available = true; _pending = null; LatestTag = tag;       // só fica pronta para aplicar depois de baixar
            Notes = (info.TargetFullRelease.NotesMarkdown ?? "").Trim();
            if (Notes.Length > 400) Notes = Notes[..400] + "…";
            SetStatus(info.IsDowngrade
                ? $"A versão {CurrentText} foi retirada: voltando para a {tag}."
                : $"Nova versão disponível: {tag} (você está na {CurrentText}).");

            // Baixa já em segundo plano; aplicar é no próximo reinício (ou em "Atualizar agora")
            SetStatus($"Baixando {tag}…");
            await mgr.DownloadUpdatesAsync(info, p => { if (p % 10 == 0) SetStatus($"Baixando {tag}… {p}%"); });

            if (seal != null) await CheckSealAsync(seal);
            _pending = info;

            // Chegou uma versão mais nova que a fixada: a pausa cumpriu o papel e sai do caminho.
            if (Settings.Current.UpdateHoldVersion.Length > 0 && !UpdatePlan.IsHeld(tag, Settings.Current.UpdateHoldVersion))
            {
                Settings.Current.UpdateHoldVersion = "";
                Settings.Save();
            }

            SetStatus(info.IsDowngrade ? $"Versão {tag} baixada: aplique em \"Atualizar agora\"." : $"Versão {tag} baixada: aplique em \"Atualizar agora\" ou ao fechar o app.");

            if (Settings.Current.UpdateNotifiedTag != tag)
            {
                Settings.Current.UpdateNotifiedTag = tag; Settings.Save();
                Hub.Notify("Atualização", info.IsDowngrade ? $"Voltando para a versão {tag}" : $"Nova versão {tag} disponível",
                    info.IsDowngrade ? "Toque para voltar agora" : "Toque para atualizar o TzOrbity agora", true, bypassDnd: true, action: "update");
            }
        }
        catch (Exception e)
        {
            Log.Write("update: " + e.Message);
            SetStatus(e is InvalidDataException ? $"O pacote da versão {LatestTag} não confere com a assinatura do TzOrbity e foi apagado."
                : Available && _pending == null ? $"A versão {LatestTag} não terminou de baixar (sem conexão?). Tente de novo."
                : "Não foi possível verificar (sem conexão?).");
        }
        finally { _busy = false; LastCheck = DateTime.Now; if (!_stopped) Changed?.Invoke(); }
    }

    /// <summary>O selo publicado com aquela versão; null = não há, ou não foi feito com a nossa chave. Sem conexão, lança.</summary>
    static async Task<UpdateSeal.Package?> SealAsync(string version)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 64 << 10 };
        using var answer = await http.GetAsync($"{RepoUrl}/releases/download/v{version}/{UpdateSeal.FileName}");
        if (answer.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        string json = await answer.EnsureSuccessStatusCode().Content.ReadAsStringAsync();
        var seal = UpdateSeal.Open(json, UpdateKeys.All, PackId, version);
        // Junto do pacote, para a próxima abertura conferir sem internet (UpdateSeal.Clean).
        if (seal != null && VelopackLocator.Current.PackagesDir is { Length: > 0 } dir) AtomicFile.Write(Path.Combine(dir, UpdateSeal.FileName), System.Text.Encoding.UTF8.GetBytes(json));
        return seal;
    }

    /// <summary>O pacote que ficou na pasta, também o remontado a partir de um delta, é o do selo? Se não for, sai de lá: seria aplicado na abertura.</summary>
    static async Task CheckSealAsync(UpdateSeal.Package seal)
    {
        string file = Path.Combine(VelopackLocator.Current.PackagesDir ?? "", Path.GetFileName(seal.FileName));
        string? content = null;
        try { content = await Task.Run(() => UpdateSeal.ContentOf(file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("update: " + e.Message); }
        if (content == seal.Content) return;
        File.Delete(file);
        throw new InvalidDataException("o pacote baixado não é o do selo");
    }

    void SetStatus(string s) { Status = s; if (!_stopped) Changed?.Invoke(); }

    /// <summary>Botão "Atualizar agora": encerra o app e deixa o Velopack aplicar e reabrir.</summary>
    public async Task InstallAsync()
    {
        if (_mgr is not { IsInstalled: true }) { OpenPage(); return; }
        if (_installing) return;
        _installing = true;
        try
        {
            // Um download em curso termina primeiro: fechar o app no meio dele não aplicaria nada.
            while (_busy && !_stopped) await Task.Delay(300);
            if (_pending == null && !_stopped) await CheckAsync(true);
            if (_pending == null || _stopped) return;
            Hub.Notify("Atualização", $"Aplicando {LatestTag}…", "O TzOrbity vai reiniciar sozinho.", false, bypassDnd: true);
            if (Application.Current is App app) app.RestartForUpdate = true;
            Application.Current.Shutdown();
        }
        catch (Exception e)
        {
            Log.Write("update install: " + e.Message);
            Hub.Notify("Atualização", "Falha ao aplicar a atualização", "Abrindo a página do Release.", true, bypassDnd: true);
            OpenPage();
        }
        finally { _installing = false; }
    }

    /// <summary>
    /// "Voltar para a versão anterior": baixa o pacote cheio daquela versão, deixa-o na pasta de pacotes do
    /// Velopack e aplica no fechamento. O Velopack não oferece isso pela fonte (o feed só aponta para a mais
    /// recente), então o pacote vem direto do Release da versão anterior.
    /// </summary>
    public async Task RollbackAsync()
    {
        if (_mgr is not { IsInstalled: true }) { SetStatus("Modo desenvolvimento (sem instalação Velopack) — não há versão para onde voltar."); return; }
        var target = RollbackVersion;
        if (target == null) { SetStatus("Não há versão anterior registrada para voltar."); return; }
        if (_busy) return;

        _busy = true;
        string? partial = null;
        try
        {
            var dir = VelopackLocator.Current.PackagesDir;
            if (string.IsNullOrEmpty(dir)) throw new InvalidOperationException("pasta de pacotes indisponível");
            Directory.CreateDirectory(dir);

            // O nome do arquivo vira o nome do pacote dentro do Velopack (VelopackAsset.FileName), então o
            // download acontece na pasta temporária já com o nome definitivo: um .nupkg pela metade nunca
            // aparece na pasta de pacotes, onde a próxima abertura poderia tentar aplicá-lo.
            var name = UpdatePlan.PackageName(PackId, target);
            partial = Path.Combine(Path.GetTempPath(), "TzOrbity-rollback", name);
            Directory.CreateDirectory(Path.GetDirectoryName(partial)!);
            var url = UpdatePlan.PackageUrl(RepoUrl, PackId, target);
            SetStatus($"Baixando a versão {target}…");

            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) })
            using (var src = await http.GetStreamAsync(url))
            using (var dst = File.Create(partial))
            {
                var buffer = new byte[81920];
                long read, total = 0; var lastMb = 0L;
                while ((read = await src.ReadAsync(buffer)) > 0)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, (int)read));
                    total += read;
                    if (total / (10L << 20) != lastMb) { lastMb = total / (10L << 20); SetStatus($"Baixando a versão {target}… {lastMb * 10} MB"); }
                }
            }

            // Confere o que chegou antes de trocar arquivos: um download truncado deixaria o app sem versão para abrir.
            var asset = await VelopackAsset.FromNupkgGenerateChecksumAsync(partial);
            if (!string.Equals(asset.PackageId, PackId, StringComparison.OrdinalIgnoreCase) ||
                !UpdatePlan.TryParse(target, out var wanted) ||
                !UpdatePlan.TryParse(asset.Version.ToString(), out var got) || got != wanted)
                throw new InvalidDataException($"o pacote baixado é {asset.PackageId} {asset.Version}, não {PackId} {target}");

            // Integridade: o arquivo tem de ser exatamente o que aquele Release publica. Este pacote é aplicado
            // sobre a instalação; confiar só no TLS deixaria um proxy com CA própria reescrever o que chega.
            SetStatus($"Conferindo a versão {target}…");
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(1) })
            {
                var feed = await http.GetStringAsync(UpdatePlan.FeedUrl(RepoUrl, Channel, target));
                if (!UpdatePlan.TryPickFullAsset(feed, PackId, target, out var published))
                    throw new InvalidDataException("o Release daquela versão não publica o pacote cheio");
                if (published.Size > 0 && asset.Size != published.Size)
                    throw new InvalidDataException($"o pacote tem {asset.Size} bytes, o Release diz {published.Size}");
                if (!UpdatePlan.Matches(published, asset.SHA256, asset.SHA1))
                    throw new InvalidDataException("o checksum do pacote não bate com o do Release");
            }
            if (UpdateKeys.All.Length > 0 && UpdateSeal.Needed(target, UpdateKeys.LastWithout)
                && (await SealAsync(target) is not { } seal || !string.Equals(seal.Sha256, asset.SHA256, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("aquela versão não tem a assinatura do TzOrbity");

            var final = Path.Combine(dir, name);
            File.Move(partial, final, true);
            partial = null;

            // SetAutoApplyOnStartup aplica o pacote mais novo da pasta: o desta versão, ou o de uma já baixada, desfaria a
            // volta na abertura seguinte. Se um deles não sair, é melhor não voltar.
            foreach (string old in UpdatePlan.Leftovers(Directory.EnumerateFiles(dir), name).ToList()) File.Delete(old);

            Settings.Current.UpdateHoldVersion = CurrentText;
            Settings.Save();
            // Com um nome anterior, aquela versão lê os ajustes de outra pasta.
            if (Rebrand.DirFor(wanted) is var dataDir && !Settings.DataDir.Equals(dataDir, StringComparison.OrdinalIgnoreCase))
                Rebrand.HoldUpdates(dataDir, CurrentText);

            _apply = asset;
            _pending = null;
            Hub.Notify("Atualização", $"Voltando para a versão {target}", "O TzOrbity vai reiniciar sozinho.", false, bypassDnd: true);
            if (Application.Current is App app) app.RestartForUpdate = true;
            Application.Current.Shutdown();
        }
        catch (Exception e)
        {
            Log.Write("update rollback: " + e.Message);
            SetStatus("Não foi possível voltar de versão (sem conexão?).");
            if (partial is not null) { try { File.Delete(partial); } catch { } }
            OpenPage();
        }
        finally { _busy = false; }
    }

    /// <summary>"Retomar atualizações": solta a versão de onde o usuário voltou e verifica de novo.</summary>
    public void ResumeUpdates()
    {
        if (Settings.Current.UpdateHoldVersion.Length == 0) return;
        Settings.Current.UpdateHoldVersion = "";
        Settings.Save();
        // A verificação é assíncrona: sem esta frase a tela continuava dizendo "Atualizações pausadas…" e o clique
        // parecia não ter feito nada.
        SetStatus("Atualizações retomadas — verificando…");
        _ = CheckAsync(true);
    }

    /// <summary>Chamado no OnExit: a troca de arquivos acontece depois que o app fecha.</summary>
    public void ApplyAndRestart()
    {
        try
        {
            if (_mgr == null) return;
            var asset = _apply ?? _pending?.TargetFullRelease;
            if (asset != null && !PrepareData(asset.Version.ToString(), rollback: _apply != null)) return;
            _mgr.ApplyUpdatesAndRestart(asset);
        }
        catch (Exception e) { Log.Write("update apply: " + e.Message); }
    }

    /// <summary>Uma versão que não lê os arquivos cifrados os recebe abertos. false = não deu: não troque de versão.</summary>
    static bool PrepareData(string target, bool rollback)
    {
        if (!UpdatePlan.NeedsPlainData(target)) return true;
        // Com um nome anterior, aquela versão lê de outra pasta.
        string[] dirs = UpdatePlan.TryParse(target, out var version) ? [Settings.DataDir, Rebrand.DirFor(version)] : [Settings.DataDir];
        // Uma importação à espera do reinício está cifrada e a outra versão a recusaria: entra agora.
        bool applied = false;
        try { applied = Backup.ApplyPending(Settings.DataDir) > 0; }
        catch (Exception e) { Log.Write("importação pendente antes de trocar de versão: " + e.Message); }
        // Os ajustes importados não trazem a pausa, e a versão antiga baixaria esta de novo.
        if (applied && rollback) Rebrand.HoldUpdates(Settings.DataDir, CurrentText);
        if (AtRest.OpenAll(dirs))
        {
            foreach (string dir in dirs) Backup.OpenOldBackups(Path.Combine(dir, "backups"));
            return true;
        }
        // A pausa gravada pela volta não vale mais: a pessoa continua onde estava.
        // Direto no arquivo: os ajustes que acabaram de ser importados não podem ser trocados pelos da memória.
        if (rollback) Rebrand.HoldUpdates(Settings.DataDir, "");
        MessageBox.Show($"Não consegui preparar os seus dados para a versão {target}, que não lê os arquivos cifrados.\n\n"
            + $"Nada foi alterado: o TzOrbity continua na versão {CurrentText}. Abra o app de novo.", "TzOrbity");
        return false;
    }

    public void OpenPage()
    {
        try { Process.Start(new ProcessStartInfo(PageUrl) { UseShellExecute = true }); } catch (Exception e) { Log.Write(e); }
    }
}
