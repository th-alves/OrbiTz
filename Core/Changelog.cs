namespace OrbiTz;

/// <summary>Uma versão, do jeito que quem usa o app percebe. <paramref name="Date"/> null = ainda não publicada.</summary>
public sealed record Release(string Version, DateOnly? Date, string[] News, string[] Fixes);

/// <summary>
/// As novidades mostradas em Configurações → Novidades, da mais nova para a mais antiga. Vão dentro do app: a página abre
/// sem internet. Ao publicar, a primeira entrada ganha o número e a data (ver docs/DISTRIBUICAO.md); o teste confere que a
/// versão publicada mais nova é a do projeto.
/// </summary>
public static class Changelog
{
    public static readonly Release[] All =
    {
        new("Próxima versão, em teste", null, new[]
        {
            "\"E aí, Orb\": comandos de voz para brilho, volume, música, timers, seções da ilha, programas e atalhos. O chamado é reconhecido no próprio PC.",
            "IA opcional no Orb, com a sua chave: peça do seu jeito, faça perguntas e pesquise na internet. Há opções grátis.",
            "Converse com o Orb por texto, direto na ilha.",
            "Mensagens de WhatsApp pela ilha: peça \"manda um oi pra Maria\", e o Orb acha a pessoa, envia e confirma sem tirar você do que estava fazendo.",
            "O Orb ganhou rosto: ao chamar, os olhos aparecem numa aura que reage à sua voz. Ele espera você terminar de falar, sem pressa, e só então faz.",
            "Ensine a sua voz ao Orb, em Configurações, Integrações: ele ouve melhor o \"E aí, Orb\" e não ativa sozinho com outra conversa.",
            "Os olhos do Orb têm vida própria do chamado à resposta: comemoram, estranham, pensam e ficam com sono. Depois de responder, ele ouve mais um pouco, com \"Ouvindo…\" na tela.",
            "Escolha como o Orb escreve as suas mensagens: começando com minúscula e sem ponto final, se for o seu jeito.",
            "Peça listas e mensagens formais: os itens saem um por linha, e o texto formal, com pontuação e maiúsculas.",
            "Widget Monitores: brilho e contraste de cada tela.",
            "Painel de widgets com prévia, categorias e arrastar para trocar de lugar. São 18, com Arquivos, Agentes de IA, Controles, Espelho e Avisos entre os novos. O Timer rápido passou para dentro do Pomodoro; Relógio mundial e Ambientação saíram do Início.",
            "Seções mais compactas e Espelho com imagem maior.",
            "Na primeira abertura, a ilha pergunta antes de buscar clima, letras e capas na internet, e cada busca tem seu botão.",
            "Conecte o Claude Code à ilha por um botão em Integrações: ela avisa quando ele pede permissão ou termina.",
            "O Calendário do Início ganha \"Entrar\" perto da hora da reunião, e a Prateleira copia com um clique.",
            "A engrenagem no topo abre as Configurações, e a página Novidades conta o que mudou. Uma bolinha e um aviso na ilha mostram quando chega versão nova."
        }, new[]
        {
            "O \"segundo monitor\" passa a ser o monitor ligado ao notebook, mesmo quando o Windows usa esse monitor como principal.",
            "O \"Escutar sempre\" se recupera sozinho quando o Windows para de ouvir, e o Orb para de atender mesmo com conversa ou TV ao fundo.",
            "Timers por voz aceitam qualquer duração em segundos.",
            "Barra lateral mais nítida e sem a borda laranja solta ao iniciar um timer.",
            "A resolução escolhida no Espelho passa a valer na câmera."
        }),
        new("4.5.0", new(2026, 12, 23), new[]
        {
            "Monte o Início do seu jeito: adicione, troque e remova widgets pelo lápis ou com Ctrl+Alt+E.",
            "Oito widgets novos: Relógio mundial, Sistema, Timer rápido, Notas, Atalhos, Som, Ambientação e Bateria.",
            "A ilha recolhida pode ficar menor.",
            "Opacidade do Liquid e do Dark com mais ajuste, e animação na troca entre Clássico e Flutuante."
        }, new[]
        {
            "Navegador minimizado não aparece mais atrás da ilha.",
            "O atalho Ctrl+Alt+Home voltou a funcionar."
        }),
        new("4.4.0", new(2026, 12, 23), new[]
        {
            "O TzIsland agora se chama OrbiTz. Seus dados, ajustes e o início com o Windows são mantidos.",
            "O download completo ficou bem menor."
        }, Array.Empty<string>()),
        new("4.3.0", new(2026, 12, 23), new[]
        {
            "Cometa na abertura e olhos novos, que seguem o cursor.",
            "Ondas nos timers e borda laranja que conta o tempo na ilha recolhida.",
            "Barra lateral e oito seções redesenhadas.",
            "Configurações com busca.",
            "Claude Code ao vivo, bateria em cápsula e novo balão de notificações."
        }, new[] { "Animações mais fluidas e correções nos olhos." }),
        new("4.2.0", new(2026, 12, 22), new[]
        {
            "Página de Diagnóstico, com a saúde do app e o que fazer se algo falhar."
        }, new[]
        {
            "A ilha se recupera sozinha de mais falhas.",
            "Notificações, ajustes e encerramento mais seguros."
        }),
        new("4.1.0", new(2026, 12, 21), new[]
        {
            "Novo visual da Prateleira e do Início.",
            "A ilha aparece mais rápido: o que é pesado carrega depois."
        }, new[] { "Um módulo com defeito não derruba mais a ilha." }),
        new("4.0.0", new(2026, 12, 21), new[]
        {
            "Olhos expressivos na ilha e animações refinadas.",
            "Arquivos e Prateleira em um lugar só.",
            "Onda de progresso na mídia e modo jogo.",
            "Timer e Pomodoro com animação própria."
        }, new[] { "Início mais leve e desfoque com bem menos uso de memória em repouso." })
    };

    /// <summary>A versão publicada mais nova.</summary>
    public static Release Latest => All.First(r => r.Date != null);
}
