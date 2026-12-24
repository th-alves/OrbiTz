namespace TzOrbity;

/// <summary>
/// Leva para a pasta atual os dados de quem usava o app com um nome anterior. Só COPIA; a pasta antiga fica intacta,
/// como reserva e para uma volta de versão. <see cref="Resolve"/> não pode usar Settings: roda dentro do
/// inicializador estático de lá. É o único lugar do app que conhece os nomes anteriores.
/// </summary>
static class Rebrand
{
    internal const string Name = "TzOrbity";
    /// <summary>Nomes anteriores, do mais novo ao mais antigo: pasta de dados, valor do registro, executável e App dos backups.</summary>
    internal static readonly string[] OldNames = { "OrbiTz", "TzIsland" };
    /// <summary>
    /// Id da instalação no Velopack (`vpk pack -u`), igual desde a primeira versão. NÃO MUDA: a instalação existente só
    /// aceita pacotes com este id. O mutex e o pipe também partem dele, para a versão anterior e esta não rodarem juntas.
    /// </summary>
    internal const string InstallId = "TzIsland";
    /// <summary>Temporário da cópia. Uma sobra de tentativa interrompida nunca é dado.</summary>
    internal const string TempSuffix = ".migrando.tmp";
    const string Marker = "migrado.txt";
    // Marcador que a troca de nome anterior deixava: confirma aquela pasta e não vem na cópia.
    const string OldMarker = "migrado-de-tzisland.txt";

    static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    internal static string OldDir => PickOld(AppData);
    internal static string NewDir => Path.Combine(AppData, Name);
    /// <summary>Todas as pastas de dados que o app já usou, a atual primeiro.</summary>
    internal static string[] AllDirs => OldNames.Prepend(Name).Select(name => Path.Combine(AppData, name)).ToArray();

    /// <summary>
    /// A pasta antiga em uso. Quem passou por duas trocas de nome tem duas: vale a mais nova que chegou a receber os
    /// dados. Sem nenhuma confirmada, a migração anterior não terminou e os dados seguem na mais antiga.
    /// </summary>
    internal static string PickOld(string appData)
    {
        var dirs = OldNames.Select(name => Path.Combine(appData, name)).ToArray();
        return dirs.FirstOrDefault(dir => File.Exists(Path.Combine(dir, "settings.json")) || File.Exists(Path.Combine(dir, OldMarker)))
            ?? dirs.LastOrDefault(Directory.Exists) ?? dirs[0];
    }

    /// <summary>Pasta de dados que a versão <paramref name="version"/> lê: cada troca de nome mudou a pasta.</summary>
    internal static string DirFor(Version version)
        => Path.Combine(AppData, version < new Version(4, 4, 0) ? OldNames[1] : version < new Version(4, 8, 0) ? OldNames[0] : Name);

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
        => OldNames.Any(name => File.Exists(Path.Combine(localAppData, InstallId, "current", name + ".exe")));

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
            CopyTree(new DirectoryInfo(oldDir), newDir, last.Append(OldMarker).ToArray());
            foreach (string name in last)
            {
                var source = new FileInfo(Path.Combine(oldDir, name));
                if (!source.Exists) continue;
                // Pular os ajustes e ainda assim confirmar a migração faria o app abrir zerado.
                if (source.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException(name + " é um atalho do sistema de arquivos.");
                CopyFile(source.FullName, Path.Combine(newDir, name));
            }

            string marker = Path.Combine(newDir, Marker);
            File.WriteAllText(marker + TempSuffix, $"Dados copiados da pasta anterior em {DateTime.Now:s}.");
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
