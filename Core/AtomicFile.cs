namespace TzIsland;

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

    public static void Write(string path, byte[] bytes)
    {
        path = Path.GetFullPath(path);
        lock (Gate)
        {
            if (Unreadable.Contains(path)) throw new IOException("Gravação suspensa após falha de leitura de " + Path.GetFileName(path));
            bool preserveBackup = Unrepaired.Contains(path) && File.Exists(path);
            WriteCore(path, bytes, backupPrevious: !preserveBackup);
            Unrepaired.Remove(path);
        }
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
                File.Replace(temp, path, backupPrevious ? path + ".bak" : null);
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
            try
            {
                Unreadable.Remove(path);
                var data = Read<T>(path);
                Unrepaired.Remove(path);
                return data;
            }
            catch (FileNotFoundException) { Unrepaired.Remove(path); return new T(); }
            catch (DirectoryNotFoundException) { Unrepaired.Remove(path); return new T(); }
            catch (JsonException e)
            {
                Log.Write(e);
                try
                {
                    string json = File.ReadAllText(path + ".bak");
                    var recovered = Deserialize<T>(json);
                    Unrepaired.Add(path);
                    if (!Settings.Ephemeral && File.Exists(path))
                    {
                        // Preserva a cópia válida ao substituir o principal corrompido.
                        try
                        {
                            WriteCore(path, System.Text.Encoding.UTF8.GetBytes(json), backupPrevious: false);
                            Unrepaired.Remove(path);
                        }
                        catch (Exception repairError) { Log.Write(repairError); }
                    }
                    return recovered;
                }
                catch (Exception backupError) { Log.Write(backupError); }
            }
            catch (Exception e) { Log.Write(e); }
            Unreadable.Add(path);
            return new T();
        }
    }

    static T Read<T>(string path) where T : new()
        => Deserialize<T>(File.ReadAllText(path));

    static T Deserialize<T>(string json) where T : new()
        => JsonSerializer.Deserialize<T>(json, Settings.JsonOpt)
            ?? throw new JsonException("Arquivo JSON sem dados.");
}
