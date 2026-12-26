using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Windows.Media;

namespace TzOrbity.Tests;

static partial class Program
{
    /// <summary>
    /// <c>--media-live</c>: um player de mentira que se anuncia ao Windows antes de ter a faixa, como o Mystify. Usa o serviço de mídia de
    /// verdade, por uns 8 s; fora da bateria porque aparece como player no Windows.
    /// </summary>
    static void MediaLiveTests()
    {
        Console.WriteLine("mídia: player sem faixa pronta");
        if (Application.Current == null) _ = new Application();
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        void Wait(double seconds, Func<bool>? until = null)
        {
            var frame = new DispatcherFrame();
            var end = DateTime.Now.AddSeconds(seconds);
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            t.Tick += (_, _) => { if (DateTime.Now >= end || until?.Invoke() == true) { t.Stop(); frame.Continue = false; } };
            t.Start();
            Dispatcher.PushFrame(frame);
        }
        // O Windows dá ao player um nome que depende de como o teste foi aberto: vale o que não existia antes dele.
        var known = Ids();
        static HashSet<string> Ids() => Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask().Result
            .GetSessions().Select(s => s.SourceAppUserModelId ?? "").ToHashSet();
        var w = new Window { Width = 80, Height = 40, Left = -30000, Top = -30000, WindowStyle = WindowStyle.None, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false };
        w.Show();
        var controls = SystemMediaTransportControlsInterop.GetForWindow(new WindowInteropHelper(w).Handle);
        controls.IsEnabled = true;                         // antes dos botões: na ordem inversa o Windows não lista o player
        controls.IsPlayEnabled = controls.IsPauseEnabled = true;
        controls.PlaybackStatus = MediaPlaybackStatus.Playing;
        Wait(1);
        var mine = Ids().Except(known).ToHashSet();
        Check("o Windows vê o player do ensaio", mine.Count == 1, string.Join(" ", mine));
        long before = Diagnostics.Errors;
        var media = new MediaService { Only = mine.Contains };
        _ = media.StartAsync();
        Wait(3);
        Console.WriteLine($"  sem faixa: sessão={media.HasSession} tocando={media.Playing} título=\"{media.Title}\" erros={Diagnostics.Errors - before}");
        foreach (var e in Diagnostics.Recent(2)) Console.WriteLine("  " + e.Signature);
        Check("player sem faixa não é erro", Diagnostics.Errors == before && media.HasSession);
        var show = controls.DisplayUpdater;
        show.Type = MediaPlaybackType.Music;
        show.MusicProperties.Title = "Faixa do ensaio";
        show.Update();
        Wait(4, () => media.Title == "Faixa do ensaio");
        Check("a faixa aparece quando fica pronta", media.Title == "Faixa do ensaio", media.Title);
        media.Stop();
        controls.IsEnabled = false;
        w.Close();
    }
}
