using System.Windows.Interop;

namespace TzOrbity;

/// <summary>Esconde as janelas do app de prints, gravações e telas compartilhadas, se a pessoa quiser (<c>HideFromCapture</c>).</summary>
internal static class ScreenCapture
{
    const uint Hidden = 0x11;

    /// <summary>Como as janelas ficam quando o vidro não está fotografando a tela.</summary>
    internal static uint Resting => Settings.Current.HideFromCapture ? Hidden : 0;

    internal static void Watch(Window window) => window.SourceInitialized += (_, _) => { if (Resting != 0) Set(window); };

    /// <summary>Menus e dicas abrem em janelas próprias, que não estão em <see cref="Application.Windows"/>.</summary>
    internal static void WatchMenus()
    {
        EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler((s, _) => HidePopup((Visual)s)));
        EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler((s, _) => HidePopup((Visual)s)));
    }

    internal static void HidePopup(Visual content)
    {
        if (Resting != 0 && PresentationSource.FromVisual(content) is HwndSource { Handle: var handle }) Native.SetWindowDisplayAffinity(handle, Resting);
    }

    internal static void ApplyAll()
    {
        foreach (Window window in Application.Current.Windows) Set(window);
    }

    static void Set(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero && !Native.SetWindowDisplayAffinity(handle, Resting)) Log.Write("captura: o Windows recusou mudar " + window.GetType().Name);
    }
}
