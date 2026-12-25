using Microsoft.Win32;

namespace TzOrbity;

/// <summary>
/// Há alguém na frente do PC? São três fatos separados (bloqueado, desconectado, suspenso) porque os avisos do Windows
/// chegam misturados: ligar o carregador ou acordar na tela de bloqueio não pode religar o microfone. Pura, para o runner.
/// </summary>
public sealed class AwayState
{
    bool _locked, _disconnected, _suspended;
    public bool Away => _locked || _disconnected || _suspended;

    /// <summary>
    /// Qualquer aviso depois do Suspend prova que o PC acordou: o Resume pode não vir, e num PC sem tela de bloqueio a ilha
    /// ficaria dormindo. Nenhum deles desbloqueia.
    /// </summary>
    public bool Power(PowerModes mode)
    {
        _suspended = mode == PowerModes.Suspend;
        return Away;
    }

    public bool Session(SessionSwitchReason reason)
    {
        switch (reason)
        {
            case SessionSwitchReason.SessionLock: _locked = true; break;
            // Quem desbloqueia está ali, e o Windows nem sempre avisa que acordou.
            case SessionSwitchReason.SessionUnlock: _locked = _suspended = false; break;
            case SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect: _disconnected = true; break;
            case SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect: _disconnected = false; break;
        }
        return Away;
    }
}
