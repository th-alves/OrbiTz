using System.Runtime.InteropServices;
using Windows.ApplicationModel;

namespace TzOrbity;

/// <summary>
/// O app instalado pela Microsoft Store (MSIX) e o instalado pelo TzOrbity-win-Setup.exe são o mesmo executável. Com a
/// identidade de pacote quem atualiza é a Store e quem inicia com o Windows é a tarefa declarada em Package/AppxManifest.xml.
/// </summary>
public static class Packaged
{
    const string StartupId = "TzOrbityStartup";      // o mesmo do manifesto

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern int GetCurrentPackageFullName(ref int length, char[]? name);

    static readonly Lazy<bool> _is = new(() =>
    {
        int length = 0;
        return GetCurrentPackageFullName(ref length, null) != 15700;       // APPMODEL_ERROR_NO_PACKAGE
    });
    public static bool Is => _is.Value;

    /// <summary>Liga ou desliga o início com o Windows. Desativado no Gerenciador de Tarefas, só o usuário religa por lá.</summary>
    public static async Task StartupAsync(bool on)
    {
        try
        {
            var task = await StartupTask.GetAsync(StartupId);
            if (on && task.State == StartupTaskState.Disabled) Log.Write("início com o Windows: " + await task.RequestEnableAsync());
            else if (!on && task.State == StartupTaskState.Enabled) task.Disable();
        }
        catch (Exception e) { Log.Write(e); }
    }
}
