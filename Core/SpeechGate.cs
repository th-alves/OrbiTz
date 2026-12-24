using System.Text;

namespace TzOrbity;

/// <summary>
/// Diz quando a pessoa começou e terminou de falar, pelo volume do microfone. O limiar acompanha o ruído da sala e o volume
/// da própria voz: TV e ventilador, bem mais baixos que ela, contam como silêncio.
/// Pura: recebe o volume de cada pedaço de áudio e a duração dele.
/// </summary>
public sealed class SpeechGate(int longest = SpeechGate.Longest)
{
    /// <summary>Em ms: fala mínima, silêncio que encerra (folgado, para quem para e pensa no meio da frase) e teto.</summary>
    public const int Speech = 250, Pause = 1_800, Longest = 60_000;
    const int Snap = 900;       // um estalo seguido deste silêncio não conta

    double _floor = double.NaN, _loud;
    int _spoken, _quiet, _total;

    public bool Started => _spoken >= Speech;
    /// <summary>Há quantos ms não se ouve voz.</summary>
    public int Quiet => _quiet;
    /// <summary>Do começo da primeira palavra ao fim da última, em ms.</summary>
    public int Span => Started ? Speech + _total - Math.Min(_quiet, _total) : 0;
    /// <summary>Terminou de falar (ou falou demais): o que foi gravado já pode ser usado.</summary>
    public bool Ended => Started && (_quiet >= Pause || _total >= longest);

    public void Push(double level, int ms)
    {
        if (Ended) return;
        if (double.IsNaN(_floor)) _floor = Math.Min(level, .02);
        _loud *= Math.Pow(.98, ms / 50.0);
        bool voice = level > Math.Max(Math.Max(.008, _floor * 2.8), _loud * .15);
        if (voice) { _spoken += ms; _quiet = 0; _loud = Math.Max(_loud, level); }
        else
        {
            _quiet += ms;
            _floor = _floor * .9 + level * .1;
            if (!Started && _quiet >= Snap) _spoken = 0;           // um estalo não é o começo de uma frase
        }
        if (Started) _total += ms;
    }

    /// <summary>Volume de um pedaço de áudio de 16 bits, de 0 a 1.</summary>
    public static double Level(ReadOnlySpan<byte> pcm)
    {
        double sum = 0;
        int n = pcm.Length / 2;
        for (int i = 0; i < n; i++)
        {
            double v = BitConverter.ToInt16(pcm.Slice(i * 2, 2)) / 32768.0;
            sum += v * v;
        }
        return n == 0 ? 0 : Math.Sqrt(sum / n);
    }

    /// <summary>Embrulha áudio mono de 16 bits num arquivo WAV.</summary>
    public static byte[] Wav(ReadOnlySpan<byte> pcm, int rate)
    {
        using var ms = new MemoryStream(44 + pcm.Length);
        using var w = new BinaryWriter(ms, Encoding.ASCII);
        w.Write("RIFF"u8); w.Write(36 + pcm.Length); w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(pcm.Length); w.Write(pcm);
        w.Flush();
        return ms.ToArray();
    }
}
