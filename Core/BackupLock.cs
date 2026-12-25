using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace TzOrbity;

/// <summary>Senha errada e arquivo adulterado são indistinguíveis no GCM: a mensagem diz os dois.</summary>
internal sealed class WrongPasswordException() : Exception("Senha incorreta ou arquivo danificado.");

/// <summary>
/// O backup com senha: um zip cifrado com AES-256-GCM, com a chave derivada da senha (PBKDF2). Diferente do backup local
/// (DPAPI), abre em qualquer PC. Formato: marca, iterações (int32 LE), sal, nonce, tag e o texto cifrado; tudo antes da
/// tag entra na autenticação.
/// </summary>
internal static class BackupLock
{
    internal const int MinLength = 10;
    const int Iterations = 600_000, MinIterations = 100_000, MaxIterations = 5_000_000;
    const int SaltSize = 16, NonceSize = 12, TagSize = 16, KeySize = 32;
    const long MaxSize = 64L << 20;
    static readonly byte[] Magic = Encoding.ASCII.GetBytes("TZBKP1\n");
    static readonly int Signed = Magic.Length + sizeof(int) + SaltSize + NonceSize, Header = Signed + TagSize;

    /// <summary>O que impede usar esta senha; null = serve. Conta caracteres de verdade: um emoji ou um "é" decomposto vale um.</summary>
    internal static string? Problem(string password)
    {
        try
        {
            return password.Normalize(NormalizationForm.FormC).EnumerateRunes().Count() < MinLength
                ? $"A senha precisa ter pelo menos {MinLength} caracteres." : null;
        }
        catch (ArgumentException) { return "A senha tem um caractere inválido."; }
    }

    internal static bool Is(ReadOnlySpan<byte> file) => file.StartsWith(Magic);

    internal static bool Is(string path)
    {
        using var file = File.OpenRead(path);
        Span<byte> start = stackalloc byte[Magic.Length];
        return file.ReadAtLeast(start, start.Length, false) == start.Length && Is(start);
    }

    internal static byte[] Close(byte[] zip, string password)
    {
        if (zip.LongLength + Header > MaxSize) throw new InvalidDataException("Backup grande demais para ter senha.");
        var file = new byte[Header + zip.Length];
        var head = file.AsSpan(0, Signed);
        Magic.CopyTo(head);
        BinaryPrimitives.WriteInt32LittleEndian(head[Magic.Length..], Iterations);
        var salt = head.Slice(Magic.Length + sizeof(int), SaltSize);
        var nonce = head[^NonceSize..];
        RandomNumberGenerator.Fill(salt);
        RandomNumberGenerator.Fill(nonce);
        byte[] key = Key(password, salt, Iterations);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, zip, file.AsSpan(Header), file.AsSpan(Signed, TagSize), head);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
        return file;
    }

    /// <exception cref="WrongPasswordException">A autenticação falhou.</exception>
    /// <exception cref="InvalidDataException">Não é um backup com senha que dê para tentar abrir.</exception>
    internal static byte[] Open(byte[] file, string password)
    {
        if (!Is(file) || file.Length <= Header || file.LongLength > MaxSize)
            throw new InvalidDataException("Backup com senha incompleto ou grande demais.");
        var head = file.AsSpan(0, Signed);
        // Conferido antes de derivar a chave: um arquivo hostil não pode travar o app.
        int iterations = BinaryPrimitives.ReadInt32LittleEndian(head[Magic.Length..]);
        if (iterations is < MinIterations or > MaxIterations) throw new InvalidDataException("Backup com senha danificado.");
        byte[] key = Key(password, head.Slice(Magic.Length + sizeof(int), SaltSize), iterations);
        try
        {
            var zip = new byte[file.Length - Header];
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(head[^NonceSize..], file.AsSpan(Header), file.AsSpan(Signed, TagSize), zip, head);
            return zip;
        }
        catch (AuthenticationTagMismatchException) { throw new WrongPasswordException(); }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    static byte[] Key(string password, ReadOnlySpan<byte> salt, int iterations)
    {
        // NFC: o mesmo acento digitado de dois jeitos é a mesma senha. Sem cortar espaços.
        byte[] bytes = Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormC));
        try { return Rfc2898DeriveBytes.Pbkdf2(bytes, salt, iterations, HashAlgorithmName.SHA256, KeySize); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}
