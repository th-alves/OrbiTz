namespace TzOrbity;

/// <summary>
/// O "E aí, Orb" na voz do usuário. O reconhecedor do Windows só sabe dizer se uma frase parece da lista; ele perde chamados
/// de verdade e aceita ruído. Aqui a comparação é com gravações da própria pessoa: o som vira uma sequência de timbres
/// (<see cref="Features"/>), e duas sequências são alinhadas no tempo para medir o quanto diferem (<see cref="Distance"/>).
/// Pura: sem microfone e sem disco. Só os timbres são guardados, nunca o som.
/// </summary>
public static class CallPrint
{
    public const int Rate = 16000, Hop = 160, Frame = 400;
    public const int Coefs = 12, Dims = Coefs * 2;
    const int Fft = 512, Bands = 24;
    /// <summary>Faixa que até um fone Bluetooth transmite.</summary>
    const double Low = 120, High = 3800;

    static readonly float[] Window = Enumerable.Range(0, Frame).Select(i => (float)(.54 - .46 * Math.Cos(2 * Math.PI * i / (Frame - 1)))).ToArray();
    static readonly float[][] Mel = Filters();
    static readonly float[][] Dct = Enumerable.Range(1, Coefs).Select(k => Enumerable.Range(0, Bands).Select(b =>
        (float)((1 + 11 * Math.Sin(Math.PI * k / 22)) * Math.Cos(Math.PI * k * (b + .5) / Bands))).ToArray()).ToArray();

    static float[][] Filters()
    {
        static double ToMel(double hz) => 2595 * Math.Log10(1 + hz / 700);
        static double ToHz(double mel) => 700 * (Math.Pow(10, mel / 2595) - 1);
        double a = ToMel(Low), b = ToMel(High);
        var edges = Enumerable.Range(0, Bands + 2).Select(i => ToHz(a + (b - a) * i / (Bands + 1)) * Fft / Rate).ToArray();
        return Enumerable.Range(0, Bands).Select(m => Enumerable.Range(0, Fft / 2 + 1).Select(k =>
            (float)Math.Max(0, Math.Min((k - edges[m]) / (edges[m + 1] - edges[m]), (edges[m + 2] - k) / (edges[m + 2] - edges[m + 1])))).ToArray()).ToArray();
    }

    /// <summary>A energia de um quadro de 25 ms em cada uma das 24 faixas de som.</summary>
    public static float[] Timbre(ReadOnlySpan<float> pcm)
    {
        Span<float> re = stackalloc float[Fft], im = stackalloc float[Fft];
        re.Clear(); im.Clear();
        for (int i = 0; i < Frame; i++) re[i] = (pcm[i] - (i > 0 ? .97f * pcm[i - 1] : 0)) * Window[i];
        Transform(re, im);
        var bands = new float[Bands];
        for (int m = 0; m < Bands; m++)
        {
            float sum = 0;
            var filter = Mel[m];
            for (int k = 0; k <= Fft / 2; k++) if (filter[k] > 0) sum += filter[k] * (re[k] * re[k] + im[k] * im[k]);
            bands[m] = sum;
        }
        return bands;
    }

    /// <summary>
    /// Tudo o que fica muito abaixo da voz conta como o mesmo silêncio. Sem isso, o chiado de um ventilador virava timbre e
    /// o chamado não se parecia com o aprendido na sala quieta.
    /// </summary>
    const float Floor = .03f;

    /// <summary>12 coeficientes cepstrais por quadro. O volume fica de fora.</summary>
    static float[] Cepstra(IReadOnlyList<float[]> timbres, int from, int count)
    {
        var tops = new float[count];
        for (int i = 0; i < count; i++) foreach (float e in timbres[from + i]) tops[i] = Math.Max(tops[i], e);
        Array.Sort(tops);
        float floor = tops[count * 9 / 10] * Floor + 1e-9f;
        var to = new float[count * Coefs];
        Span<float> log = stackalloc float[Bands];
        for (int i = 0; i < count; i++)
        {
            for (int m = 0; m < Bands; m++) log[m] = MathF.Log(timbres[from + i][m] + floor);
            for (int k = 0; k < Coefs; k++) { float sum = 0; var row = Dct[k]; for (int m = 0; m < Bands; m++) sum += row[m] * log[m]; to[i * Coefs + k] = sum; }
        }
        return to;
    }

    static void Transform(Span<float> re, Span<float> im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double step = -2 * Math.PI / len;
            for (int k = 0; k < len / 2; k++)
            {
                float wr = (float)Math.Cos(step * k), wi = (float)Math.Sin(step * k);
                for (int i = k; i < n; i += len)
                {
                    int j = i + len / 2;
                    float xr = re[j] * wr - im[j] * wi, xi = re[j] * wi + im[j] * wr;
                    re[j] = re[i] - xr; im[j] = im[i] - xi;
                    re[i] += xr; im[i] += xi;
                }
            }
        }
    }

    /// <summary>
    /// Os quadros de um trecho prontos para comparar: sem a média do trecho (que é o microfone e a sala, não a fala), na
    /// mesma escala, e com a variação de um quadro para o outro.
    /// </summary>
    public static float[] Features(IReadOnlyList<float[]> timbres, int from, int count)
    {
        var to = new float[count * Dims];
        var cepstra = Cepstra(timbres, from, count);
        for (int k = 0; k < Coefs; k++)
        {
            double sum = 0, square = 0;
            for (int i = 0; i < count; i++) { double v = cepstra[i * Coefs + k]; sum += v; square += v * v; }
            double mean = sum / count, spread = Math.Sqrt(Math.Max(1e-6, square / count - mean * mean));
            for (int i = 0; i < count; i++) to[i * Dims + k] = (float)((cepstra[i * Coefs + k] - mean) / spread);
        }
        for (int i = 0; i < count; i++)
        {
            int a = Math.Max(0, i - 2) * Dims, b = Math.Min(count - 1, i + 2) * Dims;
            for (int k = 0; k < Coefs; k++) to[i * Dims + Coefs + k] = (to[b + k] - to[a + k]) * .6f;
        }
        return to;
    }

    /// <summary>
    /// A partir de onde o molde pesa mais: é no fim, no "Orb", que o chamado se distingue de "e aí, tudo bem" e "e aí, ó".
    /// </summary>
    const double Ending = .5, Tail = .25;

    /// <summary>
    /// O quanto dois trechos diferem, com o tempo alinhado: um pode ter sido dito mais devagar. Acima de
    /// <paramref name="stop"/> já não interessa, e devolve infinito.
    /// </summary>
    public static double Distance(float[] a, float[] b, double stop = double.PositiveInfinity)
    {
        int n = a.Length / Dims, m = b.Length / Dims;
        if (n == 0 || m == 0 || Math.Max(n, m) > 1.7 * Math.Min(n, m)) return double.PositiveInfinity;
        int band = Math.Max(Math.Abs(n - m) + 4, Math.Max(n, m) / 5);
        var last = new float[m + 1]; var now = new float[m + 1];
        var lastEnd = new float[m + 1]; var nowEnd = new float[m + 1];
        int turn = (int)(n * Ending);
        Array.Fill(last, float.PositiveInfinity);
        last[0] = 0;
        float limit = (float)(stop / (1 - Tail) * (n + m));
        for (int i = 1; i <= n; i++)
        {
            Array.Fill(now, float.PositiveInfinity);
            int mid = i * m / n, from = Math.Max(1, mid - band), to = Math.Min(m, mid + band);
            float least = float.PositiveInfinity;
            for (int j = from; j <= to; j++)
            {
                float d = Gap(a.AsSpan((i - 1) * Dims, Dims), b.AsSpan((j - 1) * Dims, Dims));
                // A diagonal anda nos dois e pesa dobrado: o total é sempre n + m, e trechos de tamanhos diferentes se comparam.
                float v = last[j - 1] + 2 * d, end = lastEnd[j - 1], w = 2 * d;
                if (last[j] + d < v) { v = last[j] + d; end = lastEnd[j]; w = d; }
                if (now[j - 1] + d < v) { v = now[j - 1] + d; end = nowEnd[j - 1]; w = d; }
                now[j] = v;
                nowEnd[j] = i > turn ? end + w : end;
                if (v < least) least = v;
            }
            if (least > limit) return double.PositiveInfinity;
            (last, now) = (now, last);
            (lastEnd, nowEnd) = (nowEnd, lastEnd);
        }
        return last[m] / (n + m) * (1 - Tail) + lastEnd[m] / ((n + m) * (1 - Ending)) * Tail;
    }

    static float Gap(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var x = new System.Numerics.Vector<float>();
        int w = System.Numerics.Vector<float>.Count, i = 0;
        for (; i + w <= a.Length; i += w) { var d = new System.Numerics.Vector<float>(a[i..]) - new System.Numerics.Vector<float>(b[i..]); x += d * d; }
        float sum = System.Numerics.Vector.Sum(x);
        for (; i < a.Length; i++) { float d = a[i] - b[i]; sum += d * d; }
        return MathF.Sqrt(sum);
    }
}

/// <summary>Os chamados aprendidos e o quanto uma fala pode diferir deles.</summary>
public sealed class CallProfile
{
    /// <summary>Ditos na lição, e os que vieram do uso (os mais novos ficam).</summary>
    public List<float[]> Taught { get; } = new();
    public List<float[]> Learned { get; } = new();
    /// <summary>Até aqui a voz basta sozinha.</summary>
    public double Strict { get; set; } = 1.7;
    /// <summary>Até aqui ela confirma o que o Windows achou ter ouvido.</summary>
    public double Loose { get; set; } = 2;
    public const int MaxLearned = 4;

    public IEnumerable<float[]> All => Taught.Concat(Learned);
    /// <summary>Duração típica, em quadros de 10 ms.</summary>
    public int Length => Taught.Count == 0 ? 0 : Taught.Select(t => t.Length / CallPrint.Dims).Order().ElementAt(Taught.Count / 2);

    public double Match(float[] said, double stop = double.PositiveInfinity)
    {
        double best = stop;
        foreach (var t in All) best = Math.Min(best, CallPrint.Distance(t, said, best));
        return best < stop ? best : double.PositiveInfinity;
    }

    public void Learn(float[] said)
    {
        Learned.Add(said);
        if (Learned.Count > MaxLearned) Learned.RemoveAt(0);
    }

    const int Magic = 0x3142524F;       // "ORB1": outro jeito de medir pede outra lição

    public byte[] Save()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(Magic); w.Write(Strict); w.Write(Loose);
        foreach (var list in new[] { Taught, Learned })
        {
            w.Write(list.Count);
            foreach (var t in list) { w.Write(t.Length); foreach (float v in t) w.Write(v); }
        }
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>null = vazio, de outra versão ou estragado.</summary>
    public static CallProfile? Load(byte[] data)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(data));
            if (r.ReadInt32() != Magic) return null;
            var p = new CallProfile { Strict = r.ReadDouble(), Loose = r.ReadDouble() };
            if (!(p.Strict is > 0 and <= CallLesson.Most && p.Loose >= p.Strict && p.Loose <= CallLesson.Most + .5)) return null;
            foreach (var list in new[] { p.Taught, p.Learned })
                for (int n = Math.Clamp(r.ReadInt32(), 0, 32); n > 0; n--)
                {
                    int size = r.ReadInt32();
                    if (size <= 0 || size > 400 * CallPrint.Dims || size % CallPrint.Dims != 0) return null;
                    var t = new float[size];
                    for (int i = 0; i < size; i++) t[i] = r.ReadSingle();
                    list.Add(t);
                }
            return p.Taught.Count >= 3 && p.All.All(t => t.All(float.IsFinite)) ? p : null;
        }
        catch (Exception e) when (e is IOException or ArgumentException) { return null; }
    }
}

/// <summary>Áudio de 16 kHz em quadros: o timbre e o volume de cada 10 ms.</summary>
public sealed class CallFrames(Action<float[], float> each)
{
    readonly float[] _pcm = new float[CallPrint.Frame];
    int _have;

    public void Push(ReadOnlySpan<byte> pcm)
    {
        for (int i = 0; i + 1 < pcm.Length; i += 2)
        {
            _pcm[_have++] = BitConverter.ToInt16(pcm.Slice(i, 2)) / 32768f;
            if (_have < CallPrint.Frame) continue;
            float sum = 0;
            foreach (float v in _pcm) sum += v * v;
            each(CallPrint.Timbre(_pcm), MathF.Sqrt(sum / CallPrint.Frame));
            _have = CallPrint.Frame - CallPrint.Hop;
            Array.Copy(_pcm, CallPrint.Hop, _pcm, 0, _have);
        }
    }
}

/// <summary>
/// Os últimos segundos ouvidos. O que conta como voz acompanha a sala: bem acima do momento mais quieto, e não muito abaixo
/// do mais alto.
/// </summary>
sealed class CallWindow(int keep)
{
    readonly List<float[]> _timbres = new();
    readonly List<float> _loud = new();
    public IReadOnlyList<float[]> Timbres => _timbres;
    public int Count => _loud.Count;
    public float Loud(int i) => _loud[i];

    public void Add(float[] timbre, float loud)
    {
        _timbres.Add(timbre); _loud.Add(loud);
        if (_loud.Count < keep * 2) return;     // corta de vez em quando, e não a cada quadro
        _timbres.RemoveRange(0, _loud.Count - keep); _loud.RemoveRange(0, _loud.Count - keep);
    }

    public float Voice()
    {
        float low = float.MaxValue, high = 0;
        for (int i = Math.Max(0, Count - keep); i < Count; i++) { low = Math.Min(low, _loud[i]); high = Math.Max(high, _loud[i]); }
        return Math.Max(.004f, Math.Min(low * 2.5f, high * .3f));
    }

    public void Clear() { _timbres.Clear(); _loud.Clear(); }
}

/// <summary>
/// Procura o chamado no que o microfone ouve, sem esperar a frase acabar: a cada 80 ms compara os trechos que terminam
/// agora, em cinco velocidades, com os chamados aprendidos. Pura.
/// </summary>
public sealed class CallSpotter
{
    const int Every = 8, Keep = 300;
    static readonly double[] Paces = { .7, .85, 1, 1.2, 1.4 };
    readonly CallWindow _heard = new(Keep);
    readonly Queue<(int At, double Far)> _seen = new();
    int _clock;

    public CallProfile? Profile { get; set; }
    /// <summary>O trecho mais parecido desde a última limpeza, e o quanto difere.</summary>
    public (float[]? Said, double Far) Best { get; private set; } = (null, double.PositiveInfinity);

    /// <summary>Um quadro novo. Devolve o quanto o que se ouviu até aqui difere do chamado; infinito = nada parecido.</summary>
    public double Push(float[] timbre, float loud)
    {
        _heard.Add(timbre, loud);
        if (++_clock % Every != 0 || Profile is not { Length: > 0 } p) return double.PositiveInfinity;
        float voice = _heard.Voice();
        double best = double.PositiveInfinity;
        foreach (double pace in Paces)
        {
            int n = (int)(p.Length * pace), from = _heard.Count - n, spoken = 0;
            if (from < 0) break;
            for (int i = from; i < _heard.Count; i++) if (_heard.Loud(i) > voice) spoken++;
            if (spoken < n * .5) continue;
            var said = CallPrint.Features(_heard.Timbres, from, n);
            double far = p.Match(said, Math.Min(best, p.Loose + .3));
            if (far >= best) continue;
            best = far;
            if (far < Best.Far) Best = (said, far);
        }
        _seen.Enqueue((_clock, best));
        while (_seen.Peek().At < _clock - 500) _seen.Dequeue();
        return best;
    }

    /// <summary>O mais perto que se chegou do chamado nos últimos <paramref name="ms"/>.</summary>
    public double Nearest(int ms) => _seen.Where(s => s.At >= _clock - ms / 10).Select(s => s.Far).DefaultIfEmpty(double.PositiveInfinity).Min();

    public void Clear() { _heard.Clear(); _seen.Clear(); Best = (null, double.PositiveInfinity); }
}

/// <summary>O que aconteceu com uma frase dita na lição.</summary>
public enum LessonStep { None, Kept, Short, Long, Odd, Done }

/// <summary>
/// A lição: a pessoa diz o chamado algumas vezes e, no fim, frases parecidas que não são o chamado. As primeiras viram os
/// moldes; as últimas dizem até onde dá para afrouxar. Pura.
/// </summary>
public sealed class CallLesson
{
    public const int Calls = 6;
    /// <summary>O que se pede para dizer depois, para não confundir.</summary>
    public static readonly string[] Others = { "E aí, tudo bem?", "E aí, beleza?", "Agora não, depois eu vejo" };
    internal const double Least = 1.2, Most = 2.2;
    const int Pause = 60, Shortest = 35, Longest = 230;     // em quadros de 10 ms
    const double TooFar = 2.5;

    readonly CallWindow _heard = new(300);
    readonly List<float[]> _calls = new();
    readonly CallSpotter _spot = new();
    double _near = double.PositiveInfinity;
    int _spoken, _quiet, _began = -1, _odd;

    public int Kept => _calls.Count;
    /// <summary>Quantas das outras frases já foram ditas.</summary>
    public int Told { get; private set; }
    public bool Speaking => _spoken > 12;
    public CallProfile? Profile { get; private set; }

    public LessonStep Push(float[] timbre, float loud)
    {
        if (Profile != null) return LessonStep.None;
        _heard.Add(timbre, loud);
        if (_calls.Count >= Calls) _near = Math.Min(_near, _spot.Push(timbre, loud));
        bool voice = _heard.Count > 20 && loud > _heard.Voice();
        if (voice) { _spoken++; _quiet = 0; if (_began < 0) _began = 0; }
        else _quiet++;
        if (_began >= 0) _began++;
        if (_began < 0 || _quiet < Pause) return LessonStep.None;

        int spoken = _spoken, count = Math.Min(_heard.Count, _began - _quiet + 6), from = _heard.Count - _quiet - count + 3;
        (_spoken, _quiet, _began) = (0, 0, -1);
        if (spoken < 12) return LessonStep.None;        // um estalo
        if (_calls.Count >= Calls) return Tell();
        if (count < Shortest || spoken < 25) return LessonStep.Short;
        if (count > Longest || from < 0) return LessonStep.Long;
        var said = CallPrint.Features(_heard.Timbres, from, count);
        // Uma tosse ou outra frase no meio estragaria o molde. Mas se a pessoa insiste, é o jeito dela.
        if (_calls.Count > 1 && _calls.Min(c => CallPrint.Distance(c, said)) > TooFar && _odd++ < 2) return LessonStep.Odd;
        _odd = 0;
        _calls.Add(said);
        if (_calls.Count == Calls) { _spot.Profile = Build(double.PositiveInfinity); _spot.Clear(); }
        return LessonStep.Kept;
    }

    LessonStep Tell()
    {
        _spot.Clear();
        if (++Told < Others.Length) return LessonStep.Kept;
        Profile = Build(_near);
        return LessonStep.Done;
    }

    CallProfile Build(double others)
    {
        var p = new CallProfile();
        p.Taught.AddRange(_calls);
        var own = _calls.Select(c => _calls.Where(o => o != c).Min(o => CallPrint.Distance(o, c))).Order().ToList();
        if (double.IsPositiveInfinity(others)) { p.Loose = 9; return p; }      // ainda na lição: mede tudo
        // Entre o quanto a pessoa varia de um chamado para outro e o quão perto chegam as frases que não são um chamado.
        double mine = own[own.Count / 2], gap = Math.Max(0, others - mine);
        p.Strict = Math.Clamp(mine + .68 * gap, Least, Most);
        p.Loose = Math.Clamp(mine + .93 * gap, p.Strict, Most + .3);
        return p;
    }
}
