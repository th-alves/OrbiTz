using NAudio.Wave;

namespace TzOrbity;

/// <summary>
/// Sons do app: o arquivo <c>Sounds/notification.mp3</c> toca em toda notificação da ilha.
/// Não há som ao abrir/fechar a ilha. Opcional (Configurações → Sons).
/// </summary>
public static class SoundFx
{
    static WaveOutEvent? _out;
    static AudioFileReader? _reader;
    static readonly object Lock = new();

    /// <summary>Notificação da ilha: toca <c>Sounds/notification.mp3</c> com o volume configurado.</summary>
    public static void Alarm()
    {
        if (!Settings.Current.SoundsEnabled) return;
        var file = Find();
        if (file == null) return;
        try
        {
            lock (Lock)
            {
                Release();
                var reader = new AudioFileReader(file) { Volume = (float)Math.Clamp(Settings.Current.SoundVolume, 0, 1) };
                var player = new WaveOutEvent();
                _out = player; _reader = reader;
                player.PlaybackStopped += (_, _) => { lock (Lock) if (ReferenceEquals(_out, player)) Release(); };
                player.Init(reader);
                player.Play();       // assíncrono: não trava a animação
            }
        }
        catch (Exception e) { Log.Write(e); }
    }

    /// <summary>Para e libera o som atual. Quem chama segura o lock.</summary>
    static void Release()
    {
        var o = _out; var r = _reader;
        _out = null; _reader = null;
        try { o?.Stop(); } catch { }
        try { o?.Dispose(); r?.Dispose(); } catch { }
    }

    static string? Find() => new[] { AppContext.BaseDirectory, Settings.DataDir }
        .Select(root => Path.Combine(root, "Sounds", "notification.mp3"))
        .FirstOrDefault(File.Exists);
}
