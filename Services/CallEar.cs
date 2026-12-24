using NAudio.Wave;

namespace TzOrbity;

/// <summary>
/// O ouvido do chamado: abre o microfone e compara o que ouve com a voz aprendida (<see cref="CallSpotter"/>), ou conduz a
/// lição (<see cref="CallLesson"/>). O som passa pela memória e some; só os timbres da lição vão para o disco, cifrados pelo
/// Windows em orb-voz.bin, fora dos ajustes e dos backups.
/// </summary>
internal sealed class CallEar
{
    public const string FileName = "orb-voz.bin";
    static string VoiceFile => Path.Combine(Settings.DataDir, FileName);

    readonly object _sync = new();
    readonly CallSpotter _spot = new();
    WaveInEvent? _in;
    CallFrames? _frames;
    CallLesson? _lesson;
    CallProfile? _profile;
    bool _loaded, _run;
    long _heardAt, _openedAt;
    double _loud;

    /// <summary>Chegou perto o bastante para valer sozinho (na thread da ilha).</summary>
    public Action<double>? Called;
    /// <summary>Um passo da lição (na thread da ilha).</summary>
    public Action<LessonStep>? Stepped;

    /// <summary>A voz do usuário já foi ensinada.</summary>
    public bool Knows => Profile != null;
    public CallProfile? Profile
    {
        get
        {
            if (_loaded) return _profile;
            _loaded = true;
            // Nas ferramentas e no runner, a voz guardada do usuário não entra.
            if (Settings.Ephemeral) return null;
            try { if (File.Exists(VoiceFile)) _profile = CallProfile.Load(Dpapi.Unprotect(File.ReadAllBytes(VoiceFile))); }
            catch (Exception e) { Log.Write("orb: voz ensinada ilegível: " + e.GetType().Name); }
            return _profile;
        }
        set { (_loaded, _profile) = (true, value); lock (_sync) { _spot.Profile = value; _spot.Clear(); } }
    }

    public void Save()
    {
        if (Settings.Ephemeral) return;
        try
        {
            if (_profile is { } p) { AtomicFile.Write(VoiceFile, Dpapi.Protect(p.Save())); return; }
            // A cópia de segurança do arquivo também é a voz da pessoa.
            File.Delete(VoiceFile);
            File.Delete(VoiceFile + ".bak");
        }
        catch (Exception e) { Log.Write("orb: a voz ensinada não foi gravada: " + e.Message); }
    }

    public (int Kept, int Told, bool Speaking) Progress { get { lock (_sync) return _lesson is { } l ? (l.Kept, l.Told, l.Speaking) : default; } }
    /// <summary>O microfone está entregando som, mesmo que seja silêncio.</summary>
    public bool Hears => _run && Environment.TickCount64 - Interlocked.Read(ref _heardAt) < 500;
    /// <summary>Volume agora, de 0 a 1, para a onda da lição.</summary>
    public double Loud => _loud;

    /// <summary>O mais perto que se chegou do chamado há pouco.</summary>
    public double Nearest(int ms) { lock (_sync) return _spot.Nearest(ms); }
    /// <summary>O trecho mais parecido desde a última limpeza.</summary>
    public (float[]? Said, double Far) Best { get { lock (_sync) return _spot.Best; } }
    public void Clear() { lock (_sync) _spot.Clear(); }

    public void Teach() { lock (_sync) _lesson = new(); }
    public CallProfile? EndLesson() { lock (_sync) { var p = _lesson?.Profile; _lesson = null; _spot.Clear(); return p; } }

    /// <summary>Liga ou desliga, conforme o que se precisa ouvir.</summary>
    public void Run(bool on)
    {
        if (on == _run) return;
        _run = on;
        if (on) { lock (_sync) { _spot.Profile = Profile; _spot.Clear(); } Open(); }
        else Close();
    }

    /// <summary>O fone saiu e voltou, ou o Windows parou de entregar som: abre de novo. Chamado pelo vigia da escuta.</summary>
    public void Watch()
    {
        long now = Environment.TickCount64;
        if (!_run || now - _openedAt < 4000 || now - Interlocked.Read(ref _heardAt) < 3000) return;
        Close();
        Open();
    }

    void Open()
    {
        _openedAt = Environment.TickCount64;
        // Abrir o microfone pode demorar: fora da interface.
        _ = Task.Run(() =>
        {
            WaveInEvent? mic = null;
            try
            {
                mic = new WaveInEvent { DeviceNumber = -1, WaveFormat = new WaveFormat(CallPrint.Rate, 16, 1), BufferMilliseconds = 40 };
                var frames = new CallFrames(OnFrame);
                mic.DataAvailable += (_, e) =>
                {
                    Interlocked.Exchange(ref _heardAt, Environment.TickCount64);
                    lock (_sync) if (ReferenceEquals(_in, mic)) _frames!.Push(e.Buffer.AsSpan(0, e.BytesRecorded));
                };
                mic.RecordingStopped += (_, _) => mic.Dispose();
                lock (_sync)
                {
                    if (!_run || _in != null) { mic.Dispose(); return; }
                    (_in, _frames) = (mic, frames);
                }
                mic.StartRecording();
                // Fecharam enquanto o microfone abria: sem isto ele ficaria gravando para ninguém.
                bool ours;
                lock (_sync) ours = ReferenceEquals(_in, mic);
                if (!ours) mic.StopRecording();
            }
            catch (Exception e)
            {
                lock (_sync) if (ReferenceEquals(_in, mic)) _in = null;
                mic?.Dispose();
                // O vigia tenta de novo a cada poucos segundos: sem o registro repetido.
                if (e.Message != _why) Log.Write("orb: microfone do chamado: " + (_why = e.Message));
            }
        });
    }
    string _why = "";

    void Close()
    {
        WaveInEvent? mic;
        lock (_sync) { mic = _in; _in = null; _frames = null; _spot.Clear(); }
        _loud = 0;
        if (mic != null) _ = Task.Run(() => { try { mic.StopRecording(); } catch (Exception e) { Log.Write("orb: microfone do chamado: " + e.Message); } });
    }

    // Já com a trava: vem de dentro de Push.
    void OnFrame(float[] timbre, float loud)
    {
        double level = Math.Clamp((Math.Sqrt(loud) - .1) / .4, 0, 1);
        _loud += (level - _loud) * (level > _loud ? .3 : .06);
        if (_lesson is { } lesson)
        {
            var step = lesson.Push(timbre, loud);
            if (step != LessonStep.None) CaptureRequests.Notify(() => Stepped?.Invoke(step));
            return;
        }
        double far = _spot.Push(timbre, loud);
        if (_spot.Profile is not { } p || far > p.Strict) return;
        CaptureRequests.Notify(() => Called?.Invoke(far));
    }
}
