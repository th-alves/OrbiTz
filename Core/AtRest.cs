using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace TzOrbity;

/// <summary>O arquivo está cifrado e este Windows não o abre: outra conta, senha redefinida à força, ou o arquivo estragou.</summary>
public sealed class LockedDataException(string message, Exception inner) : IOException(message, inner);

/// <summary>
/// Notas, tarefas, agenda, contatos, bandeja, água e foco ficam cifrados no disco: uma cópia da pasta, um disco retirado ou
/// outra conta do PC não os lê. O conteúdo vai em AES-256-GCM com uma chave nova a cada gravação, e só a chave passa pelo
/// DPAPI da conta do Windows: cifrar tudo por ele custa uns 85 ms por MB, com a janela esperando. Os nomes dos arquivos não mudam. Um arquivo legível, de uma
/// versão anterior ou de um backup portátil, continua valendo e é cifrado na próxima abertura.
/// </summary>
internal static class AtRest
{
    /// <summary>A primeira versão que lê os arquivos cifrados. Voltar para uma anterior exige abri-los antes (<see cref="OpenAll"/>).</summary>
    internal static readonly Version Since = new(4, 14, 0);

    static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "notes.json", "tasks.json", "events.json", "tray.json", "water.json", "focus-history.json", ContactsStore.FileName,
        "clipboard.json"   // fixados do formato antigo, até o cofre (clipboard.bin) existir
    };
    // Marca, tamanho da chave protegida (int32 LE), chave protegida, nonce, tag e o texto cifrado.
    static readonly byte[] Mark = Encoding.ASCII.GetBytes("TZ-DPAPI-1\n");
    const int KeySize = 32, NonceSize = 12, TagSize = 16;

    /// <summary>Ligado ao voltar para uma versão que não lê a cifra: o que ainda for gravado até o app fechar sai legível.</summary>
    static volatile bool _off;

    internal static bool Covers(string path)
    {
        string name = Path.GetFileName(path);
        return Names.Contains(IsCopy(name) ? name[..^4] : name);
    }
    static bool IsCopy(string path) => path.EndsWith(".bak", StringComparison.OrdinalIgnoreCase);
    internal static bool IsSealed(ReadOnlySpan<byte> bytes) => bytes.StartsWith(Mark);

    /// <summary>O que vai para o disco em <paramref name="path"/>. Devolve o mesmo array quando não há o que cifrar.</summary>
    internal static byte[] Close(string path, byte[] bytes)
    {
        if (_off || !Covers(path) || IsSealed(bytes)) return bytes;
        try { return Lock(bytes); }
        // Sem a cifra do Windows, perder o que a pessoa escreveu seria pior.
        catch (Exception e) when (e is InvalidOperationException or CryptographicException) { Log.Write($"{Path.GetFileName(path)} não foi cifrado: {e.Message}"); return bytes; }
    }

    /// <summary>O conteúdo legível. Devolve o mesmo array quando ele já estava legível.</summary>
    /// <exception cref="LockedDataException">Está cifrado e não abre nesta conta do Windows.</exception>
    internal static byte[] Open(byte[] bytes)
    {
        if (!IsSealed(bytes)) return bytes;
        try { return Unlock(bytes); }
        catch (Exception e) when (e is InvalidOperationException or CryptographicException or ArgumentException) { throw new LockedDataException("Cifrado por outra conta do Windows, ou danificado.", e); }
    }

    static byte[] Lock(byte[] plain)
    {
        byte[] key = RandomNumberGenerator.GetBytes(KeySize);
        try
        {
            byte[] wrapped = Dpapi.Protect(key);
            int head = Mark.Length + sizeof(int) + wrapped.Length + NonceSize;
            var file = new byte[head + TagSize + plain.Length];
            Mark.CopyTo(file, 0);
            BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(Mark.Length), wrapped.Length);
            wrapped.CopyTo(file, Mark.Length + sizeof(int));
            var nonce = file.AsSpan(head - NonceSize, NonceSize);
            RandomNumberGenerator.Fill(nonce);
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, plain, file.AsSpan(head + TagSize), file.AsSpan(head, TagSize), file.AsSpan(0, head));
            return file;
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    // Um arquivo cortado ou com tamanhos absurdos cai em ArgumentException, tratada em Open.
    static byte[] Unlock(byte[] file)
    {
        int at = Mark.Length + sizeof(int), size = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(Mark.Length));
        byte[] key = Dpapi.Unprotect(file.AsSpan(at, size).ToArray());
        try
        {
            int head = at + size + NonceSize;
            var plain = new byte[file.AsSpan(head + TagSize).Length];
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(file.AsSpan(head - NonceSize, NonceSize), file.AsSpan(head + TagSize), file.AsSpan(head, TagSize), plain, file.AsSpan(0, head));
            return plain;
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    /// <summary>Texto do conteúdo legível, com ou sem BOM (o mesmo que File.ReadAllText fazia).</summary>
    internal static string Text(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(Open(bytes)), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>Cifra o que uma versão anterior deixou legível nestas pastas, inclusive as cópias .bak. Um arquivo que falhar fica como estava.</summary>
    internal static void SealAll(params string[] dirs)
    {
        // O .bak primeiro. Se a luz cair entre os dois e a pessoa instalar uma versão antiga, ela lê o principal; na ordem
        // contrária, trocaria o principal, que não entende, pelo .bak mais velho.
        foreach (string path in Files(dirs).OrderByDescending(IsCopy))
            try
            {
                AtomicFile.Rewrite(path, plain =>
                {
                    byte[] closed = Close(path, plain);
                    // Só troca o arquivo depois de provar que dá para abrir de volta.
                    return ReferenceEquals(closed, plain) || Open(closed).AsSpan().SequenceEqual(plain) ? closed : plain;
                });
            }
            catch (Exception e) { Log.Write($"cifrar {Path.GetFileName(path)}: {e.Message}"); }
    }

    /// <summary>
    /// Deixa tudo legível para uma versão anterior a <see cref="Since"/>, que recusaria os arquivos cifrados e não abriria.
    /// false = algum não abriu: não troque de versão. Nesse caso o que já tinha sido aberto volta a ser cifrado.
    /// </summary>
    internal static bool OpenAll(params string[] dirs)
    {
        _off = true;
        try
        {
            foreach (string path in Files(dirs).OrderBy(IsCopy))
                try { AtomicFile.Rewrite(path, Open); }
                // Uma cópia .bak estragada não prende ninguém nesta versão: os principais, que vêm antes, abriram.
                catch (LockedDataException e) when (IsCopy(path))
                { Log.Write($"{Path.GetFileName(path)} ficou cifrado: {e.Message}"); }
            return true;
        }
        catch (Exception e)
        {
            Log.Write("abrir os dados para a versão anterior: " + e.Message);
            _off = false;
            SealAll(dirs);
            return false;
        }
    }

    static IEnumerable<string> Files(string[] dirs) => dirs.Distinct(StringComparer.OrdinalIgnoreCase)
        .SelectMany(dir => Names.Select(name => Path.Combine(dir, name))).SelectMany(path => new[] { path, path + ".bak" })
        .Where(File.Exists).ToList();
}
