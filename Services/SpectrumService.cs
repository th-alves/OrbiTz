using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;

namespace TzOrbity;

/// <summary>
/// Espectro do áudio que está tocando. Com uma sessão de mídia viva, captura só o processo desse app
/// (<see cref="ProcessLoopbackCapture"/>), para a voz do Discord não entrar no lugar do vídeo/música; sem alvo
/// achado ou em Windows antigo, cai no loopback do dispositivo padrão. Só captura enquanto existir pelo menos
/// um consumidor (Acquire/Release), então não gasta CPU com a ilha recolhida e sem música.
/// </summary>
public sealed class SpectrumService
{
    public const int Bands = 7;
    const int N = 1024, M = 10;

    /// <summary>Nível 0…1 por faixa (grave → agudo). Escrito pela thread de áudio, lido pela interface.</summary>
    public readonly float[] Levels = new float[Bands];
    /// <summary>true quando a captura está funcionando; senão a interface usa só uma animação decorativa.</summary>
    public volatile bool Live;
    /// <summary>Momento (Stopwatch) do último bloco recebido. Sem som, o Windows simplesmente não entrega blocos.</summary>
    public long LastPacket;

    readonly object _lock = new(), _feedLock = new();
    readonly float[] _frame = new float[N], _win = new float[N];
    readonly Complex[] _fft = new Complex[N];
    int[] _edges = Array.Empty<int>();
    int _fill, _refs;
    WasapiLoopbackCapture? _cap;
    ProcessLoopbackCapture? _proc;
    string _appId = "";

    public SpectrumService()
    {
        for (int i = 0; i < N; i++) _win[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (N - 1)));
        Svc.Media.Changed += OnMediaChanged;
    }

    /// <summary>
    /// Quantos consumidores pediram o espectro (0 = captura parada). É o que separa "recolhido ocioso" de
    /// "recolhido com som saindo": as duas condições têm contagem de quadros e p95 diferentes no `--bench`.
    /// </summary>
    public int Consumers { get { lock (_lock) return _refs; } }

    public void Acquire() { lock (_lock) { if (++_refs == 1) BeginLocked(Svc.Media.AppId); } }
    public void Release() { lock (_lock) { if (_refs > 0 && --_refs == 0) StopLocked(); } }
    public void Stop()
    {
        Svc.Media.Changed -= OnMediaChanged;
        lock (_lock) { _refs = 0; StopLocked(); }
    }

    /// <summary>
    /// O app da sessão de mídia mudou (ou a sessão acabou). Troca/se reinicia a captura só se a captura viva
    /// ainda é de outro app; trocar de faixa no mesmo app não mexe em nada.
    /// </summary>
    void OnMediaChanged()
    {
        string app = Svc.Media.AppId;
        lock (_lock)
        {
            if (_refs == 0 || app == _appId) return;
            StopLocked();
            BeginLocked(app);
        }
    }

    /// <summary>Chamado com o lock preso: captura só o app da sessão, ou o dispositivo se não houver alvo.</summary>
    void BeginLocked(string app)
    {
        _appId = app;
        uint pid = AppProcess.FindByAppUserModelId(app);
        if (pid != 0) StartProcLocked(pid); else StartDeviceLocked();
    }

    /// <summary>Chamado com o lock preso.</summary>
    void StartProcLocked(uint pid)
    {
        var p = new ProcessLoopbackCapture(pid);
        _proc = p;
        SetupEdges(ProcessLoopbackCapture.Format);
        p.Data += (b, n) => Feed(b, n, ProcessLoopbackCapture.Format);
        p.Ready += () => { lock (_lock) if (ReferenceEquals(_proc, p)) Live = true; };
        p.Failed += e => OnProcFailed(p, e);
        p.Start();
    }

    /// <summary>Chamado com o lock preso.</summary>
    void StartDeviceLocked()
    {
        try
        {
            _cap = new WasapiLoopbackCapture();
            var wf = _cap.WaveFormat;
            SetupEdges(wf);
            _cap.DataAvailable += OnData;
            _cap.RecordingStopped += OnStopped;
            _cap.StartRecording();
            Live = true;
        }
        catch (Exception e) { Log.Write(e); Live = false; try { _cap?.Dispose(); } catch { } _cap = null; }
    }

    /// <summary>
    /// Loopback do processo falhou (Windows antigo ou app sem áudio): usa o dispositivo. Não zera `_appId`, então
    /// uma troca de faixa no mesmo app não fica tentando o processo de novo.
    /// </summary>
    void OnProcFailed(ProcessLoopbackCapture p, Exception e)
    {
        lock (_lock)
        {
            if (!ReferenceEquals(_proc, p) || _refs == 0) return;
            Log.Write(e);
            _proc = null;
            p.Dispose();
            StartDeviceLocked();
        }
    }

    void StopLocked()
    {
        Live = false;
        if (_proc is { } p) { _proc = null; p.Dispose(); }
        if (_cap is { } c)
        {
            _cap = null;
            try { c.DataAvailable -= OnData; c.RecordingStopped -= OnStopped; c.StopRecording(); c.Dispose(); } catch { }
        }
        Array.Clear(Levels, 0, Bands);
    }

    void SetupEdges(WaveFormat wf)
    {
        _fill = 0;
        _edges = new int[Bands + 1];
        double lo = 60, hi = Math.Min(12000, wf.SampleRate * 0.45);
        for (int i = 0; i <= Bands; i++)
            _edges[i] = Math.Clamp((int)Math.Round(lo * Math.Pow(hi / lo, i / (double)Bands) / wf.SampleRate * N), 1, N / 2 - 1);
        for (int i = 1; i <= Bands; i++) if (_edges[i] <= _edges[i - 1]) _edges[i] = _edges[i - 1] + 1;
    }

    void OnStopped(object? s, StoppedEventArgs e)
    {
        // dispositivo padrão mudou / foi removido: tenta de novo em 2 s, se alguém ainda precisa do espectro
        Task.Run(async () =>
        {
            await Task.Delay(2000);
            lock (_lock) { if (_refs > 0 && ReferenceEquals(_cap, s)) { StopLocked(); StartDeviceLocked(); } }
        });
    }

    void OnData(object? sender, WaveInEventArgs e) => Feed(e.Buffer, e.BytesRecorded, ((WasapiLoopbackCapture)sender!).WaveFormat);

    void Feed(byte[] buffer, int bytes, WaveFormat wf)
    {
        lock (_feedLock)
        {
            int ch = Math.Max(1, wf.Channels), bits = wf.BitsPerSample, b = bits / 8, frameBytes = ch * b;
            bool isFloat = bits == 32 && (wf.Encoding == WaveFormatEncoding.IeeeFloat || wf.Encoding == WaveFormatEncoding.Extensible);
            LastPacket = Stopwatch.GetTimestamp();
            for (int off = 0; off + frameBytes <= bytes; off += frameBytes)
            {
                float sum = 0;
                for (int c = 0; c < ch; c++)
                {
                    int o = off + c * b;
                    sum += isFloat ? BitConverter.ToSingle(buffer, o) : bits == 16 ? BitConverter.ToInt16(buffer, o) / 32768f : 0f;
                }
                _frame[_fill++] = sum / ch;
                if (_fill == N) { Analyze(); _fill = 0; }
            }
        }
    }

    void Analyze()
    {
        for (int i = 0; i < N; i++) { _fft[i].X = _frame[i] * _win[i]; _fft[i].Y = 0; }
        FastFourierTransform.FFT(true, M, _fft);
        for (int b = 0; b < Bands; b++)
        {
            int a = _edges[b], z = _edges[b + 1];
            double acc = 0;
            for (int k = a; k < z; k++) acc += Math.Sqrt(_fft[k].X * _fft[k].X + _fft[k].Y * _fft[k].Y);
            double mag = acc / Math.Max(1, z - a) * 2;                       // amplitude aproximada da faixa
            double db = 20 * Math.Log10(mag + 1e-7) + b * 2.2;                // compensa a queda natural dos agudos
            Levels[b] = (float)Math.Clamp((db + 64) / 40, 0, 1);
        }
    }
}
