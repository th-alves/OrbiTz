namespace TzIsland;

/// <summary>
/// Quais páginas da ilha podem ser soltas quando ela recolhe. Cada página guarda a própria árvore visual (a Mídia
/// com a capa, Arquivos com as miniaturas, a área de transferência com as imagens) até o app fechar, mesmo
/// escondida — e escondida ela não desenha nada. Ficam só as que ainda servem para algo:
/// a página aberta (reabrir é instantâneo), as que servem cartões emprestados a outra (<c>guests</c>), as que
/// têm cartões (os cartões moram num registro global, então soltar a página não soltaria o cartão) e as
/// preservadas por estado (<c>keep</c>: Início, mídia tocando, foco com timer, nota em edição). O resto —
/// Prateleira/Arquivos, Espelho/Câmera, Mixer, Configurações — é reconstruído barato ao voltar.
/// </summary>
public static class PageCache
{
    public static List<string> DropOnCollapse(IEnumerable<string> cached, string? current,
        IEnumerable<string> guests, IEnumerable<string> cardPages, IEnumerable<string>? keep = null)
    {
        var keepSet = new HashSet<string>(guests);
        if (!string.IsNullOrEmpty(current)) keepSet.Add(current);
        foreach (var id in cardPages) keepSet.Add(id);
        if (keep != null) foreach (var id in keep) keepSet.Add(id);
        return cached.Where(id => !keepSet.Contains(id)).ToList();
    }
}
