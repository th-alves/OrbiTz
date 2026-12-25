using System.IO.Compression;
using System.Text;

namespace TzOrbity;

/// <summary>
/// Backup dos dados locais (ajustes, notas, tarefas, água, clipboard fixado) em um .zip.
/// Três lacunas fechadas: um backup automático diário (ninguém lembra de exportar), um manifest
/// com a versão do esquema (importar um backup antigo num formato novo precisa avisar, não falhar
/// no meio) e a recusa de entradas com caminho relativo (zip é entrada não confiável).
/// </summary>
public static class Backup
{
    /// <summary>Versão do FORMATO do backup. Suba junto quando o formato dos arquivos mudar.</summary>
    public const int SchemaVersion = 2;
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

    public static void ExportTo(string zipPath, string? dataDir = null, bool portable = false)
    {
        string dir = dataDir ?? Settings.DataDir;
        if (Path.GetFullPath(zipPath).Equals(Path.GetFullPath(Path.Combine(dir, Path.GetFileName(zipPath))), StringComparison.OrdinalIgnoreCase)
            && Allowed(Path.GetFileName(zipPath))) throw new IOException("Escolha outro arquivo para o backup.");
        string temp = zipPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            CreateArchive(temp, dir, portable);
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

    static void CreateArchive(string zipPath, string dir, bool portable)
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

        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        WriteManifest(zip, files.ToArray());
        void Add(string name)
        {
            string path = Path.Combine(dir, name.Replace('/', Path.DirectorySeparatorChar));
            if (portable && name.Equals("settings.json", StringComparison.OrdinalIgnoreCase) && Portable(path) is { } readable)
            {
                using var output = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
                output.Write(readable);
            }
            else zip.CreateEntryFromFile(path, name, CompressionLevel.Optimal);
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

    // Backups feitos antes da troca de nome continuam valendo.
    static bool IsThisApp(string? app) => app == Rebrand.Name || Rebrand.OldNames.Contains(app);

    static void WriteManifest(ZipArchive zip, string[] names)
    {
        // Manifest primeiro: um leitor sabe o que esperar antes de extrair qualquer coisa.
        var manifest = new Manifest(SchemaVersion, Rebrand.Name, Version(), DateTime.UtcNow, names.Length, names);
        using var w = new StreamWriter(zip.CreateEntry(ManifestName, CompressionLevel.Optimal).Open(), Encoding.UTF8);
        w.Write(JsonSerializer.Serialize(manifest, Settings.JsonOpt));
    }

    static string Version()
    {
        try { return typeof(Backup).Assembly.GetName().Version?.ToString(3) ?? "?"; }
        catch { return "?"; }
    }

    /// <summary>Importa com diálogo. Devolve quantos arquivos entraram (0 se cancelado/falhou).</summary>
    public static int Import(bool withoutClipboard = false)
    {
        LastMessage = null;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = withoutClipboard ? "Importar dados do TzOrbity sem itens fixados" : "Importar dados do TzOrbity",
            Filter = "Backup do TzOrbity (*.zip)|*.zip"
        };
        if (dlg.ShowDialog() != true) return 0;
        try { return StageRestore(dlg.FileName, Settings.DataDir, withoutClipboard, Ask); }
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
            if (!IsThisApp(m?.App) || m == null || m.Schema is < 1 or > SchemaVersion ||
                m.Files != entries.Count || m.Names?.Length != m.Files ||
                !entries.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(m.Names))
                throw new InvalidDataException("Manifesto inválido ou versão incompatível.");
        }
        foreach (var (name, file) in entries.ToArray())
        {
            if (!Allowed(name) || (withoutClipboard && IsClipboardEntry(name))) { entries.Remove(name); continue; }
            if (!Models.TryGetValue(name, out var type)) continue;
            using var stream = file.Open();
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

    static void CopyWithoutClipboard(Stream source, Stream destination)
    {
        // Valida o manifesto e os dados gerais no ZIP original, sem abrir nenhuma entrada do cofre.
        using var inputZip = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true);
        var entries = Validate(inputZip, withoutClipboard: true);
        if (entries.Count == 0) throw new InvalidDataException("Nenhum dado disponível sem os itens fixados.");
        Rewrite(entries, destination);
    }

    // O ZIP agendado só contém os dados selecionados. O reinício usa a restauração normal.
    static void Rewrite(Dictionary<string, ZipArchiveEntry> entries, Stream destination, Dictionary<string, byte[]>? changed = null)
    {
        using var zip = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
        WriteManifest(zip, entries.Keys.ToArray());
        foreach (var (name, entry) in entries)
        {
            using var output = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
            if (changed != null && changed.TryGetValue(name, out var bytes)) { output.Write(bytes); continue; }
            using var input = entry.Open();
            input.CopyTo(output);
        }
    }

    // A sessão atual ainda pode gravar seus dados. Só a próxima instância aplica o ZIP.
    /// <param name="trustAll">false = atalhos, endereços, IA, pastas em rede, contatos e permissões ficam como neste PC.</param>
    public static int StageRestore(string zipPath, string dir, bool withoutClipboard = false, bool trustAll = false)
        => StageRestore(zipPath, dir, withoutClipboard, _ => trustAll);

    /// <param name="decide">Chamado só quando há o que perguntar (ver <see cref="BackupReview"/>).</param>
    /// <param name="current">Ajustes deste PC; nulo = os da sessão ou os gravados em <paramref name="dir"/>.</param>
    internal static int StageRestore(string zipPath, string dir, bool withoutClipboard, Func<List<string>, bool?> decide, AppSettings? current = null)
    {
        Directory.CreateDirectory(dir);
        string temp = Path.Combine(dir, Pending + "." + Guid.NewGuid().ToString("N") + ".tmp");
        string kept = Path.Combine(dir, Pending + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var source = File.OpenRead(zipPath))
            using (var dest = File.Create(temp))
            {
                if (source.Length > MaxSize + (1 << 20)) throw new InvalidDataException("Backup muito grande.");
                if (withoutClipboard) CopyWithoutClipboard(source, dest);
                else source.CopyTo(dest);
                dest.Flush(true);
            }
            int count;
            string ready = temp, note = "";
            // Confere e regrava a mesma cópia: trocar o arquivo escolhido depois da pergunta não muda nada.
            using (var zip = ZipFile.OpenRead(temp))
            {
                var entries = Validate(zip);
                count = entries.Count;
                if (count == 0) throw new InvalidDataException("Nenhum dado reconhecido.");
                var (lines, safe, always) = Review(entries, dir, current);
                var changed = always;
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
                if (changed.Count > 0)
                {
                    using (var dest = File.Create(kept))
                    {
                        Rewrite(entries, dest, changed);
                        dest.Flush(true);
                    }
                    ready = kept;
                }
            }
            File.Move(ready, Path.Combine(dir, Pending), true);
            LastMessage = $"Restauração agendada ({count} arquivo(s)). Reinicie para aplicar." + note;
            if (withoutClipboard) LastMessage += " Os itens fixados deste computador serão mantidos.";
            return count;
        }
        catch (Exception e) { LastMessage = "Backup recusado: " + e.Message; return 0; }
        finally { DeleteTemp(temp); DeleteTemp(kept); }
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
            using var stream = entry.Open();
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
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Settings.JsonOpt) ?? new T() : new T();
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
            File.Move(pending, pending + "." + Guid.NewGuid().ToString("N") + ".failed");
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
    /// se já existe o do dia, não faz nada. Devolve o caminho criado (ou nulo).
    /// </summary>
    public static string? AutoBackupIfDue()
    {
        if (!Settings.Current.AutoBackup) return null;
        try
        {
            string dir = Path.Combine(Settings.DataDir, "backups");
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, $"auto-{DateTime.Now:yyyyMMdd}.zip");
            if (File.Exists(target)) return null;
            ExportTo(target);
            foreach (var old in Directory.GetFiles(dir, "auto-*.zip").OrderByDescending(f => f).Skip(KeepAuto))
                try { File.Delete(old); } catch { }
            return target;
        }
        catch (Exception e) { Log.Write(e); return null; }
    }
}
