namespace TzIsland;

/// <summary>
/// Quais páginas da ilha podem ser soltas quando ela recolhe. Cada página guarda a própria árvore visual (a Mídia
/// com a capa, Arquivos com as miniaturas, a área de transferência com as imagens) até o app fechar, mesmo
/// escondida — e escondida ela não desenha nada. Ficam só as que ainda servem para algo:
/// a página aberta (reabrir é instantâneo), as que servem cartões emprestados a outra (<c>guests</c>) e as que
/// têm cartões (os cartões moram num registro global, então soltar a página não soltaria o cartão).
/// </summary>
public static class PageCache
{
    public static List<string> DropOnCollapse(IEnumerable<string> cached, string? current,
        IEnumerable<string> guests, IEnumerable<string> cardPages)
    {
        var keep = new HashSet<string>(guests);
        if (!string.IsNullOrEmpty(current)) keep.Add(current);
        foreach (var id in cardPages) keep.Add(id);
        return cached.Where(id => !keep.Contains(id)).ToList();
    }
}
