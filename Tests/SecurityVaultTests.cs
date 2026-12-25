using System.Text;
using System.IO;

namespace TzOrbity.Tests;

static partial class Program
{
    static void SecurityVaultTests()
    {
        Console.WriteLine("segurança: dados cifrados no disco");
        string previousDir = Settings.DataDir;
        bool previousEphemeral = Settings.Ephemeral;
        string dir = TempDir(); Directory.CreateDirectory(dir);
        try
        {
            AtomicFile.Reset();
            Settings.Ephemeral = false;
            Settings.DataDir = dir;
            VaultSealing(dir);
            VaultLocked(dir);
            VaultDowngrade(dir);
            VaultRules();
        }
        finally
        {
            AtomicFile.Reset();
            Settings.Ephemeral = true;
            Settings.DataDir = previousDir;
            Settings.Ephemeral = previousEphemeral;
            Directory.Delete(dir, true);
        }
    }

    static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);
    static bool SealedOnDisk(string path) => AtRest.IsSealed(File.ReadAllBytes(path));
    static string DiskText(string path) => AtRest.Text(File.ReadAllBytes(path));
    // Marca certa com o miolo estragado: é o que a DPAPI recusa, como um arquivo de outra conta.
    static byte[] Foreign() => [.. Utf8("TZ-DPAPI-1\n"), .. Enumerable.Range(1, 96).Select(i => (byte)i)];
    static string[] Copies(string dir, string name) => Directory.GetFiles(dir, name + ".locked-*");

    static void VaultSealing(string dir)
    {
        string path = Path.Combine(dir, "notes.json");
        byte[] plain = Utf8(NewNotes), closed = AtRest.Close(path, plain);
        Check("cifra e abre de volta", AtRest.IsSealed(closed) && AtRest.Open(closed).SequenceEqual(plain) && AtRest.Text(closed) == NewNotes);
        Check("cifrar de novo não muda nada", ReferenceEquals(AtRest.Close(path, closed), closed));
        Check("ajustes não são cifrados", ReferenceEquals(AtRest.Close(Path.Combine(dir, "settings.json"), plain), plain));

        var store = new JsonStore<List<Note>>("notes");
        store.Data.Add(new Note { Id = "n1", Text = "segredo-do-cofre" });
        store.Save(); store.Flush();
        Check("a nota gravada não aparece no disco", SealedOnDisk(path) && !Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("segredo-do-cofre"));
        Check("a nota cifrada volta a carregar", AtomicFile.ReadJson<List<Note>>(path).SingleOrDefault()?.Text == "segredo-do-cofre");

        File.WriteAllText(path, NewNotes, new UTF8Encoding(true));
        File.WriteAllText(path + ".bak", OldNotes);
        string settings = Path.Combine(dir, "settings.json");
        File.WriteAllText(settings, "{}");
        Check("arquivo legível com BOM, de versão anterior, carrega", AtomicFile.ReadJson<List<Note>>(path).SingleOrDefault()?.Id == "new");
        AtRest.SealAll(dir);
        Check("SealAll cifra o principal e o .bak", SealedOnDisk(path) && SealedOnDisk(path + ".bak")
            && DiskText(path) == NewNotes && DiskText(path + ".bak") == OldNotes);
        // Queda de luz entre um arquivo e outro: uma versão antiga instalada à mão trocaria o principal pelo .bak mais velho.
        File.WriteAllText(path, NewNotes); File.WriteAllText(path + ".bak", OldNotes);
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) AtRest.SealAll(dir);
        Check("o .bak é cifrado antes do principal", File.ReadAllText(path) == NewNotes && SealedOnDisk(path + ".bak"));
        AtRest.SealAll(dir);

        byte[] big = new byte[8 << 20], whole = AtRest.Close(path, big);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        bool same = AtRest.Open(AtRest.Close(path, big)).AsSpan().SequenceEqual(big);
        Check("8 MB cifram e abrem sem travar a janela", same && clock.ElapsedMilliseconds < 500, clock.ElapsedMilliseconds + " ms");
        var small = AtRest.Close(path, Utf8(NewNotes));
        bool Refused(byte[] bytes) { try { AtRest.Open(bytes); return false; } catch (LockedDataException) { return true; } }
        Check("cortado ou alterado em qualquer ponto não abre, e nunca derruba o app", Enumerable.Range(11, small.Length - 11).All(n => Refused(small[..n]))
            && Enumerable.Range(11, small.Length - 11).Where(i => i < 20 || i % 7 == 0 || i > small.Length - 80).All(i => { var bad = (byte[])small.Clone(); bad[i] ^= 0x81; return Refused(bad); }));

        byte[] first = File.ReadAllBytes(path), second = File.ReadAllBytes(path + ".bak");
        AtRest.SealAll(dir);
        Check("SealAll de novo não regrava", File.ReadAllBytes(path).SequenceEqual(first) && File.ReadAllBytes(path + ".bak").SequenceEqual(second));
        Check("SealAll não toca nos ajustes nem deixa temporários", File.ReadAllText(settings) == "{}" && Directory.GetFiles(dir, "*.tmp").Length == 0);
    }

    static void VaultLocked(string dir)
    {
        string path = Path.Combine(dir, "notes.json"), bak = path + ".bak";
        File.WriteAllBytes(path, Foreign());
        File.WriteAllText(bak, OldNotes);
        Settings.Ephemeral = true;
        Check("sessão de ferramenta lê o .bak sem gravar", AtomicFile.ReadJson<List<Note>>(path).SingleOrDefault()?.Id == "old"
            && File.ReadAllBytes(path).SequenceEqual(Foreign()) && Copies(dir, "notes.json").Length == 0);
        Settings.Ephemeral = false;
        AtomicFile.Reset();

        Check("principal que não abre recupera o .bak", AtomicFile.ReadJson<List<Note>>(path).SingleOrDefault()?.Id == "old");
        Check("e a pessoa fica sabendo", AtomicFile.RecoveredFiles.SequenceEqual(new[] { Path.GetFullPath(path) }));
        Check("guardando antes uma cópia do que não abriu", Copies(dir, "notes.json") is [var copy] && File.ReadAllBytes(copy).SequenceEqual(Foreign()));
        Check("o reparo sai cifrado", SealedOnDisk(path) && DiskText(path) == OldNotes && !AtomicFile.HasUnreadableFiles);
        foreach (string old in Copies(dir, "notes.json")) File.Delete(old);

        File.WriteAllBytes(path, Foreign());
        File.WriteAllBytes(bak, Foreign());
        AtomicFile.CheckSealed(dir);
        Check("principal e .bak que não abrem ficam marcados", AtomicFile.OnlyLocked && AtomicFile.LockedFiles.SequenceEqual(new[] { Path.GetFullPath(path) }));
        bool refused = false;
        try { AtomicFile.Write(path, Utf8(NewNotes)); }
        catch (IOException) { refused = true; }
        Check("sem gravar por cima deles", refused && File.ReadAllBytes(path).SequenceEqual(Foreign()));

        // Sem permissão de renomear o principal, o .bak já movido volta.
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            Check("nome que não troca desfaz tudo", !AtomicFile.SetAsideLocked() && File.Exists(path) && File.Exists(bak)
                && Directory.GetFiles(dir, "*.locked-*").Length == 0 && AtomicFile.OnlyLocked);

        Check("pôr de lado guarda principal e .bak", AtomicFile.SetAsideLocked() && !File.Exists(path) && !File.Exists(bak)
            && Copies(dir, "notes.json").Length == 1 && Copies(dir, "notes.json.bak").Length == 1 && !AtomicFile.HasUnreadableFiles
            && AtomicFile.LockedFiles.Count == 0);
        AtomicFile.Write(path, AtRest.Close(path, Utf8(NewNotes)));
        Check("e volta a gravar", DiskText(path) == NewNotes);

        string corrupt = Path.Combine(dir, "tasks.json");
        File.WriteAllBytes(corrupt, AtRest.Close(corrupt, Utf8("[")));
        AtomicFile.ReadJson<List<TaskItem>>(corrupt);
        Check("cifrado com JSON quebrado é corrompido, não trancado", AtomicFile.HasUnreadableFiles && !AtomicFile.OnlyLocked && !AtomicFile.SetAsideLocked());
        File.Delete(corrupt);
        AtomicFile.Reset();

        File.WriteAllText(Path.Combine(dir, "water.json.locked-20260101000000-2"), "x");
        Settings.DeleteUserData(dir);
        Check("Excluir dados apaga as cópias guardadas", Directory.GetFiles(dir, "*.locked-*").Length == 0);
    }

    static void VaultDowngrade(string dir)
    {
        string other = Path.Combine(dir, "antiga"); Directory.CreateDirectory(other);
        string notes = Path.Combine(dir, "notes.json"), tasks = Path.Combine(other, "tasks.json"), broken = Path.Combine(dir, "events.json");
        File.WriteAllBytes(notes, AtRest.Close(notes, Utf8(NewNotes)));
        File.WriteAllBytes(notes + ".bak", AtRest.Close(notes, Utf8(OldNotes)));
        File.WriteAllBytes(tasks, AtRest.Close(tasks, Utf8("[]")));
        try
        {
            Check("OpenAll deixa tudo legível", AtRest.OpenAll(dir, other) && File.ReadAllText(notes) == NewNotes
                && File.ReadAllText(notes + ".bak") == OldNotes && File.ReadAllText(tasks) == "[]");
            AtRest.SealAll(dir, other);
            Check("e nada volta a cifrar até o app fechar", !SealedOnDisk(notes) && !SealedOnDisk(tasks));
        }
        finally
        {
            // Um OpenAll que falha religa a cifra: os testes seguintes precisam dela.
            File.WriteAllBytes(broken, Foreign());
            Check("OpenAll com um arquivo que não abre desiste", !AtRest.OpenAll(dir, other));
        }
        Check("e os outros continuam cifrados", SealedOnDisk(notes) && SealedOnDisk(notes + ".bak") && SealedOnDisk(tasks)
            && File.ReadAllBytes(broken).SequenceEqual(Foreign()));
    }

    static void VaultRules()
    {
        Check("versões anteriores à cifra pedem os dados abertos", UpdatePlan.NeedsPlainData("4.13.1") && UpdatePlan.NeedsPlainData("3.4.0")
            && UpdatePlan.NeedsPlainData("?") && !UpdatePlan.NeedsPlainData("4.14.0") && !UpdatePlan.NeedsPlainData("5.0.0"));
        string[] standard = { @"C:\d\Atual", @"C:\d\Antiga" };
        Check("cifra a pasta em uso e as dos nomes antigos", Settings.SealDirs(standard[0], standard, false).Distinct().SequenceEqual(standard));
        Check("com a versão antiga instalada, a pasta dela fica de fora", Settings.SealDirs(standard[0], standard, true).SequenceEqual(new[] { standard[0] })
            && Settings.SealDirs(standard[1], standard, true).Length == 0);
        Check("pasta fora do padrão não alcança as outras", Settings.SealDirs(@"C:\portatil", standard, false).SequenceEqual(new[] { @"C:\portatil" }));
    }
}
