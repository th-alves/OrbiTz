using System.IO.Compression;
using System.Text;

namespace TzOrbity;

/// <summary>
/// Backup dos dados locais (ajustes, notas, tarefas, água, clipboard fixado) em um .zip.
/// Há três saídas: local (dados cifrados pela conta do Windows, só abre nela), portátil (legível, para outro PC) e com
/// senha (o portátil cifrado, ver <see cref="BackupLock"/>).
/// Três lacunas fechadas: um backup automático diário (ninguém lembra de exportar), um manifest
/// com a versão do esquema (importar um backup antigo num formato novo precisa avisar, não falhar
/// no meio) e a recusa de entradas com caminho relativo (zip é entrada não confiável).
/// </summary>
public static class Backup
{
    /// <summary>Versão do FORMATO do backup portátil. Suba junto quando o formato dos arquivos mudar.</summary>
    public const int SchemaVersion = 2;
    /// <summary>Entradas cifradas (backup local e agendado): uma versão anterior recusa por "versão incompatível".</summary>
    internal const int LocalSchemaVersion = 3;
    const string ManifestName = "manifest.json";
    const int KeepAuto = 7;
    /// <summary>Subpasta das imagens fixadas (mesmo nome usado por ClipboardService).</summary>
    const string ClipsDir = "clips";

    public sealed record Manifest(int Schema, string App, string Version, DateTime CreatedUtc, int Files, string[] Names);

    /// <summary>Resultado da última operação de backup. A UI mostra isso ao usuário.</summary>
    public static string? LastMessage { get; private set; }

    /// <summary>Exporta com diálogo, com o zip fora da UI. Devolve o caminho ("" se cancelado ou falhou). Chame na thread da UI.</summary>
    public static async Task<string> ExportAsync(bool portable)
    {
        LastMessage = null;
        if (AskExportPath(portable) is not { } file) return "";
        try
        {
            Settings.FlushAll();
            if (!portable) ClipboardService.WaitForImages();
            await Task.Run(() => ExportTo(file, portable: portable));
            LastMessage = Saved(file, portable);
            return file;
        }
        catch (Exception e) { Log.Write(e); LastMessage = "Falha ao exportar: " + e.Message; return ""; }
    }

    /// <summary>Exporta o backup portátil cifrado com uma senha. Devolve o caminho ("" se cancelado ou falhou). Chame na thread da UI.</summary>
    public static async Task<string> ExportProtectedAsync(string password)
    {
        LastMessage = null;
        try
        {
            CheckLength(password);
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Exportar backup do TzOrbity com senha",
                Filter = "Backup do TzOrbity com senha (*.tzbackup)|*.tzbackup",
                FileName = $"TzOrbity-com-senha-{DateTime.Now:yyyy-MM-dd}.tzbackup"
            };
            if (dlg.ShowDialog() != true) return "";
            string file = dlg.FileName;
            Settings.FlushAll();
            await Task.Run(() => ExportProtectedTo(file, password));
            LastMessage = $"Backup com senha salvo ({Path.GetFileName(file)}). Sem a senha, não há como abrir.";
            return file;
        }
        catch (Exception e) { Log.Write(e); LastMessage = "Falha ao exportar: " + e.Message; return ""; }
    }

    static void CheckLength(string password)
    {
        if (BackupLock.Problem(password) is { } problem) throw new ArgumentException(problem);
    }

    /// <summary>O zip legível só existe na memória: no disco, só o cifrado.</summary>
    internal static void ExportProtectedTo(string path, string password, string? dataDir = null)
    {
        CheckLength(password);
        string dir = dataDir ?? Settings.DataDir;
        RefuseDataFile(path, dir);
        using var buffer = new MemoryStream();
        CreateArchive(buffer, dir, portable: true);
        byte[] plain = buffer.ToArray();
        using (var zip = new ZipArchive(new MemoryStream(plain, false), ZipArchiveMode.Read)) Validate(zip);
        byte[] locked = BackupLock.Close(plain, password);
        // Só grava depois de provar que dá para abrir de volta.
        if (!BackupLock.Open(locked, password).AsSpan().SequenceEqual(plain)) throw new InvalidDataException("O backup cifrado não conferiu.");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(locked);
                stream.Flush(true);
            }
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    static string Saved(string file, bool portable)
        => $"Backup {(portable ? "portátil" : "local")} salvo ({Path.GetFileName(file)}).";

    static string? AskExportPath(bool portable)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = portable ? "Exportar backup portátil do TzOrbity" : "Exportar backup local do TzOrbity",
            Filter = "Backup do TzOrbity (*.zip)|*.zip",
            FileName = $"TzOrbity-{(portable ? "portatil" : "local")}-{DateTime.Now:yyyy-MM-dd}.zip"
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    /// <summary>Entradas com subpasta aceitas na importação: só PNGs soltos de clips\ (nada de outras pastas).</summary>
    static bool AllowedEntry(string rel)
    {
        var parts = rel.Split('/');
        return parts.Length == 2
            && parts[0].Equals(ClipsDir, StringComparison.OrdinalIgnoreCase)
            && parts[1].Length > 0
            && Path.GetExtension(parts[1]).Equals(".png", StringComparison.OrdinalIgnoreCase);
    }

    static readonly Dictionary<string, Type> Models = new(StringComparer.OrdinalIgnoreCase)
    {
        ["settings.json"] = typeof(AppSettings), ["notes.json"] = typeof(List<Note>),
        ["tasks.json"] = typeof(List<TaskItem>), ["events.json"] = typeof(List<CalEvent>),
        ["water.json"] = typeof(WaterData), [ContactsStore.FileName] = typeof(List<Contact>), ["tray.json"] = typeof(List<TrayFile>),
        ["focus-history.json"] = typeof(FocusLog), ["clipboard.json"] = typeof(List<ClipItem>)
    };

    static bool Allowed(string name) => Models.ContainsKey(name) ||
        name.Equals("clipboard.bin", StringComparison.OrdinalIgnoreCase) ||
        (AllowedEntry(name) && name[6..^4].Length > 0 &&
         name[6..^4].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'));

    static bool HasRecoveryCopy(string name) => Models.ContainsKey(name) &&
        !name.Equals("clipboard.json", StringComparison.OrdinalIgnoreCase);

    static bool IsClipboardEntry(string name) => name.Equals("clipboard.bin", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("clipboard.json", StringComparison.OrdinalIgnoreCase) || AllowedEntry(name);

    static void RefuseDataFile(string target, string dir)
    {
        if (Path.GetFullPath(target).Equals(Path.GetFullPath(Path.Combine(dir, Path.GetFileName(target))), StringComparison.OrdinalIgnoreCase)
            && Allowed(Path.GetFileName(target))) throw new IOException("Escolha outro arquivo para o backup.");
    }

    public static void ExportTo(string zipPath, string? dataDir = null, bool portable = false)
    {
        string dir = dataDir ?? Settings.DataDir;
        RefuseDataFile(zipPath, dir);
        string temp = zipPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                CreateArchive(stream, dir, portable);
            using (var stream = File.Open(temp, FileMode.Open, FileAccess.ReadWrite))
            {
                stream.Flush(true);
                using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
                Validate(archive);
            }
            File.Move(temp, zipPath, true);
        }
        finally { File.Delete(temp); }
    }

    static void CreateArchive(Stream destination, string dir, bool portable)
    {
        if (!portable) ClipboardService.WaitForReprotect();     // imagens antigas sendo cifradas
        var files = Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir).Select(Path.GetFileName)
                .Where(n => n != null && Allowed(n) && (!portable || !IsClipboardEntry(n))).Select(n => n!).ToList()
            : new List<string>();
        // As imagens dos fixados ficam em clips\ (fora da raiz). Sem elas, restaurar o cofre deixa
        // itens de imagem apontando para PNGs inexistentes, que a carga descarta em silêncio.
        if (!portable && Directory.Exists(Path.Combine(dir, ClipsDir)))
            files.AddRange(Directory.EnumerateFiles(Path.Combine(dir, ClipsDir), "*.png")
                .Select(p => ClipsDir + "/" + Path.GetFileName(p)));

        using var zip = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
        WriteManifest(zip, files.ToArray(), portable ? SchemaVersion : LocalSchemaVersion);
        void Add(string name)
        {
            string path = Path.Combine(dir, name.Replace('/', Path.DirectorySeparatorChar));
            byte[]? content = null;
            if (AtRest.Covers(name))
            {
                byte[] stored = File.ReadAllBytes(path), readable;
                // Um arquivo que não abre aqui viraria um backup que não restaura: melhor falhar agora.
                try { readable = AtRest.Open(stored); }
                catch (LockedDataException e) { throw new IOException($"{name} não abre nesta conta do Windows, ou está danificado.", e); }
                content = portable ? readable : AtRest.Close(name, stored);
            }
            else if (name.Equals("settings.json", StringComparison.OrdinalIgnoreCase))
                content = portable ? Portable(path) : SealLinks(File.ReadAllBytes(path));
            if (content == null) zip.CreateEntryFromFile(path, name, CompressionLevel.Optimal);
            else
            {
                using var output = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
                output.Write(content);
            }
        }
        // A trava só cobre os dados, que são pequenos. Com as imagens dentro dela, mexer num ajuste durante a
        // exportação travava a janela até o zip acabar.
        lock (Settings.WriteGate)
            foreach (var name in files.Where(n => !n.Contains('/'))) Add(name);
        foreach (var name in files.Where(n => n.Contains('/'))) Add(name);
    }

    /// <summary>Os ajustes com os links de calendário abertos: cifrados, não serviriam em outro PC. null = nada a trocar.</summary>
    static byte[]? Portable(string path)
    {
        try
        {
            var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllBytes(path));
            if (json?[nameof(AppSettings.IcsUrls)] is not System.Text.Json.Nodes.JsonArray { Count: > 0 } links) return null;
            for (int i = 0; i < links.Count; i++)
                if (links[i]?.GetValueKind() == JsonValueKind.String) links[i] = SealedList.Open(links[i]!.GetValue<string>());
            return Encoding.UTF8.GetBytes(json.ToJsonString(Settings.JsonOpt));
        }
        catch (JsonException) { return null; }
    }

    sealed class Links
    {
        [System.Text.Json.Serialization.JsonConverter(typeof(SealedList))] public List<string> IcsUrls { get; set; } = new();
    }

    /// <summary>Os ajustes com os links de calendário cifrados. Sem link legível (ou sem JSON), devolve o mesmo array.</summary>
    static byte[] SealLinks(byte[] bytes)
    {
        try
        {
            if (System.Text.Json.Nodes.JsonNode.Parse(new MemoryStream(bytes, false)) is not System.Text.Json.Nodes.JsonObject json
                || json[nameof(AppSettings.IcsUrls)] is not System.Text.Json.Nodes.JsonArray links
                || !links.Any(l => l?.GetValueKind() == JsonValueKind.String && l.GetValue<string>() is { Length: > 0 } url && !SealedList.Locked(url)))
                return bytes;
            var read = json.Deserialize<Links>(Settings.JsonOpt)!;
            json[nameof(AppSettings.IcsUrls)] = JsonSerializer.SerializeToNode(read, Settings.JsonOpt)![nameof(Links.IcsUrls)]!.DeepClone();
            return Encoding.UTF8.GetBytes(json.ToJsonString(Settings.JsonOpt));
        }
        catch (JsonException) { return bytes; }
    }

    // Backups feitos antes da troca de nome continuam valendo.
    static bool IsThisApp(string? app) => app == Rebrand.Name || Rebrand.OldNames.Contains(app);

    static void WriteManifest(ZipArchive zip, string[] names, int schema)
    {
        // Manifest primeiro: um leitor sabe o que esperar antes de extrair qualquer coisa.
        var manifest = new Manifest(schema, Rebrand.Name, Version(), DateTime.UtcNow, names.Length, names);
        using var w = new StreamWriter(zip.CreateEntry(ManifestName, CompressionLevel.Optimal).Open(), Encoding.UTF8);
        w.Write(JsonSerializer.Serialize(manifest, Settings.JsonOpt));
    }

    static string Version()
    {
        try { return typeof(Backup).Assembly.GetName().Version?.ToString(3) ?? "?"; }
        catch { return "?"; }
    }

    /// <summary>Importa com diálogo. Devolve quantos arquivos entraram (0 se cancelado/falhou).</summary>
    public static int Import(bool withoutClipboard = false, Func<bool, string?>? askPassword = null)
    {
        LastMessage = null;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = withoutClipboard ? "Importar dados do TzOrbity sem itens fixados" : "Importar dados do TzOrbity",
            Filter = "Backup do TzOrbity (*.zip;*.tzbackup)|*.zip;*.tzbackup"
        };
        if (dlg.ShowDialog() != true) return 0;
        try { return StageRestore(dlg.FileName, Settings.DataDir, withoutClipboard, Ask, askPassword: askPassword); }
        catch (Exception e) { Log.Write(e); LastMessage = "Falha ao importar: " + e.Message; return 0; }
    }

    const int AskLines = 12;

    /// <summary>true = trazer tudo; false = manter os itens deste PC; null = não importar. O padrão é o seguro.</summary>
    static bool? Ask(List<string> lines)
    {
        string list = BackupReview.Short(lines, AskLines);
        return MessageBox.Show(
            "Este backup traz itens que podem abrir programas ou mandar dados para fora deste computador:\n\n" + list
            + "\n\nAceite só se o backup for seu.\n\nSim: trazer tudo.\nNão: importar o resto e manter estes itens como estão neste PC.\nCancelar: não importar.",
            "Importar backup do TzOrbity", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.No) switch
        {
            MessageBoxResult.Yes => true,
            MessageBoxResult.No => false,
            _ => null
        };
    }

    const string Pending = "restore.pending.zip";
    const string Journal = "restore.journal";
    const long MaxSize = 256L << 20;

    static Dictionary<string, ZipArchiveEntry> Validate(ZipArchive zip, bool withoutClipboard = false)
    {
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        if (zip.Entries.Count > 2048) throw new InvalidDataException("Excesso de entradas.");
        foreach (var e in zip.Entries)
        {
            if (e.Length > (64L << 20) || (total += e.Length) > MaxSize ||
                !entries.TryAdd(e.FullName.Replace('\\', '/'), e))
                throw new InvalidDataException("Tamanho excessivo ou arquivo duplicado.");
        }
        if (entries.Remove(ManifestName, out var entry))
        {
            using var input = entry.Open();
            var m = JsonSerializer.Deserialize<Manifest>(input, Settings.JsonOpt);
            if (!IsThisApp(m?.App) || m == null || m.Schema is < 1 or > LocalSchemaVersion ||
                m.Files != entries.Count || m.Names?.Length != m.Files ||
                !entries.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(m.Names))
                throw new InvalidDataException("Manifesto inválido ou versão incompatível.");
        }
        foreach (var (name, file) in entries.ToArray())
        {
            if (!Allowed(name) || (withoutClipboard && IsClipboardEntry(name))) { entries.Remove(name); continue; }
            if (!Models.TryGetValue(name, out var type)) continue;
            using var stream = new MemoryStream(Unsealed(name, ReadBytes(file)), false);
            var value = JsonSerializer.Deserialize(stream, type, Settings.JsonOpt);
            if (value == null || value is AppSettings { Modules: null } or AppSettings { HomeOrder: null }
                or AppSettings { NavOrder: null } || value is System.Collections.IList items && items.Contains(null)
                || value is AppSettings settings && settings.CardOrder?.Values.Any(section => section == null
                    || section.Any(id => id == null || !id.Contains('.'))) == true
                || value is List<TaskItem> tasks && tasks.Any(task => task.Priority is < 0 or > 2))
                throw new InvalidDataException($"Conteúdo inválido em {name}.");
        }
        if (entries.TryGetValue("clipboard.bin", out var vault))
        {
            var clips = JsonSerializer.Deserialize<List<ClipItem>>(UnprotectClipboardEntry(ReadBytes(vault)), Settings.JsonOpt)
                ?? throw new InvalidDataException("Cofre de fixados inválido.");
            foreach (var clip in clips.Where(c => c.Kind == ClipKind.Image))
            {
                if (!Guid.TryParseExact(clip.Id, "N", out _) || !entries.TryGetValue($"clips/{clip.Id}.png", out var png))
                    throw new InvalidDataException("Imagem fixada ausente.");
            }
        }
        foreach (var png in entries.Where(pair => AllowedEntry(pair.Key)).Select(pair => pair.Value))
        {
                byte[] bytes = ReadBytes(png);
                ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
                if (!bytes.AsSpan().StartsWith(signature)) bytes = UnprotectClipboardEntry(bytes);
                if (!bytes.AsSpan().StartsWith(signature))
                    throw new InvalidDataException("Imagem fixada inválida.");
                using var pngStream = new MemoryStream(bytes);
                var decoder = new PngBitmapDecoder(pngStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                if (decoder.Frames.Count == 0) throw new InvalidDataException("Imagem fixada vazia.");
        }
        return entries;
    }

    static byte[] Unsealed(string name, byte[] bytes)
    {
        if (!AtRest.Covers(name)) return bytes;
        try { return AtRest.Open(bytes); }
        catch (LockedDataException e)
        {
            throw new InvalidDataException("O backup local só abre na conta do Windows que o criou (ou está danificado). Use um backup portátil ou com senha.", e);
        }
    }

    static byte[] UnprotectClipboardEntry(byte[] bytes)
    {
        try { return Dpapi.Unprotect(bytes); }
        catch (InvalidOperationException e)
        {
            throw new InvalidDataException("Não foi possível abrir os itens fixados. O backup pode pertencer a outro perfil do Windows ou estar danificado. Use “Importar sem fixados…” para restaurar os demais dados.", e);
        }
    }

    static byte[] ReadBytes(ZipArchiveEntry file)
    {
        using var input = file.Open();
        var bytes = new byte[checked((int)file.Length)];
        input.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>O zip que espera o reinício: o que é sensível entra cifrado.</summary>
    static void Rewrite(Dictionary<string, ZipArchiveEntry> entries, Stream destination, Dictionary<string, byte[]>? changed = null)
    {
        using var zip = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
        WriteManifest(zip, entries.Keys.ToArray(), LocalSchemaVersion);
        foreach (var (name, entry) in entries)
        {
            using var output = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
            byte[]? bytes = changed?.GetValueOrDefault(name);
            if (AtRest.Covers(name)) output.Write(AtRest.Close(name, bytes ?? ReadBytes(entry)));
            else if (name.Equals("settings.json", StringComparison.OrdinalIgnoreCase)) output.Write(SealLinks(bytes ?? ReadBytes(entry)));
            else
            {
                using var input = entry.Open();
                input.CopyTo(output);
            }
        }
    }

    // A sessão atual ainda pode gravar seus dados. Só a próxima instância aplica o ZIP.
    /// <param name="trustAll">false = atalhos, endereços, IA, pastas em rede, contatos e permissões ficam como neste PC.</param>
    public static int StageRestore(string zipPath, string dir, bool withoutClipboard = false, bool trustAll = false)
        => StageRestore(zipPath, dir, withoutClipboard, _ => trustAll);

    /// <param name="decide">Chamado só quando há o que perguntar (ver <see cref="BackupReview"/>).</param>
    /// <param name="current">Ajustes deste PC; nulo = os da sessão ou os gravados em <paramref name="dir"/>.</param>
    /// <param name="askPassword">Senha de um backup protegido (true = a anterior não abriu); devolve nulo para desistir.</param>
    internal static int StageRestore(string zipPath, string dir, bool withoutClipboard, Func<List<string>, bool?> decide,
        AppSettings? current = null, Func<bool, string?>? askPassword = null)
    {
        Directory.CreateDirectory(dir);
        string temp = Path.Combine(dir, Pending + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            // Lido uma vez só: trocar o arquivo escolhido depois da pergunta não muda nada.
            byte[] data;
            using (var source = File.OpenRead(zipPath))
            {
                if (source.Length > MaxSize + (1 << 20)) throw new InvalidDataException("Backup muito grande.");
                data = new byte[source.Length];
                source.ReadExactly(data);
            }
            if (BackupLock.Is(data))
            {
                if (Unlock(data, askPassword) is not { } opened) { LastMessage = "Importação cancelada."; return 0; }
                data = opened;
            }
            // Sem os fixados, o manifesto e os dados gerais são conferidos sem abrir nenhuma entrada do cofre.
            using var zip = new ZipArchive(new MemoryStream(data, false), ZipArchiveMode.Read);
            var entries = Validate(zip, withoutClipboard);
            int count = entries.Count;
            if (count == 0) throw new InvalidDataException(withoutClipboard ? "Nenhum dado disponível sem os itens fixados." : "Nenhum dado reconhecido.");
            var (lines, safe, always) = Review(entries, dir, current);
            var changed = always;
            string note = "";
            if (lines.Count > 0)
            {
                if (decide(lines) is not { } all) { LastMessage = "Importação cancelada."; return 0; }
                if (all) note = " Veio tudo, inclusive os itens do aviso.";
                else
                {
                    changed = safe;
                    note = " Os itens do aviso ficam como estão neste computador.";
                }
            }
            if (always.Count > 0)
            {
                foreach (var (name, bytes) in always) changed.TryAdd(name, bytes);
                note += " Os calendários do backup foram cifrados em outra conta do Windows e não abrem aqui: ficaram os deste computador.";
            }
            // Sempre regravado: o que fica esperando no disco não leva dados legíveis.
            using (var dest = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                Rewrite(entries, dest, changed);
                dest.Flush(true);
            }
            File.Move(temp, Path.Combine(dir, Pending), true);
            LastMessage = $"Restauração agendada ({count} arquivo(s)). Reinicie para aplicar." + note;
            if (withoutClipboard) LastMessage += " Os itens fixados deste computador serão mantidos.";
            return count;
        }
        catch (Exception e) { LastMessage = "Backup recusado: " + e.Message; return 0; }
        finally { DeleteTemp(temp); }
    }

    /// <summary>O zip de um backup com senha, só na memória. Nulo = a pessoa desistiu.</summary>
    static byte[]? Unlock(byte[] file, Func<bool, string?>? askPassword)
    {
        if (askPassword == null) throw new InvalidDataException("Este backup tem senha.");
        for (bool again = false; askPassword(again) is { } password; again = true)
            try { return BackupLock.Open(file, password); }
            catch (WrongPasswordException) { }
        return null;
    }

    /// <summary>O que perguntar, o conteúdo que entra no lugar se a resposta for não e o que é trocado mesmo com um sim.</summary>
    static (List<string> Lines, Dictionary<string, byte[]> Safe, Dictionary<string, byte[]> Always) Review(Dictionary<string, ZipArchiveEntry> entries, string dir, AppSettings? current)
    {
        bool live = Path.GetFullPath(dir).Equals(Path.GetFullPath(Settings.DataDir), StringComparison.OrdinalIgnoreCase);
        // A bandeja e os contatos gravam com atraso: conclui antes de comparar com o disco.
        if (live) try { Settings.FlushAll(); } catch (Exception e) { Log.Write(e); }
        current ??= live ? Settings.Current : Local<AppSettings>(dir, "settings.json");

        T? Incoming<T>(string name) where T : class
        {
            if (!entries.TryGetValue(name, out var entry)) return null;
            using var stream = new MemoryStream(Unsealed(name, ReadBytes(entry)), false);
            return JsonSerializer.Deserialize<T>(stream, Settings.JsonOpt);
        }
        var settings = Incoming<AppSettings>("settings.json");
        var files = Incoming<List<TrayFile>>("tray.json");
        var people = Incoming<List<Contact>>(ContactsStore.FileName);
        var tray = Local<List<TrayFile>>(dir, "tray.json");
        var contacts = Local<List<Contact>>(dir, ContactsStore.FileName);

        var lines = new List<string>();
        var safe = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var always = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        // Só o arquivo que tem algo a perguntar é regravado; os outros entram byte a byte.
        void Add<T>(string name, List<string> found, Func<T> replacement)
        {
            if (found.Count == 0) return;
            lines.AddRange(found);
            safe[name] = JsonSerializer.SerializeToUtf8Bytes(replacement(), Settings.JsonOpt);
        }
        if (settings != null)
        {
            Add("settings.json", BackupReview.Lines(settings, current), () => { BackupReview.Keep(settings, current); return settings; });
            // Cifrados em outra conta do Windows, não abrem aqui: apagariam os que funcionam em troca de nada.
            if (settings.IcsUrls?.Any(SealedList.Locked) == true)
            {
                settings.IcsUrls = settings.IcsUrls.Where(u => !SealedList.Locked(u)).Union(current.IcsUrls ?? new()).ToList();
                always["settings.json"] = JsonSerializer.SerializeToUtf8Bytes(settings, Settings.JsonOpt);
            }
        }
        if (files != null)
            Add("tray.json", BackupReview.Lines(files, tray), () => BackupReview.KeepTray(files, tray));
        if (people != null)
            Add(ContactsStore.FileName, BackupReview.Lines(people, contacts), () => BackupReview.KeepContacts(people, contacts));
        return (lines, safe, always);
    }

    // Sem o arquivo deste PC (ou ilegível), compara com o vazio: na dúvida, pergunta.
    static T Local<T>(string dir, string name) where T : new()
    {
        try
        {
            string path = Path.Combine(dir, name);
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(AtRest.Text(File.ReadAllBytes(path)), Settings.JsonOpt) ?? new T() : new T();
        }
        catch (Exception e) { Log.Write(e); return new T(); }
    }

    // Builds antigas usavam apenas o GUID para a cópia temporária de restauração.
    internal static bool IsLegacyRestoreTemp(string path)
    {
        if (!Path.GetExtension(path).Equals(".tmp", StringComparison.OrdinalIgnoreCase)
            || !Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _)) return false;
        using var file = File.OpenRead(path);
        try
        {
            using var zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
            var manifest = zip.GetEntry(ManifestName);
            if (manifest != null && manifest.Length <= 1 << 20)
            {
                using var input = manifest.Open();
                try { return IsThisApp(JsonSerializer.Deserialize<Manifest>(input, Settings.JsonOpt)?.App); }
                catch (JsonException) { return false; }
            }
            return zip.Entries.Count > 0 && zip.Entries.All(e => Allowed(e.FullName.Replace('\\', '/')));
        }
        catch (InvalidDataException)
        {
            // Uma cópia interrompida pode ainda não conter o diretório central do ZIP.
            file.Position = 0;
            Span<byte> header = new byte[30];
            if (file.ReadAtLeast(header, header.Length, false) != header.Length || !header[..4].SequenceEqual(new byte[] { 80, 75, 3, 4 }))
                return false;
            int length = BitConverter.ToUInt16(header[26..28]);
            if (length is <= 0 or > 260) return false;
            Span<byte> name = new byte[length];
            if (file.ReadAtLeast(name, length, false) != length) return false;
            string entry = Encoding.UTF8.GetString(name).Replace('\\', '/');
            return entry.Equals(ManifestName, StringComparison.OrdinalIgnoreCase) || Allowed(entry);
        }
    }

    public static int ApplyPending(string dir)
    {
        Recover(dir);
        string pending = Path.Combine(dir, Pending);
        if (!File.Exists(pending)) return 0;
        int count = ImportFrom(pending, dir);
        if (count == 0)
        {
            // Reversão concluída. Preserva o ZIP para diagnóstico sem impedir a abertura.
            File.Move(pending, pending + "." + Guid.NewGuid().ToString("N") + ".failed.zip");
            return -1;
        }
        File.Delete(pending);
        return count;
    }

    static string Target(string dir, string name)
    {
        // Só a própria transação e seu diário podem referenciar as cópias de recuperação.
        if (!Allowed(name) && !(name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) && HasRecoveryCopy(name[..^4])))
            throw new InvalidDataException("Destino inválido.");
        string path = Path.Combine(dir, name);
        string parent = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(parent);
        if (File.GetAttributes(parent).HasFlag(FileAttributes.ReparsePoint) ||
            File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Destino redirecionado.");
        return path;
    }

    static void Recover(string dir, bool required = false)
    {
        string journal = Path.Combine(dir, Journal);
        if (!required && !File.Exists(journal)) return;
        var names = JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllBytes(journal))
            ?? throw new InvalidDataException("Registro de restauração inválido.");
        foreach (var (name, existed) in names)
        {
            string path = Target(dir, name);
            if (File.Exists(path + ".restore-new")) continue; // ainda não foi substituído
            if (existed) File.Copy(path + ".restore-old", path, true);
            else File.Delete(path);
        }
        File.Delete(journal);
        Cleanup(dir, names.Keys);
    }

    static void Cleanup(string dir, IEnumerable<string> names)
    {
        foreach (string name in names)
        {
            DeleteTemp(Path.Combine(dir, name) + ".restore-old");
            DeleteTemp(Path.Combine(dir, name) + ".restore-new");
        }
        DeleteTemp(Path.Combine(dir, Journal) + ".tmp");
    }

    static void DeleteTemp(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) { Log.Write(e); }
    }

    static void Prepare(string dir, Dictionary<string, bool> originals, string name, ZipArchiveEntry entry)
    {
        string path = Target(dir, name);
        // Uma interrupção antes da criação do diário deixa apenas temporários.
        originals.Add(name, File.Exists(path));
        File.Delete(path + ".restore-new");
        File.Delete(path + ".restore-old");
        using (var input = entry.Open())
        using (var output = new FileStream(path + ".restore-new", FileMode.CreateNew, FileAccess.Write))
        {
            input.CopyTo(output);
            output.Flush(true);
        }
        if (originals[name]) File.Copy(path, path + ".restore-old", false);
    }

    public static int ImportFrom(string zipPath, string? dataDir = null) => ImportFrom(zipPath, dataDir, null);

    internal static int ImportFrom(string zipPath, string? dataDir, Action<int>? afterReplace)
    {
        string dir = dataDir ?? Settings.DataDir;
        Recover(dir);
        var originals = new Dictionary<string, bool>();
        string journal = Path.Combine(dir, Journal);
        bool journalPublished = false;
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            var entries = Validate(zip);
            if (entries.Count == 0) throw new InvalidDataException("Nenhum dado reconhecido.");
            foreach (var (name, entry) in entries)
            {
                Prepare(dir, originals, name, entry);
                // A recuperação de um JSON corrompido deve usar os dados do backup importado.
                if (HasRecoveryCopy(name)) Prepare(dir, originals, name + ".bak", entry);
            }
            // Nenhum destino muda até todas as cópias estarem prontas.
            using (var record = File.Create(journal + ".tmp"))
            {
                JsonSerializer.Serialize(record, originals);
                record.Flush(true);
            }
            File.Move(journal + ".tmp", journal);
            journalPublished = true;
            int replaced = 0;
            foreach (string name in entries.Keys)
            {
                string path = Target(dir, name);
                File.Move(path + ".restore-new", path, true);
                if (HasRecoveryCopy(name))
                {
                    string copy = Target(dir, name + ".bak");
                    File.Move(copy + ".restore-new", copy, true);
                }
                afterReplace?.Invoke(++replaced);
            }
            File.Delete(journal);
            journalPublished = false;
            LastMessage = $"{entries.Count} arquivo(s) restaurado(s).";
            return entries.Count;
        }
        catch (Exception e)
        {
            Recover(dir, journalPublished);
            journalPublished = false;
            LastMessage = "Falha ao importar: " + e.Message;
            return 0;
        }
        finally
        {
            if (!journalPublished) Cleanup(dir, originals.Keys);
        }
    }

    /// <summary>
    /// Um backup por dia em %AppData%\TzOrbity\backups, mantendo os 7 últimos. Roda no início do app;
    /// se já existe o do dia, não faz outro. Devolve o caminho criado (ou nulo).
    /// </summary>
    public static string? AutoBackupIfDue()
    {
        if (Settings.Ephemeral) return null;
        string dir = Path.Combine(Settings.DataDir, "backups");
        string? created = null;
        if (Settings.Current.AutoBackup)
            try
            {
                Directory.CreateDirectory(dir);
                string target = Path.Combine(dir, $"auto-{DateTime.Now:yyyyMMdd}.zip");
                if (!File.Exists(target))
                {
                    ExportTo(target);
                    created = target;
                    foreach (var old in Directory.GetFiles(dir, "auto-*.zip").OrderByDescending(f => f).Skip(KeepAuto))
                        try { File.Delete(old); } catch { }
                }
            }
            catch (Exception e) { Log.Write(e); }
        // Mesmo com o automático desligado: os antigos continuam no disco.
        SealOldBackups(dir);
        return created;
    }

    /// <summary>Os automáticos de versões anteriores guardam notas e links legíveis: cada um é regravado cifrado, uma vez.</summary>
    internal static void SealOldBackups(string dir)
    {
        if (!Directory.Exists(dir)) return;
        foreach (string path in Directory.GetFiles(dir, "auto-*.zip")) Convert(path, seal: true);
    }

    /// <summary>Uma versão que não lê a cifra recusaria os automáticos: quem volta por causa de um defeito ainda precisa deles.</summary>
    internal static void OpenOldBackups(string dir)
    {
        if (!Directory.Exists(dir)) return;
        foreach (string path in Directory.GetFiles(dir, "auto-*.zip")) Convert(path, seal: false);
    }

    /// <summary>
    /// Sobras legíveis de versões anteriores: gravações e restaurações interrompidas, uma restauração recusada e imagens
    /// fixadas em claro. O que nunca chegou a valer sai; o que pode servir a alguém é cifrado.
    /// </summary>
    internal static void SealLeftovers(string dir)
    {
        if (!Directory.Exists(dir)) return;
        // O que esta sessão está gravando agora não é sobra.
        DateTime started = System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime();
        bool restoring = File.Exists(Path.Combine(dir, Journal));
        foreach (string path in Directory.GetFiles(dir))
        {
            string name = Path.GetFileName(path);
            if (name.StartsWith(Pending + ".", StringComparison.OrdinalIgnoreCase) && name.Contains(".failed", StringComparison.OrdinalIgnoreCase)) Convert(path, seal: true);
            else if ((IsTemp(name) || !restoring && IsRestoreCopy(name)) && File.GetLastWriteTimeUtc(path) < started) DeleteTemp(path);
        }
        string backups = Path.Combine(dir, "backups"), clips = Path.Combine(dir, ClipsDir);
        if (Directory.Exists(backups))
            foreach (string path in Directory.GetFiles(backups, "auto-*.zip.*.tmp"))
                if (File.GetLastWriteTimeUtc(path) < started) DeleteTemp(path);
        if (Directory.Exists(clips))
            foreach (string path in Directory.GetFiles(clips, "*.png").Concat(Directory.GetFiles(clips, "*.png.bak")))
                try { AtomicFile.Rewrite(path, bytes => IsPng(bytes) ? Dpapi.Protect(bytes) : bytes); }
                catch (Exception e) { Log.Write($"cifrar {Path.GetFileName(path)}: {e.Message}"); }

        // "notes.json.<guid>.tmp" (AtomicFile) e "restore.pending.zip.<guid>.tmp" (StageRestore).
        static bool IsTemp(string name) => name.Length > 37 && name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) && name[^37] == '.'
            && Guid.TryParseExact(name[^36..^4], "N", out _) && (name[..^37].Equals(Pending, StringComparison.OrdinalIgnoreCase) || AtRest.Covers(name[..^37]));
        static bool IsRestoreCopy(string name) => new[] { ".restore-old", ".restore-new" }.Any(end =>
            name.EndsWith(end, StringComparison.OrdinalIgnoreCase) && (AtRest.Covers(name[..^end.Length])
                || name.StartsWith("settings.json.", StringComparison.OrdinalIgnoreCase)));
    }

    static bool IsPng(ReadOnlySpan<byte> bytes) => bytes.StartsWith((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10]);

    /// <summary>
    /// Cifra um zip de uma versão anterior no lugar, ou o abre para ela. Nenhuma entrada se perde, nem as desconhecidas ou
    /// inválidas; se algo não conferir, o arquivo fica como estava.
    /// </summary>
    static void Convert(string path, bool seal)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var old = ZipFile.OpenRead(path))
            {
                long total = 0;
                if (old.Entries.Count > 2048 || old.Entries.Any(e => e.Length > (64L << 20) || (total += e.Length) > MaxSize))
                    throw new InvalidDataException("Tamanho excessivo.");
                if (!old.Entries.Any(Pending)) return;
                using (var dest = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                {
                    using (var zip = new ZipArchive(dest, ZipArchiveMode.Create, leaveOpen: true))
                        foreach (var entry in old.Entries)
                        {
                            using var output = zip.CreateEntry(entry.FullName, CompressionLevel.Optimal).Open();
                            output.Write(Turn(entry.FullName, ReadBytes(entry)));
                        }
                    dest.Flush(true);
                }
                // Só troca depois de provar que o novo está como devia e tem o mesmo conteúdo.
                using var check = ZipFile.OpenRead(temp);
                if (check.Entries.Count != old.Entries.Count || check.Entries.Any(Pending)
                    || !old.Entries.Zip(check.Entries).All(pair => Same(pair.First, pair.Second)))
                    throw new InvalidDataException("O arquivo regravado não conferiu.");
            }
            File.Move(temp, path, true);
        }
        catch (Exception e) { Log.Write($"{(seal ? "cifrar" : "abrir")} {Path.GetFileName(path)}: {e.Message}"); }
        finally { DeleteTemp(temp); }

        static bool IsClip(string name) => AllowedEntry(name.Replace('\\', '/'));
        static bool IsSettings(string name) => name.Equals("settings.json", StringComparison.OrdinalIgnoreCase);
        // As imagens cifradas toda versão recente lê: só há o que fazer nelas ao cifrar.
        bool Pending(ZipArchiveEntry entry)
        {
            if (IsSettings(entry.FullName)) return seal && ReadBytes(entry) is var bytes && !ReferenceEquals(SealLinks(bytes), bytes);
            bool clip = IsClip(entry.FullName);
            if (clip && !seal) return false;
            if (!clip && !AtRest.Covers(entry.FullName)) return false;
            using var input = entry.Open();
            var start = new byte[16];
            int read = input.ReadAtLeast(start, start.Length, false);
            return clip ? IsPng(start) : AtRest.IsSealed(start.AsSpan(0, read)) != seal;
        }
        byte[] Turn(string name, byte[] bytes)
        {
            if (name.Equals(ManifestName, StringComparison.OrdinalIgnoreCase)) return Mark(bytes);
            if (!seal) return AtRest.Covers(name) ? AtRest.Open(bytes) : bytes;
            if (IsSettings(name)) return SealLinks(bytes);
            return IsClip(name) && IsPng(bytes) ? Dpapi.Protect(bytes) : AtRest.Close(name, bytes);
        }
        // Uma versão anterior precisa recusar dizendo por quê, e não achar que o arquivo está estragado.
        byte[] Mark(byte[] bytes)
        {
            try
            {
                if (System.Text.Json.Nodes.JsonNode.Parse(new MemoryStream(bytes, false)) is not System.Text.Json.Nodes.JsonObject json) return bytes;
                json[nameof(Manifest.Schema)] = seal ? LocalSchemaVersion : SchemaVersion;
                return Encoding.UTF8.GetBytes(json.ToJsonString(Settings.JsonOpt));
            }
            catch (JsonException) { return bytes; }
        }
        static bool Same(ZipArchiveEntry before, ZipArchiveEntry after)
        {
            string name = before.FullName;
            if (name != after.FullName) return false;
            byte[] a = ReadBytes(before), b = ReadBytes(after);
            if (name.Equals(ManifestName, StringComparison.OrdinalIgnoreCase)) return true;
            if (IsSettings(name))
                return a.AsSpan().SequenceEqual(b) || JsonSerializer.Deserialize<Links>(AtRest.Text(a), Settings.JsonOpt)!.IcsUrls
                    .SequenceEqual(JsonSerializer.Deserialize<Links>(AtRest.Text(b), Settings.JsonOpt)!.IcsUrls);
            if (IsClip(name) && IsPng(a)) b = Dpapi.Unprotect(b);
            else if (AtRest.Covers(name)) (a, b) = (AtRest.Open(a), AtRest.Open(b));
            return a.AsSpan().SequenceEqual(b);
        }
    }
}
