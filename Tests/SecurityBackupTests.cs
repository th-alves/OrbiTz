using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace TzOrbity.Tests;

static partial class Program
{
    const string Secret = "segredo-da-nota-ç", SecretPhone = "11 98888-7777",
        SecretLink = "https://calendar.google.com/calendar/ical/eu/private-zzz999/basic.ics",
        Password = "senha muito longa é";

    static void SecurityBackupTests()
    {
        Console.WriteLine("segurança: backup com senha e dados cifrados no backup");
        SecurityContainer();
        SecurityProtectedExport();
        SecurityArchiveKinds();
        SecurityOldAutoBackups();
        SecurityLeftovers();
    }

    static Exception? Caught(Action action)
    {
        try { action(); return null; }
        catch (Exception e) { return e; }
    }

    static void SecurityContainer()
    {
        byte[] zip = Encoding.UTF8.GetBytes("conteúdo do zip " + Secret);
        byte[] file = BackupLock.Close(zip, Password);
        Check("backup com senha abre com a mesma senha", BackupLock.Open(file, Password).SequenceEqual(zip)
            && BackupLock.Is(file) && !BackupLock.Is(zip));
        Check("acento composto e decomposto são a mesma senha",
            BackupLock.Open(file, Password.Normalize(NormalizationForm.FormD)).SequenceEqual(zip)
            && Password.Normalize(NormalizationForm.FormD) != Password.Normalize(NormalizationForm.FormC));
        Check("espaço no fim muda a senha", Caught(() => BackupLock.Open(file, Password + " ")) is WrongPasswordException);
        Check("senha errada é recusada com a mensagem certa",
            Caught(() => BackupLock.Open(file, "outra senha qualquer")) is WrongPasswordException { Message: "Senha incorreta ou arquivo danificado." });
        Check("cada arquivo usa sal e nonce próprios", !BackupLock.Close(zip, Password).AsSpan(11, 28).SequenceEqual(file.AsSpan(11, 28)));

        // Marca, iterações, sal, nonce, tag e corpo: primeiro e último byte de cada parte.
        var accepted = new List<int>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (int at in new[] { 0, 6, 7, 10, 11, 26, 27, 38, 39, 54, 55, file.Length - 1 })
        {
            byte[] bad = (byte[])file.Clone();
            bad[at] ^= 1;
            if (Caught(() => BackupLock.Open(bad, Password)) is not (WrongPasswordException or InvalidDataException)) accepted.Add(at);
        }
        Check("um byte trocado em qualquer parte é recusado", accepted.Count == 0, string.Join(",", accepted));
        Check("a recusa não trava", clock.Elapsed < TimeSpan.FromSeconds(30), clock.Elapsed.ToString());
        Check("arquivo vazio, cortado ou só com o cabeçalho é recusado",
            new[] { 0, 3, 7, 20, 55, file.Length - 1 }.All(n => Caught(() => BackupLock.Open(file[..n], Password)) is InvalidDataException or WrongPasswordException));

        clock.Restart();
        bool refused = new[] { 0, -1, 99_999, 5_000_001, int.MaxValue }.All(iterations =>
        {
            byte[] bad = (byte[])file.Clone();
            BinaryPrimitives.WriteInt32LittleEndian(bad.AsSpan(7), iterations);
            return Caught(() => BackupLock.Open(bad, Password)) is InvalidDataException;
        });
        Check("iterações fora da faixa são recusadas sem derivar a chave", refused && clock.ElapsedMilliseconds < 500, clock.Elapsed.ToString());
    }

    /// <summary>Uma pasta de dados como a do app: os arquivos sensíveis cifrados (menos os contatos, ainda legíveis).</summary>
    static string SealedData(string root)
    {
        string dir = Path.Combine(root, "pc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        foreach (var (name, text) in Originals())
            File.WriteAllBytes(Path.Combine(dir, name), name == ContactsStore.FileName
                ? Encoding.UTF8.GetBytes(text) : AtRest.Close(name, Encoding.UTF8.GetBytes(text)));
        // Ajustes antigos, com o link ainda legível.
        File.WriteAllText(Path.Combine(dir, "settings.json"), $"{{\"IcsUrls\":[\"{SecretLink}\"]}}");
        return dir;
    }

    static Dictionary<string, string> Originals() => new()
    {
        ["notes.json"] = $"[{{\"Id\":\"n\",\"Text\":\"{Secret}\"}}]",
        ["tasks.json"] = "[{\"Priority\":1}]",
        [ContactsStore.FileName] = $"[{{\"Name\":\"Mae\",\"Phone\":\"{SecretPhone}\"}}]"
    };

    static Dictionary<string, byte[]> Entries(string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        return zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var input = e.Open();
            using var copy = new MemoryStream();
            input.CopyTo(copy);
            return copy.ToArray();
        });
    }

    static bool Readable(byte[] bytes) => new[] { Secret, SecretPhone, "private-zzz999" }.Any(Encoding.UTF8.GetString(bytes).Contains);

    static int SchemaOf(Dictionary<string, byte[]> entries) =>
        JsonSerializer.Deserialize<Backup.Manifest>(new MemoryStream(entries["manifest.json"]), Settings.JsonOpt)!.Schema;

    static bool Restored(string dir) => Originals().All(o => AtRest.Text(File.ReadAllBytes(Path.Combine(dir, o.Key))) == o.Value)
        && JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path.Combine(dir, "settings.json")), Settings.JsonOpt)!
            .IcsUrls.SequenceEqual(new[] { SecretLink });

    static string Empty(string root)
    {
        string dir = Path.Combine(root, "novo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    static void SecurityProtectedExport()
    {
        string root = TempDir(); Directory.CreateDirectory(root);
        try
        {
            string source = SealedData(root), outDir = Empty(root), file = Path.Combine(outDir, "meu.tzbackup");
            Check("senha curta não gera arquivo", Caught(() => Backup.ExportProtectedTo(file, "123456789", source)) is ArgumentException
                && Directory.GetFiles(outDir).Length == 0);
            Backup.ExportProtectedTo(file, Password, source);
            Check("backup com senha é o único arquivo criado", Directory.GetFiles(outDir).SequenceEqual(new[] { file })
                && Directory.GetFiles(source, "*.tmp").Length == 0);
            Check("backup com senha não tem texto legível", BackupLock.Is(file) && !Readable(File.ReadAllBytes(file)));

            string target = Empty(root);
            var asked = new List<bool>();
            int count = Backup.StageRestore(file, target, false, _ => true, askPassword: again =>
            {
                asked.Add(again);
                return again ? Password : "senha errada demais";
            });
            Check("senha errada e depois certa restaura", count == 4 && asked.SequenceEqual(new[] { false, true }), Backup.LastMessage);
            string pending = Path.Combine(target, "restore.pending.zip");
            var staged = Entries(pending);
            Check("o agendado não tem nota, contato nem link legível", !staged.Values.Any(Readable) && SchemaOf(staged) == Backup.LocalSchemaVersion);
            Check("no disco fica só o agendado", Directory.GetFiles(target).SequenceEqual(new[] { pending }));
            Check("o backup com senha volta igual em outra pasta", Backup.ApplyPending(target) == 4 && Restored(target));

            target = Empty(root);
            asked.Clear();
            count = Backup.StageRestore(file, target, false, _ => true, askPassword: again =>
            {
                asked.Add(again);
                return again ? null : "senha errada demais";
            });
            Check("senha errada e desistência cancelam sem deixar nada", count == 0 && asked.SequenceEqual(new[] { false, true })
                && Backup.LastMessage == "Importação cancelada." && Directory.GetFiles(target).Length == 0, Backup.LastMessage);
            Check("sem como pedir a senha, recusa", Backup.StageRestore(file, target) == 0 && Backup.LastMessage!.Contains("senha"));

            string renamed = Path.Combine(outDir, "renomeado.zip");
            File.Copy(file, renamed);
            count = Backup.StageRestore(renamed, target, false, _ => true, askPassword: _ =>
            {
                File.WriteAllText(renamed, "trocado depois de escolhido");
                return Password;
            });
            Check("a senha é pedida pelo conteúdo, e o arquivo é lido uma vez só", count == 4 && Backup.ApplyPending(target) == 4 && Restored(target),
                Backup.LastMessage);
        }
        finally { Directory.Delete(root, true); }
    }

    static void SecurityArchiveKinds()
    {
        string root = TempDir(); Directory.CreateDirectory(root);
        try
        {
            string source = SealedData(root), portable = Path.Combine(root, "portatil.zip"), local = Path.Combine(root, "local.zip");

            Backup.ExportTo(portable, source, portable: true);
            var open = Entries(portable);
            Check("portátil de arquivos cifrados sai legível e no esquema 2", SchemaOf(open) == 2
                && Originals().All(o => Encoding.UTF8.GetString(open[o.Key]) == o.Value)
                && Encoding.UTF8.GetString(open["settings.json"]).Contains(SecretLink));
            string target = Empty(root);
            Check("o agendado de um portátil não fica legível", Backup.StageRestore(portable, target, trustAll: true) == 4
                && !Entries(Path.Combine(target, "restore.pending.zip")).Values.Any(Readable)
                && Backup.ApplyPending(target) == 4 && Restored(target));

            Backup.ExportTo(local, source);
            var closed = Entries(local);
            Check("local não leva nada legível e usa o esquema 3", !closed.Values.Any(Readable) && SchemaOf(closed) == 3);
            target = Empty(root);
            Check("local restaura na mesma conta", Backup.StageRestore(local, target, trustAll: true) == 4 && Backup.ApplyPending(target) == 4 && Restored(target));

            byte[] damaged = (byte[])closed["notes.json"].Clone();
            damaged[^1] ^= 1;
            string foreign = Path.Combine(root, "outra-conta.zip");
            using (var zip = ZipFile.Open(foreign, ZipArchiveMode.Create))
                foreach (var (name, bytes) in closed)
                {
                    using var output = zip.CreateEntry(name).Open();
                    output.Write(name == "notes.json" ? damaged : bytes);
                }
            target = Empty(root);
            foreach (bool withoutClipboard in new[] { false, true })
                Check($"local que não abre é recusado com o motivo (sem fixados: {withoutClipboard})",
                    Backup.StageRestore(foreign, target, withoutClipboard) == 0 && Backup.LastMessage!.Contains("só abre na conta")
                    && !Backup.LastMessage.Contains("sem fixados") && Directory.GetFiles(target).Length == 0, Backup.LastMessage);

            File.WriteAllBytes(Path.Combine(source, "notes.json"), damaged);
            string outDir = Empty(root);
            Check("arquivo que não abre faz a exportação falhar sem deixar arquivo",
                Caught(() => Backup.ExportTo(Path.Combine(outDir, "a.zip"), source, portable: true)) is IOException { Message: var m } && m.Contains("notes.json")
                && Caught(() => Backup.ExportProtectedTo(Path.Combine(outDir, "a.tzbackup"), Password, source)) is IOException
                && Caught(() => Backup.ExportTo(Path.Combine(outDir, "b.zip"), source)) is IOException
                && Directory.GetFiles(outDir).Length == 0);
        }
        finally { Directory.Delete(root, true); }
    }

    static void SecurityLeftovers()
    {
        string dir = TempDir(), backups = Path.Combine(dir, "backups"), clips = Path.Combine(dir, "clips");
        Directory.CreateDirectory(backups); Directory.CreateDirectory(clips);
        try
        {
            string note = "[{\"Id\":\"a\",\"Text\":\"" + Secret + "\"}]", id = Guid.NewGuid().ToString("N");
            string At(string name) => Path.Combine(dir, name);
            var stale = new[] { $"notes.json.{id}.tmp", "notes.json.restore-old", "notes.json.bak.restore-new", "settings.json.restore-old",
                $"restore.pending.zip.{id}.tmp", $"backups/auto-20200101.zip.{id}.tmp" }.Select(At).ToArray();
            foreach (string path in stale) { File.WriteAllText(path, note); File.SetLastWriteTimeUtc(path, new(2020, 1, 1)); }
            string now = At($"tasks.json.{id}.tmp"), other = At($"outro.json.{id}.tmp");
            File.WriteAllText(now, note);
            File.WriteAllText(other, note); File.SetLastWriteTimeUtc(other, new(2020, 1, 1));

            byte[] png = [137, 80, 78, 71, 13, 10, 26, 10, .. Encoding.UTF8.GetBytes(Secret)];
            string failed = At($"restore.pending.zip.{id}.failed.zip"), auto = Path.Combine(backups, "auto-20200101.zip"), clip = Path.Combine(clips, id + ".png");
            CreateBackupZip(failed, ("notes.json", note));
            // Uma tarefa inválida e um arquivo desconhecido não podem deixar o resto legível, nem se perder.
            CreateBackupZip(auto, ("notes.json", note), ("tasks.json", "[{\"Priority\":7}]"), ("clipboard.json", note), ("nova.txt", "de outra versão"));
            using (var zip = ZipFile.Open(auto, ZipArchiveMode.Update))
            using (var image = zip.CreateEntry("clips/" + id + ".png").Open()) image.Write(png);
            File.WriteAllBytes(clip, png);
            File.WriteAllText(At("clipboard.json"), note);

            File.WriteAllText(At("restore.journal"), "{}");
            Backup.SealLeftovers(dir);
            Check("com uma restauração em andamento, as cópias dela ficam", File.Exists(stale[1]) && File.Exists(stale[2]) && !File.Exists(stale[0]));
            File.Delete(At("restore.journal"));
            Backup.SealLeftovers(dir);
            Backup.SealOldBackups(backups);
            AtRest.SealAll(dir);

            Check("sobras antigas saem; a gravação de agora e o que não é nosso ficam", !stale.Any(File.Exists) && File.Exists(now) && File.Exists(other));
            Check("restauração recusada fica cifrada", !Entries(failed).Values.Any(Readable) && AtRest.Text(Entries(failed)["notes.json"]) == note);
            var entries = Entries(auto);
            Check("backup com item inválido também é cifrado, sem perder nada", !entries.Values.Any(Readable) && entries.Count == 5
                && AtRest.Text(entries["clipboard.json"]) == note && AtRest.Text(entries["tasks.json"]) == "[{\"Priority\":7}]"
                && Encoding.UTF8.GetString(entries["nova.txt"]) == "de outra versão" && Dpapi.Unprotect(entries["clips/" + id + ".png"]).SequenceEqual(png));
            Check("imagem fixada e fixados do formato antigo ficam cifrados", Dpapi.Unprotect(File.ReadAllBytes(clip)).SequenceEqual(png)
                && AtomicFile.ReadJson<List<ClipItem>>(At("clipboard.json")).Single().Text == Secret && !Readable(File.ReadAllBytes(At("clipboard.json"))));
        }
        finally { AtomicFile.Reset(); Directory.Delete(dir, true); }
    }

    static void SecurityOldAutoBackups()
    {
        string previous = Settings.DataDir;
        bool ephemeral = Settings.Ephemeral, auto = Settings.Current.AutoBackup;
        string root = TempDir(); Directory.CreateDirectory(root);
        try
        {
            string dir = SealedData(root), backups = Path.Combine(dir, "backups");
            Directory.CreateDirectory(backups);
            string old = Path.Combine(backups, "auto-20200101.zip"), broken = Path.Combine(backups, "auto-20200102.zip");
            var names = Originals().Keys.Append("settings.json").ToArray();
            CreateBackupZip(old, Originals().Select(o => (o.Key, o.Value))
                .Append(("manifest.json", BackupManifestJson(names))).Append(("settings.json", $"{{\"IcsUrls\":[\"{SecretLink}\"]}}")).ToArray());
            File.WriteAllText(broken, "não é um zip " + Secret);
            byte[] plain = File.ReadAllBytes(old), bad = File.ReadAllBytes(broken);
            Settings.DataDir = dir;
            Settings.Current.AutoBackup = true;

            Settings.Ephemeral = true;
            Check("sessão de ferramenta não cria nem regrava backup", Backup.AutoBackupIfDue() == null
                && File.ReadAllBytes(old).SequenceEqual(plain) && Directory.GetFiles(backups).Length == 2);

            Settings.Ephemeral = false;
            string? today = Backup.AutoBackupIfDue();
            var sealedOld = Entries(old);
            Check("automático antigo é regravado cifrado", today != null && !sealedOld.Values.Any(Readable) && SchemaOf(sealedOld) == 3);
            Check("o que não dá para conferir fica como estava, e nada é apagado", File.ReadAllBytes(broken).SequenceEqual(bad)
                && Directory.GetFiles(backups).Length == 3);
            byte[] once = File.ReadAllBytes(old);
            Backup.AutoBackupIfDue();
            Check("é regravado uma vez só", File.ReadAllBytes(old).SequenceEqual(once));
            Backup.OpenOldBackups(backups);
            var opened = Entries(old);
            Check("ao voltar de versão, o automático fica legível e no formato que ela aceita", SchemaOf(opened) == 2
                && Originals().All(o => Encoding.UTF8.GetString(opened[o.Key]).TrimStart('\ufeff') == o.Value) && SchemaOf(Entries(today!)) == 2);
            Backup.SealOldBackups(backups);
            Check("e volta a ser cifrado na versão nova", !Entries(old).Values.Any(Readable) && SchemaOf(Entries(old)) == 3);
            string target = Empty(root);
            Check("o regravado ainda restaura", Backup.StageRestore(old, target, trustAll: true) == 4 && Backup.ApplyPending(target) == 4 && Restored(target),
                Backup.LastMessage);
        }
        finally
        {
            Settings.Ephemeral = ephemeral;
            Settings.DataDir = previous;
            Settings.Current.AutoBackup = auto;
            Directory.Delete(root, true);
        }
    }
}
