namespace TzOrbity;

/// <summary>
/// Uma versão, do jeito que quem usa o app percebe. <paramref name="Date"/> null = ainda não publicada. <paramref name="Title"/> é
/// a frase que a resume, também no aviso da ilha.
/// </summary>
public sealed record Release(string Version, DateOnly? Date, string Title, string[] News, string[] Fixes)
{
    /// <summary>Uma linha embaixo do título, na abertura da página.</summary>
    public string Lead { get; init; } = "";
    public Highlight[] Highlights { get; init; } = Array.Empty<Highlight>();
}

/// <summary>
/// Um destaque: até cinco palavras e uma frase. <paramref name="Go"/> é a página das Configurações, com "/Título do ajuste" se for um deles, ou "ilha:orb" e "ilha:inicio".
/// </summary>
public sealed record Highlight(string Icon, string Ink, string Title, string Text, string Go = "", string Act = "");

/// <summary>
/// As novidades mostradas em Configurações → Novidades, da mais nova para a mais antiga. Vão dentro do app: a página abre
/// sem internet. Frases curtas: o que mudou para a pessoa, sem explicar como. Ao publicar, a primeira entrada ganha o número e a data (ver docs/DISTRIBUICAO.md); o teste confere que a
/// versão publicada mais nova é a do projeto.
/// </summary>
public static class Changelog
{
    public static readonly Release[] All =
    {
        new("4.15.1", new(2026, 12, 26), "Player novo, sem susto", new[]
        {
            "Um player recém-aberto aparece na ilha assim que tiver uma música."
        }, new[]
        {
            "Alguns players, como o Mystify, faziam a ilha avisar de um erro que não existia.",
            "O nome da música de um player não fica mais na tela quando outro abre."
        })
        {
            Lead = "A ilha espera a música ficar pronta, em vez de avisar de um erro.",
            Highlights = new Highlight[]
            {
                new("home", "accent", "Esc volta ao Início", "Deixe o mouse na ilha e aperte Esc, de qualquer seção.", "ilha:inicio", "Abrir a ilha"),
                new("volume", "sky", "Mixer num dial", "Gire o anel para o volume geral. Clique num ícone para silenciar."),
                new("monitor", "violet", "Sistema sem rolar", "Brilho, contraste, conexões e baterias na mesma tela.")
            }
        },
        new("4.15.0", new(2026, 12, 26), "Esc, e você está no Início", new[]
        {
            "Com o mouse na ilha, a tecla Esc volta ao Início de qualquer seção.",
            "Sistema de cara nova: conexões, aparelhos e controles cabem juntos, sem rolar.",
            "Mixer de cara nova: volume geral num dial, e um clique no ícone silencia o app."
        }, new[]
        {
            "Trocar a saída de som no Mixer mostra a escolha na hora do clique."
        })
        {
            Lead = "Um jeito rápido de voltar, e duas seções redesenhadas.",
            Highlights = new Highlight[]
            {
                new("home", "accent", "Esc volta ao Início", "Deixe o mouse na ilha e aperte Esc, de qualquer seção.", "ilha:inicio", "Abrir a ilha"),
                new("volume", "sky", "Mixer num dial", "Gire o anel para o volume geral. Clique num ícone para silenciar."),
                new("monitor", "violet", "Sistema sem rolar", "Brilho, contraste, conexões e baterias na mesma tela.")
            }
        },
        new("4.14.2", new(2026, 12, 25), "Tiago ou Thiago? Ele pergunta", new[]
        {
            "Com mais de um contato possível, o Orb mostra os nomes e espera você escolher."
        }, new[]
        {
            "Nomes que soam igual, como Tiago e Thiago, podiam ir para a pessoa errada.",
            "Com o WhatsApp travado, a mesma mensagem podia sair duas vezes."
        })
        {
            Lead = "O Orb só envia sozinho quando uma única pessoa responde pelo nome.",
            Highlights = new Highlight[]
            {
                new("send", "accent", "WhatsApp pelo Orb", "Diga \"enviar mensagem\", o nome, e escreva o texto na ilha."),
                new("lock", "sky", "Backup com senha", "Leve seus dados para outro PC sem medo de perder o arquivo.", "privacidade/Exportar", "Fazer um backup"),
                new("check", "violet", "Notas cifradas no disco", "Quem copiar a pasta ou levar o disco não lê suas notas.")
            }
        },
        new("4.14.1", new(2026, 12, 25), "A mensagem vai até o fim", new[]
        {
            "Os ajustes de Notificações dizem por que um aviso não está aparecendo na ilha."
        }, new[]
        {
            "\"Nova nota\" e \"Adicionar tarefa\", no Início, já abrem prontas para escrever.",
            "Programas que deixam o microfone sempre aberto não seguram mais os avisos.",
            "O Orb escrevia no WhatsApp e às vezes não apertava Enviar. Agora ele insiste e confere.",
            "Com o número salvo, a mensagem é enviada, e não só escrita.",
            "Se o WhatsApp não responder, a conversa fica à vista e a ilha avisa que falta enviar."
        })
        {
            Lead = "O Orb agora confere se a mensagem do WhatsApp saiu mesmo.",
            Highlights = new Highlight[]
            {
                new("send", "accent", "WhatsApp pelo Orb", "Diga \"enviar mensagem\", o nome, e escreva o texto na ilha."),
                new("lock", "sky", "Backup com senha", "Leve seus dados para outro PC sem medo de perder o arquivo.", "privacidade/Exportar", "Fazer um backup"),
                new("check", "violet", "Notas cifradas no disco", "Quem copiar a pasta ou levar o disco não lê suas notas.")
            }
        },
        new("4.14.0", new(2026, 12, 25), "Suas notas, só suas", new[]
        {
            "Notas, tarefas, agenda, contatos e bandeja ficam cifrados neste computador.",
            "Novo backup com senha: abre em qualquer PC, só com a senha.",
            "As notas dentro dos backups automáticos também ficam cifradas, até nos antigos.",
            "Sem IA, o Orb entende \"enviar mensagem\" e mais de 200 nomes, mesmo sem contatos salvos.",
            "Depois de \"Para quem?\", você pode dizer o nome em voz alta."
        }, new[]
        {
            "Se os dados não abrirem, o app pergunta o que fazer e guarda os arquivos.",
            "Pedido mal ouvido vira uma pergunta, em vez de \"Não entendi\".",
            "O Orb não aparece mais por cima da resposta do WhatsApp."
        })
        {
            Lead = "O que você escreve na ilha agora fica cifrado no seu computador.",
            Highlights = new Highlight[]
            {
                new("lock", "accent", "Backup com senha", "Leve seus dados para outro PC sem medo de perder o arquivo.", "privacidade/Exportar", "Fazer um backup"),
                new("check", "sky", "Notas cifradas no disco", "Quem copiar a pasta ou levar o disco não lê suas notas."),
                new("monitor", "violet", "Fora das gravações", "Ligue a opção e, numa chamada ou transmissão, só você vê a ilha.", "privacidade/Esconder a ilha em gravações", "Ver a opção")
            }
        },
        new("4.13.1", new(2026, 12, 25), "Novidades sem lista comprida", new[]
        {
            "Em Novidades, um seletor mostra todas as versões. Escolha uma e toque em Ver."
        }, Array.Empty<string>())
        {
            Lead = "Escolha uma versão e veja o que mudou nela, sem rolar uma lista.",
            Highlights = new Highlight[]
            {
                new("sparkle", "sky", "Todas as versões num seletor", "Escolha, toque em Ver e o que mudou abre embaixo.", "novidades/O que mudou em uma versão", "Experimentar"),
                new("monitor", "accent", "Fora das gravações", "Ligue a opção e, numa chamada ou transmissão, só você vê a ilha.", "privacidade/Esconder a ilha em gravações", "Ver a opção"),
                new("lock", "violet", "Atualização com assinatura", "Só entra uma versão que saiu daqui.")
            }
        },
        new("4.13.0", new(2026, 12, 25), "Mais segura por dentro", new[]
        {
            "Esconda a ilha de prints, gravações, chamadas e acesso remoto.",
            "O Orb mostra a mensagem e espera o seu Enviar quando a IA a tira de um texto longo ou colado.",
            "Importar um backup avisa o que ele traz de atalhos, endereços e permissões, e você escolhe.",
            "Bloqueou o PC? O microfone e a câmera do app param.",
            "As próximas atualizações só entram com a assinatura do TzOrbity."
        }, new[]
        {
            "Os endereços dos seus calendários ficam cifrados neste computador.",
            "Um programa baixado aparece na pasta dele, em vez de abrir direto pela ilha.",
            "Um texto de várias linhas não é mais colado sozinho num terminal."
        })
        {
            Lead = "A ilha protege melhor o que é seu, e você decide o que os outros veem.",
            Highlights = new Highlight[]
            {
                new("monitor", "accent", "Fora das gravações", "Ligue a opção e, numa chamada ou transmissão, só você vê a ilha.", "privacidade/Esconder a ilha em gravações", "Ver a opção"),
                new("send", "sky", "Você confere antes de enviar", "Se a IA tirou a mensagem de um texto colado, o Orb espera o seu sim."),
                new("lock", "violet", "Atualização com assinatura", "Da próxima versão em diante, só entra o que saiu daqui.")
            }
        },
        new("4.12.1", new(2026, 12, 25), "Quanto já baixou, de quanto", new[]
        {
            "A mini ilha do download mostra a porcentagem e quanto já baixou do total."
        }, Array.Empty<string>())
        {
            Lead = "A mini ilha do download cresceu e conta a história inteira.",
            Highlights = new Highlight[]
            {
                new("download", "sky", "A porcentagem e o tamanho", "Ao lado da ilha: 42%, 516 MB de 1,2 GB. O clique abre a pasta.", "recolhida/Download em andamento", "Ver a opção"),
                new("bell", "accent", "Cada aviso com seu ícone", "O balão mostra o aplicativo que chamou, com a luz na cor dele."),
                new("sparkle", "violet", "Rolagem mais suave", "A roda anda menos a cada giro e nada passa sem ser visto.")
            }
        },
        new("4.12.0", new(2026, 12, 25), "O download na sua própria mini ilha", new[]
        {
            "O download aparece numa mini ilha ao lado, com a porcentagem no meio e o progresso na borda.",
            "O balão e a página Notificações mostram o ícone de verdade de cada aplicativo.",
            "A luz do balão acompanha a cor do ícone."
        }, new[]
        {
            "A rolagem anda menos a cada giro da roda e não pula mais conteúdo.",
            "As bordas que somem ao rolar cobrem bem menos texto."
        })
        {
            Lead = "Quanto falta para baixar, de relance, mesmo com música tocando.",
            Highlights = new Highlight[]
            {
                new("download", "sky", "Uma mini ilha para downloads", "A porcentagem fica ao lado da ilha. O clique abre a pasta.", "recolhida/Download em andamento", "Ver a opção"),
                new("bell", "accent", "Cada aviso com seu ícone", "O balão mostra o aplicativo que chamou, com a luz na cor dele."),
                new("sparkle", "violet", "Rolagem mais suave", "A roda anda menos a cada giro e nada passa sem ser visto.")
            }
        },
        new("4.11.0", new(2026, 12, 25), "A foto de quem escreveu", new[]
        {
            "A mensagem do WhatsApp chega com a foto da pessoa. Sem foto, ficam as iniciais."
        }, Array.Empty<string>())
        {
            Lead = "Você reconhece quem chamou no WhatsApp antes de ler o nome.",
            Highlights = new Highlight[]
            {
                new("user", "accent", "Quem escreveu, de cara", "A foto da pessoa aparece no balão da mensagem."),
                new("send", "sky", "Responda sem sair daqui", "Toque em Sim, escreva e envie pela ilha.", "notificacoes/Responder pela ilha", "Ver a opção"),
                new("sparkle", "violet", "Escolha o seu agente", "Claude Code, Codex e Cursor em uma lista só.", "integracoes/Conectar um agente", "Conectar")
            }
        },
        new("4.10.0", new(2026, 12, 25), "Codex e Cursor na ilha", new[]
        {
            "Conecte o Codex e o Cursor, além do Claude Code. É só escolher na lista.",
            "O Codex conectado mostra quando trabalha, quando pede permissão e quando termina."
        }, new[]
        {
            "O fim de uma tarefa do Cursor não aparece mais com o nome do Claude Code."
        })
        {
            Lead = "Seus agentes de IA avisam na ilha, sem você ficar olhando a janela deles.",
            Highlights = new Highlight[]
            {
                new("sparkle", "accent", "Escolha o seu agente", "Claude Code, Codex e Cursor em uma lista só.", "integracoes/Conectar um agente", "Conectar"),
                new("check", "sky", "Saiba quando terminou", "A ilha avisa assim que a resposta fica pronta."),
                new("send", "violet", "Responda sem sair daqui", "Mensagem do WhatsApp chega, você toca em Sim e escreve.", "notificacoes/Responder pela ilha", "Ver a opção")
            }
        },
        new("4.9.1", new(2026, 12, 25), "Atualização mais segura", new[]
        {
            "Antes de voltar para uma versão anterior, a ilha confirma se a atual saiu mesmo do ar."
        }, new[]
        {
            "Logo depois de atualizar, a ilha não oferece mais a versão antiga."
        })
        {
            Lead = "Um acerto na atualização. As novidades de hoje continuam aqui.",
            Highlights = new Highlight[]
            {
                new("download", "accent", "Só para a frente", "A ilha não troca mais a versão nova pela antiga por engano."),
                new("send", "sky", "Responda sem sair daqui", "Mensagem do WhatsApp chega, você toca em Sim e escreve.", "notificacoes/Responder pela ilha", "Ver a opção"),
                new("sparkle", "violet", "Conheça a ilha", "Como abrir, escolher as seções e falar com o Orb.", "geral/Apresentação da ilha", "Ver a apresentação")
            }
        },
        new("4.9.0", new(2026, 12, 25), "A ilha se apresenta", new[]
        {
            "Na primeira abertura, a ilha mostra como usar e deixa escolher as seções.",
            "O modo jogo só entra em jogos. Vídeo e trabalho em tela cheia não contam mais.",
            "Inbox agora é Notificações, e Mirror agora é Espelho.",
            "Criar atalho ficou simples: digite o nome do programa e clique, ou arraste o arquivo.",
            "Chegou mensagem no WhatsApp? A ilha pergunta se você quer responder ali mesmo.",
            "Enquanto você responde, o Orb espia por trás do balão e reage ao que lê. Dá para desligar.",
            "Os avisos dos outros programas agora chegam também na versão baixada pelo site.",
            "Os atalhos mostram o ícone de verdade de cada programa.",
            "Calendário redesenhado, com o dia em destaque. Evento sem hora vale o dia todo."
        }, new[]
        {
            "Avisos que chegam com a ilha escondida por um vídeo esperam você voltar.",
            "O dia escolhido no calendário não fica mais achatado.",
            "Se o Windows estiver com os avisos desligados, Configurações diz o motivo."
        })
        {
            Lead = "Quem instala agora aprende a usar em um minuto. Você também pode ver.",
            Highlights = new Highlight[]
            {
                new("send", "accent", "Responda sem sair daqui", "Mensagem do WhatsApp chega, você toca em Sim e escreve.", "notificacoes/Responder pela ilha", "Ver a opção"),
                new("sparkle", "accent", "Conheça a ilha", "Como abrir, escolher as seções e falar com o Orb.", "geral/Apresentação da ilha", "Ver a apresentação"),
                new("zap", "violet", "Jogo é jogo", "A ilha reconhece jogos e deixa vídeo e trabalho em paz.", "jogos/Modo jogo automático", "Ver o modo jogo"),
                new("bell", "sky", "Tudo em português", "Notificações e Espelho, com um nome só em todo lugar.")
            }
        },
        new("4.8.1", new(2026, 12, 24), "Ícone novo", new[]
        {
            "O app tem um ícone novo, com o Tz e uma órbita em volta.",
            "Dá para avisar sobre uma resposta imprópria da IA, pela bandeira ao lado dela."
        }, Array.Empty<string>())
        {
            Lead = "A ilha está de cara nova na barra de tarefas.",
            Highlights = new Highlight[]
            {
                new("sparkle", "violet", "Ícone novo", "O Tz em órbita, no app e no site."),
                new("flag", "pink", "Avise sobre a IA", "Resposta imprópria? Toque na bandeira ao lado dela.", "orb/IA do Orb", "Ver a IA do Orb"),
                new("check", "sky", "O resto continua igual", "Seus dados e ajustes ficam como estão.")
            }
        },
        new("4.8.0", new(2026, 12, 24), "Novo nome: TzOrbity", new[]
        {
            "O app agora se chama TzOrbity. É o mesmo de antes: só o nome mudou.",
            "Seus dados, ajustes e o início com o Windows vêm junto, sem você fazer nada.",
            "O instalador também usa o nome novo."
        }, Array.Empty<string>())
        {
            Lead = "O app mudou de nome. O que você guardou nele continua no lugar.",
            Highlights = new Highlight[]
            {
                new("orb", "accent", "Agora é TzOrbity", "Nome novo na ilha, no menu Iniciar e no site."),
                new("check", "sky", "Tudo continua com você", "Notas, tarefas, agenda e ajustes são levados na primeira abertura."),
                new("download", "violet", "Atualiza como sempre", "As próximas versões chegam sozinhas, pelo mesmo caminho.")
            }
        },
        new("4.7.1", new(2026, 12, 24), "Revisão geral: som, agenda e atualização", new[]
        {
            "A agenda entende \"segunda terça do mês\", \"última sexta\" e reuniões quinzenais.",
            "O som de Ambiente volta sozinho quando você troca ou reconecta o fone."
        }, new[]
        {
            "O volume da ilha acompanha o fone ou a caixa em uso, mesmo trocando com o app aberto.",
            "Aumentar o volume com o som mudo volta a tocar, em qualquer controle da ilha.",
            "\"Atualizar agora\" espera o download terminar antes de reiniciar.",
            "Um timer novo começa do zero, mesmo com outro andando.",
            "Copiar uma imagem fixada entrega o tamanho original.",
            "Reuniões canceladas somem, e as de outro país seguem o horário de verão de lá.",
            "Gravações longas e arquivos grandes aparecem na bandeja quando terminam."
        })
        {
            Lead = "Uma versão de consertos: som, agenda, atualização e timer mais confiáveis.",
            Highlights = new Highlight[]
            {
                new("headphones", "sky", "O volume segue o fone", "Trocou para o fone ou a caixa? A ilha controla o som certo."),
                new("calendar", "violet", "Agenda no dia certo", "Reuniões quinzenais, mensais e de outros países aparecem na hora certa."),
                new("download", "accent", "Atualização sem susto", "O app espera o download terminar antes de reiniciar.")
            }
        },
        new("4.7.0", new(2026, 12, 24), "O Orb ganhou corpo", new[]
        {
            "O Orb virou uma esfera que reage à sua voz, na ilha e quando você o chama.",
            "Peça várias coisas de uma vez, e ele faz na ordem.",
            "Diga \"dispensar\" ou \"só isso\" e ele sai da tela na hora.",
            "A página do Orb sugere o que pedir, com um clique.",
            "\"E aí, Orb\" tem página própria nas Configurações, com exemplos.",
            "Novidades mais claras: destaques com atalhos e versões antigas fechadas."
        }, new[]
        {
            "O Orb sabe quando é vídeo e entende \"pausar o vídeo\".",
            "As luzes do envio correm sem travar.",
            "O Orb pesa bem menos em PCs sem placa de vídeo, com o mesmo visual.",
            "O Mixer de volume abre na hora.",
            "A barra lateral rola um ícone por vez, sem pular seções.",
            "\"Escutar sempre\" ficou bem mais leve e volta a ouvir em 2 s se o Windows parar."
        })
        {
            Lead = "Ele aparece em pessoa, entende mais de um pedido e sai quando você dispensa.",
            Highlights = new Highlight[]
            {
                new("orb", "accent", "O Orb em pessoa", "Uma esfera com olhos que reage à sua voz e sugere o que pedir.", "ilha:orb", "Ver o Orb"),
                new("zap", "violet", "Vários pedidos numa frase", "\"Pause o vídeo e abra o Spotify.\" Ele faz os dois.", "orb", "Ver exemplos"),
                new("mic", "sky", "Diga \"dispensar\"", "Ou \"só isso\". O Orb sai da tela na hora."),
                new("sliders", "orange", "Mais leve", "O Orb pesa bem menos, com o mesmo visual, e o Mixer abre na hora.")
            }
        },
        new("4.6.0", new(2026, 12, 24), "Fale com a sua ilha", new[]
        {
            "Ensine a sua voz: o Orb ouve melhor e não ativa sozinho.",
            "Os olhos do Orb reagem: comemoram, estranham e pensam.",
            "Peça listas e mensagens formais.",
            "Escolha se as mensagens começam com minúscula e se levam ponto final.",
            "Conecte o Claude Code e saiba quando ele pede permissão.",
            "O Calendário mostra \"Entrar\" perto da hora da reunião.",
            "A Prateleira copia com um clique.",
            "Seções mais compactas e Espelho maior.",
            "O Timer rápido agora fica no Pomodoro. Relógio mundial e Ambientação saíram do Início.",
            "Uma bolinha e um aviso contam quando chega versão nova."
        }, new[]
        {
            "O Orb acerta qual é o segundo monitor.",
            "\"Escutar sempre\" volta sozinho quando o Windows para de ouvir.",
            "Conversa ou TV ao fundo não prende mais o Orb.",
            "Timers por voz aceitam segundos.",
            "A barra lateral ficou mais nítida.",
            "A resolução escolhida no Espelho passou a valer."
        })
        {
            Lead = "O Orb chegou. Peça em voz alta ou escrevendo, e ele faz por você.",
            Highlights = new Highlight[]
            {
                new("mic", "accent", "E aí, Orb", "Brilho, volume, música, timers e programas, só pedindo.", "orb", "Conhecer o Orb"),
                new("chat", "violet", "WhatsApp pela ilha", "\"Manda um oi pra Maria.\" Ele acha a pessoa, envia e confirma.", "ilha:orb", "Escrever para o Orb"),
                new("sparkle", "sky", "IA grátis, se quiser", "Tira dúvidas, pesquisa na internet e escreve por você.", "orb/IA do Orb", "Escolher a IA"),
                new("home", "orange", "18 widgets no Início", "Arquivos, Agentes de IA, Controles e mais. Veja a prévia e arraste.", "ilha:inicio", "Montar o Início"),
                new("monitor", "violet", "Cada monitor no ponto", "Brilho e contraste de cada tela, num widget ou por voz.", "ilha:inicio", "Adicionar o widget"),
                new("globe", "pink", "Internet só com seu sim", "Clima, letras e capas perguntam antes de buscar.", "privacidade", "Ver privacidade")
            }
        },
        new("4.5.0", new(2026, 12, 23), "Monte o Início do seu jeito", new[]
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
        new("4.4.0", new(2026, 12, 23), "Download bem menor", new[]
        {
            "O download completo ficou bem menor."
        }, Array.Empty<string>()),
        new("4.3.0", new(2026, 12, 23), "Olhos novos e seções redesenhadas", new[]
        {
            "Cometa na abertura e olhos novos, que seguem o cursor.",
            "Ondas nos timers e borda laranja que conta o tempo na ilha recolhida.",
            "Barra lateral e oito seções redesenhadas.",
            "Configurações com busca.",
            "Claude Code ao vivo, bateria em cápsula e novo balão de notificações."
        }, new[] { "Animações mais fluidas e correções nos olhos." }),
        new("4.2.0", new(2026, 12, 22), "Diagnóstico e mais estabilidade", new[]
        {
            "Página de Diagnóstico, com a saúde do app e o que fazer se algo falhar."
        }, new[]
        {
            "A ilha se recupera sozinha de mais falhas.",
            "Notificações, ajustes e encerramento mais seguros."
        }),
        new("4.1.0", new(2026, 12, 21), "Prateleira e Início renovados", new[]
        {
            "Novo visual da Prateleira e do Início.",
            "A ilha aparece mais rápido: o que é pesado carrega depois."
        }, new[] { "Um módulo com defeito não derruba mais a ilha." }),
        new("4.0.0", new(2026, 12, 21), "Olhos expressivos e modo jogo", new[]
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
