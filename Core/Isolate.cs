namespace TzOrbity;

/// <summary>
/// Isola a falha de um módulo (Fase 11.3): um componente que lança ao iniciar ou ao abrir não derruba
/// os outros nem a ilha. A falha continua registrada no log (com o nome do módulo) e no Diagnóstico.
/// </summary>
public static class Isolate
{
    /// <summary>Executa a ação e devolve falso (em vez de propagar) quando ela lança.</summary>
    public static bool Run(string module, Action action)
    {
        try { action(); return true; }
        catch (Exception e)
        {
            Log.Write(new InvalidOperationException("módulo " + module, e));
            return false;
        }
    }
}
