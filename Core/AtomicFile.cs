namespace TzOrbity;

/// <summary>Persiste um arquivo inteiro, mantendo a versão anterior para recuperação.</summary>
public static class AtomicFile
{
    static readonly object Gate = new();
    static readonly HashSet<string> Unreadable = new(StringComparer.OrdinalIgnoreCase);
    public static bool HasUnreadableFiles
    {
        get { lock (Gate) return Unreadable.Count != 0; }
    }
    // Se o reparo falhou (por exemplo, arquivo aberto por outro processo), a próxima
    // gravação ainda precisa preservar o backup válido.
    static readonly HashSet<string> Unrepaired = new(StringComparer.OrdinalIgnoreCase);
    // Cifrados que não abrem e sem .bak que sirva.
    static readonly HashSet<string> Locked = new(StringComparer.OrdinalIgnoreCase);
    // Cifrados que não abriram e ainda não têm a cópia ".locked-": nada é gravado por cima antes dela.
    static readonly HashSet<string> Uncopied = new(StringComparer.OrdinalIgnoreCase);
    // Não abriram e voltaram pelo .bak, que pode ser um pouco mais velho: a pessoa precisa saber.
    static readonly HashSet<string> Recovered = new(StringComparer.OrdinalIgnoreCase);
    internal static IReadOnlyList<string> RecoveredFiles
    {
        get { lock (Gate) return Recovered.ToList(); }
    }
    internal static IReadOnlyList<string> LockedFiles
    {
        get { lock (Gate) return Locked.ToList(); }
    }
    /// <summary>Tudo o que não abriu está cifrado para outra conta (ou estragado por baixo da cifra): dá para pôr de lado e seguir.</summary>
    internal static bool OnlyLocked
    {
        get { lock (Gate) return Locked.Count != 0 && Unreadable.SetEquals(Locked); }
    }

    /// <summary>
    /// Esquece arquivos marcados como ilegíveis ou não reparados. Usado ao trocar de pasta de dados
    /// (sessões de ferramenta e testes) para uma falha antiga não bloquear gravações da pasta nova.
    /// </summary>
    public static void Reset()
    {
        lock (Gate)
        {
            Unreadable.Clear();
            Unrepaired.Clear();
            Locked.Clear();
            Uncopied.Clear();
            Recovered.Clear();
        }
    }

    public static void Write(string path, byte[] bytes)
    {
        path = Path.GetFullPath(path);
        lock (Gate)
        {
            if (Unreadable.Contains(path)) throw new IOException("Gravação suspensa após falha de leitura de " + Path.GetFileName(path));
            bool preserveBackup = Unrepaired.Contains(path) && File.Exists(path);
            if (Uncopied.Contains(path) && File.Exists(path)) KeepLocked(path);
            WriteCore(path, bytes, backupPrevious: !preserveBackup);
            Unrepaired.Remove(path);
        }
    }

    /// <summary>Troca o conteúdo no lugar, sem deixar o anterior num .bak. Se <paramref name="change"/> devolver o mesmo array, nada é gravado.</summary>
    internal static void Rewrite(string path, Func<byte[], byte[]> change)
    {
        path = Path.GetFullPath(path);
        lock (Gate)
        {
            byte[] old = File.ReadAllBytes(path), now = change(old);
            if (!ReferenceEquals(now, old)) WriteCore(path, now, backupPrevious: false);
        }
    }

    /// <summary>
    /// Os stores carregam sob demanda: a abertura confere já o que está cifrado e não abre, para perguntar uma vez só.
    /// O resto (JSON corrompido, arquivo em uso) continua com quem carrega.
    /// </summary>
    internal static void CheckSealed(string dir)
    {
        if (!Directory.Exists(dir)) return;
        foreach (string path in Directory.GetFiles(dir, "*.json").Where(AtRest.Covers))
        {
            try { AtRest.Open(File.ReadAllBytes(path)); }
            catch (LockedDataException) { ReadJson<JsonElement>(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write(e); }
        }
    }

    /// <summary>
    /// Renomeia os arquivos que não abrem (principal e .bak) para "….locked-data", e os stores voltam a poder gravar.
    /// false = algo mais está ilegível ou um nome não pôde ser trocado: nesse caso nada muda.
    /// </summary>
    internal static bool SetAsideLocked()
    {
        lock (Gate)
        {
            if (!OnlyLocked) return false;
            var moved = new List<(string From, string To)>();
            try
            {
                // O principal vai por último: parar no meio não pode deixar o store vazio com o .bak sobrando, que a
                // gravação seguinte apagaria.
                foreach (string path in Locked)
                    foreach (string file in new[] { path + ".bak", path })
                    {
                        if (!File.Exists(file)) continue;
                        string aside = LockedName(file);
                        File.Move(file, aside);
                        moved.Add((file, aside));
                    }
            }
            catch (Exception e)
            {
                Log.Write("guardar os arquivos cifrados: " + e.Message);
                for (int i = moved.Count - 1; i >= 0; i--)
                    try { File.Move(moved[i].To, moved[i].From); }
                    catch (Exception undo) { Log.Write("guardar os arquivos cifrados: " + undo.Message); }
                return false;
            }
            foreach (string path in Locked)
            {
                Unreadable.Remove(path);
                Unrepaired.Remove(path);
                Uncopied.Remove(path);
            }
            Locked.Clear();
            return true;
        }
    }

    static string LockedName(string file)
    {
        string stem = $"{file}.locked-{DateTime.Now:yyyyMMddHHmmss}", name = stem;
        for (int i = 2; File.Exists(name); i++) name = $"{stem}-{i}";
        return name;
    }

    static void KeepLocked(string path)
    {
        File.Copy(path, LockedName(path));
        Uncopied.Remove(path);
    }

    static void WriteCore(string path, byte[] bytes, bool backupPrevious)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            if (!backupPrevious || File.Exists(path))
                try { File.Replace(temp, path, backupPrevious ? path + ".bak" : null); }
                // O Windows pode falhar depois de já ter tirado o antigo do lugar: o novo, já completo, assume.
                catch (IOException) when (!File.Exists(path) && File.Exists(temp)) { File.Move(temp, path); }
            else
            {
                // Um backup órfão pode pertencer a dados excluídos antes desta criação.
                File.Delete(path + ".bak");
                File.Move(temp, path);
            }
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception e) { Log.Write(e); }
        }
    }

    public static T ReadJson<T>(string path) where T : new()
    {
        path = Path.GetFullPath(path);
        lock (Gate)
        {
            bool locked = false;
            try
            {
                Unreadable.Remove(path);
                Locked.Remove(path);
                var data = Read<T>(path);
                Unrepaired.Remove(path);
                Uncopied.Remove(path);
                return data;
            }
            catch (FileNotFoundException) { Unrepaired.Remove(path); return new T(); }
            catch (DirectoryNotFoundException) { Unrepaired.Remove(path); return new T(); }
            catch (Exception e) when (e is JsonException or LockedDataException)
            {
                Log.Write(e);
                locked = e is LockedDataException;
                // A falha da cifra pode ser passageira: o principal pode ser mais novo que o .bak.
                if (locked && !Settings.Ephemeral) Uncopied.Add(path);
                try
                {
                    string json = AtRest.Text(File.ReadAllBytes(path + ".bak"));
                    var recovered = Deserialize<T>(json);
                    Unrepaired.Add(path);
                    if (locked) Recovered.Add(path);
                    if (!Settings.Ephemeral && File.Exists(path))
                    {
                        // Preserva a cópia válida ao substituir o principal corrompido.
                        try
                        {
                            if (locked) KeepLocked(path);
                            WriteCore(path, AtRest.Close(path, System.Text.Encoding.UTF8.GetBytes(json)), backupPrevious: false);
                            Unrepaired.Remove(path);
                        }
                        catch (Exception repairError)
                        {
                            Log.Write($"AtomicFile: não foi possível regravar {Path.GetFileName(path)} com o .bak: {repairError.Message}");
                        }
                    }
                    return recovered;
                }
                catch (Exception backupError)
                {
                    Log.Write($"AtomicFile: recuperação de {Path.GetFileName(path)} pelo .bak falhou: {backupError.Message}");
                }
            }
            catch (Exception e) { Log.Write(e); }
            Unreadable.Add(path);
            if (locked) Locked.Add(path);
            return new T();
        }
    }

    static T Read<T>(string path) where T : new()
        => Deserialize<T>(AtRest.Text(File.ReadAllBytes(path)));

    static T Deserialize<T>(string json) where T : new()
        => JsonSerializer.Deserialize<T>(json, Settings.JsonOpt)
            ?? throw new JsonException("Arquivo JSON sem dados.");
}
