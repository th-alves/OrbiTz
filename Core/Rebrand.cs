namespace OrbiTz;

/// <summary>
/// Troca de nome TzIsland -> OrbiTz: leva os dados de quem já usava o app para a pasta nova. Só COPIA; a pasta
/// antiga fica intacta, como reserva e para uma volta de versão. <see cref="Resolve"/> não pode usar Settings:
/// roda dentro do inicializador estático de lá.
/// </summary>
static class Rebrand
{
    /// <summary>Nome anterior do app: pasta de dados, valor do registro e App dos backups antigos.</summary>
    internal const string OldName = "TzIsland";
    /// <summary>Temporário da cópia. Uma sobra de tentativa interrompida nunca é dado.</summary>
    internal const string TempSuffix = ".migrando.tmp";
    const string Marker = "migrado-de-tzisland.txt";

    static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    internal static string OldDir => Path.Combine(AppData, OldName);
    internal static string NewDir => Path.Combine(AppData, "OrbiTz");

    // A pasta nova existir não basta: o log ou o harness podem tê-la criado antes da migração.
    internal static bool NeedsMigration(string oldDir, string newDir)
        => Directory.Exists(oldDir)
           && !File.Exists(Path.Combine(newDir, "settings.json"))
           && !File.Exists(Path.Combine(newDir, Marker));

    /// <summary>
    /// A versão instalada ainda é a do nome antigo (a atualização troca este executável). Um build de
    /// desenvolvimento ou o portátil aberto ao lado dela não migra: a cópia ficaria velha enquanto a instalada
    /// segue gravando na pasta antiga, e a atualização de verdade não copiaria de novo.
    /// </summary>
    internal static bool OldInstallActive(string localAppData)
        => File.Exists(Path.Combine(localAppData, OldName, "current", OldName + ".exe"));

    internal static bool ShouldMigrate()
        => NeedsMigration(OldDir, NewDir)
           && !OldInstallActive(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>
    /// Volta para uma versão do nome antigo: ela lê os ajustes da pasta antiga. Sem a pausa gravada lá, baixaria e
    /// aplicaria de novo a versão de onde a pessoa acabou de sair. Só esse campo muda.
    /// </summary>
    internal static void HoldUpdates(string oldDir, string version)
    {
        try
        {
            string path = Path.Combine(oldDir, "settings.json");
            if (!File.Exists(path) || System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path)) is not { } json) return;
            json[nameof(AppSettings.UpdateHoldVersion)] = version;
            File.WriteAllText(path + TempSuffix, json.ToJsonString(Settings.JsonOpt));
            File.Move(path + TempSuffix, path, true);
        }
        catch (Exception e) { Log.Write("pausa de atualização na pasta antiga: " + e.Message); }
    }

    /// <summary>Pasta de dados a usar agora, sem criar nem gravar nada.</summary>
    internal static string Resolve(string oldDir, string newDir) => NeedsMigration(oldDir, newDir) ? oldDir : newDir;

    /// <summary>
    /// Copia tudo de <paramref name="oldDir"/> para <paramref name="newDir"/>. settings.json e o marcador vão por
    /// último e confirmam a migração: se parar antes, a próxima abertura refaz. Devolve false em qualquer falha.
    /// </summary>
    internal static bool Migrate(string oldDir, string newDir)
    {
        try
        {
            Directory.CreateDirectory(newDir);
            var leftovers = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (string temp in Directory.GetFiles(newDir, "*" + TempSuffix, leftovers)) File.Delete(temp);
            // Sem settings.json nem marcador, o que existe aqui é sobra de uma tentativa interrompida. Começa limpo:
            // um item apagado na pasta antiga, ou uma restauração que ela já aplicou, não pode reaparecer.
            Settings.DeleteUserData(newDir);
            File.Delete(Path.Combine(newDir, "settings.json.bak"));

            string[] last = { "settings.json.bak", "settings.json" };
            CopyTree(new DirectoryInfo(oldDir), newDir, last);
            foreach (string name in last)
            {
                var source = new FileInfo(Path.Combine(oldDir, name));
                if (!source.Exists) continue;
                // Pular os ajustes e ainda assim confirmar a migração faria o app abrir zerado.
                if (source.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException(name + " é um atalho do sistema de arquivos.");
                CopyFile(source.FullName, Path.Combine(newDir, name));
            }

            string marker = Path.Combine(newDir, Marker);
            File.WriteAllText(marker + TempSuffix, $"Dados copiados de {OldName} em {DateTime.Now:s}.");
            File.Move(marker + TempSuffix, marker, true);
            return true;
        }
        catch (Exception e)
        {
            Log.Write("migração dos dados falhou; o app segue na pasta antiga: " + e.Message);
            // Só o marcador faltou: sem desfazer, a próxima abertura tomaria esta cópia, já velha, como boa.
            try { File.Delete(Path.Combine(newDir, "settings.json")); }
            catch (Exception undo) { Log.Write("migração: " + undo.Message); }
            return false;
        }
    }

    static void CopyTree(DirectoryInfo source, string target, string[] skip)
    {
        foreach (var entry in source.EnumerateFileSystemInfos())
        {
            // Junções e links apontam para fora dos dados do app: não são seguidos.
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            string path = Path.Combine(target, entry.Name);
            if (entry is DirectoryInfo folder)
            {
                Directory.CreateDirectory(path);
                CopyTree(folder, path, Array.Empty<string>());
            }
            else if (!skip.Contains(entry.Name, StringComparer.OrdinalIgnoreCase)
                     && !entry.Name.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase))
                CopyFile(entry.FullName, path);
        }
    }

    // Byte a byte (há blobs DPAPI) e publicado por troca: o destino nunca fica pela metade.
    static void CopyFile(string source, string target)
    {
        string temp = target + TempSuffix;
        File.Copy(source, temp, true);
        File.SetAttributes(temp, FileAttributes.Normal);
        using (var stream = new FileStream(temp, FileMode.Open, FileAccess.Write)) stream.Flush(flushToDisk: true);
        File.Move(temp, target, true);
    }
}
