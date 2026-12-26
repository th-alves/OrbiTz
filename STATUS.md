# Registro de funcionalidades — TzOrbity

Legenda: ✅ implementado · 🟡 implementado com limitação · ⛔ bloqueado por limitação técnica · ⏳ pendente
**Estado:** o app é compilado e executado em **Windows 10/11 x64** (o aviso antigo de "escrito no Linux, nada executado
no Windows" não vale mais). A cada push o CI compila, roda os testes de núcleo, a matriz de DPI, o caso **o app abre**
(`--smoke`, instancia a janela nos estados recolhido/expandido) e as **fixtures** de capa 16:9 e moldura do espelho
(`--fixture`). Os números de desempenho medidos nesta máquina, com data, estão em `docs/PERF.md`.

## Etapa 1 — Estrutura principal
- ✅ Ilha no topo com estilos Clássico e Flutuante
- ✅ Aparências Liquid Glass / Dark Glass / Solid Black
- ✅ Vidro: captura do que está atrás, refeita **a cada 500 ms enquanto a ilha está aberta** (teto de frequência; antes era só a foto do instante em que abriu e ficava velha quando a janela de trás mexia)
- ✅ Largura/altura (expandida e recolhida), posição (centro/esq./dir./arrastada), arrastar para reposicionar
- ✅ Animações de mola (expandir, recolher, banner, troca de página, indicador, botões)
- ✅ Expandir por hover e/ou clique, atraso configurável; recolhimento por inatividade
- ✅ Vários monitores (escolha do monitor; arrastar entre monitores); DPI por monitor (PerMonitorV2)
- ✅ Comportamento em tela cheia (ocultar / não expandir / normal)
- ✅ Configurações completas, persistência, restaurar padrões, iniciar com o Windows, ícone na bandeja
## Etapa 2 — Integrações com o Windows
- ✅ Mídia via SMTC (Spotify, Apple Music p/ Windows e outros que exponham SMTC), play/pause/próx./ant., aleatório, repetir, progresso, volume do sistema
- ⛔ Capas animadas: o SMTC só entrega imagem estática
- 🟡 Notificações do Windows (UserNotificationListener): exigem app **empacotado (MSIX)** — veja docs/MSIX.md. Sem isso a Inbox funciona só com notificações do próprio app/hooks/`--notify` e a interface mostra o motivo
- ⛔ WhatsApp: só aparece se o Windows entregar a notificação (mesma dependência acima); nenhum acesso a mensagens privadas
- ✅ Bateria (% e carregando, alertas de 20% e 10%)
- ✅ Volume (slider + mudo); 🟡 brilho: tela interna via WMI (só notebooks) e externos via DDC/CI (depende do monitor)
- 🟡 Bluetooth: estado do rádio e dispositivos conectados; bateria só quando o dispositivo/Windows informam
- ✅ Detecção de microfone em uso e do app responsável (indicador laranja no notch)
- ✅ Monitoramento de Downloads e Capturas de Tela
## Etapa 3 — Produtividade
- ✅ Notas (criar/editar/excluir, salvar automático, persistem)
- ✅ Tarefas (prioridade, concluir, editar com duplo clique, excluir)
- ✅ Foco: Pomodoro configurável, temporizador, cronômetro, notificação ao fim
- ✅ Agenda: eventos locais + calendários externos via link ICS; eventos recorrentes (RRULE/COUNT/EXDATE/RECURRENCE-ID) e fusos (TZID) tratados (ver Etapa 30)
- ✅ Atalhos personalizados (programas, pastas, sites, `ms-settings:` etc.)
## Etapa 4 — Avançado
- 🟡 Agentes de IA: detecção por processo/HTTP; estado exato apenas via hooks (README); sem dados inventados
- ⛔ Limites de uso (sessão/semana) por API oficial: não existe para Claude Code/Codex/Cursor; anéis só com dados que você fornecer
- 🟡 Ícones dos provedores: usamos badges de letra (não embutimos logos de marcas)
- ✅ Bandeja de arquivos: adicionar, arrastar para fora, abrir, remover sem apagar, ligar/desligar monitoramento
- ✅ Mirror: seleção de câmera, moldura na **proporção do quadro** (4:3, 16:9…), espelhar ligado/desligado, resolução numa **lista suspensa** com os formatos do dispositivo (sem ciclar um por clique) e **taxa de quadros** em seletor próprio quando a resolução passa de 30 fps, tela cheia com um clique; abre só quando ligado, fecha ao sair; sem gravação
- 🟡 Ditado: reconhecimento do Windows (exige "reconhecimento de voz online" ativo); texto vai ao clipboard/colar na janela ativa
- ✅ Widgets: clima (Open-Meteo), previsão de 3 dias, bateria, música
- ⛔ Tela de bloqueio: sem API pública; widgets ficam dentro da ilha
## Etapa 5 — Redesign "Foco" (estilo MacBook / empresarial)
- 🟡 Página **Foco** (nova, 3º ícone da barra): cartões Pomodoro | Timer | Cronômetro + Beber água, como na referência
- ✅ Pomodoro, Timer e Cronômetro **independentes** (rodam juntos); relógio por timestamp, sem deriva
- ✅ Pílula recolhida mostra o último iniciado: ícone coral | rótulo | tempo em coral (+N se houver outros rodando); alarga com overshoot
- ✅ Água: contador diário persistente (water.json), toque nas gotas, lembretes opcionais (08h–22h) pela ilha
- ✅ Animações: entrada em cascata, molas, anel com brilho, onda sonora, chips deslizantes, switch elástico, destaque da barra em gota (Etapa 87)
- 🟡 Padrão novo: 760×356, visual Solid Black (use "Restaurar layout padrão" nas configurações para aplicar)
- ⚠️ Compilação WPF não executada neste ambiente: só validação de sintaxe com Roslyn
## Etapa 6 — Estilo Foco em toda a ilha + correção do ghosting
- ✅ **Bug de ghosting corrigido:** `K.FadeIn` deixava a animação de opacidade "presa" em 1 (HoldEnd), e a transição de abas não conseguia apagar a página que saía. Agora a animação é liberada ao terminar e a troca é em sequência (a antiga sai, depois a nova entra; nunca duas visíveis)
- ✅ Tokens globais: cartões índigo + borda fina, acento coral (K.Blue agora é coral), texto Dim/Faint arroxeado, campos de texto e sliders no mesmo padrão
- ✅ Botão primário = pílula branca com texto escuro (como o "Iniciar")
- ✅ Início, Mídia e Inbox refeitos em cartões com cabeçalho mono + ícone coral; Produtividade com abas em chips deslizantes
- ✅ Sistema, Arquivos, IA, Espelho e Ditado herdam os tokens novos
## Etapa 7 — Configurações, Anotações, LED e recolher
- ✅ Janela de Configurações refeita: barra lateral, cartões índigo, switches/sliders coral, chips de escolha, barra de título escura
- ✅ Anotações: lista em cartões (título, prévia, data) com marcador coral, editor maior e rodapé limpo
- ✅ Pílula recolhida: só um LED pulsando (laranja = ocioso, verde = ativo: foco rodando, mídia tocando, agente de IA, câmera, ditado ou microfone em uso) — **removido depois:** o LED não existe mais; hoje a pílula recolhida mostra o horário ao centro e a faixa ao vivo (mídia, timer, download ou compromisso) nas bordas
- ✅ Recolher: causa da demora corrigida (espera dupla de 1,6 s). Novas opções em Comportamento: animação (instantânea/rápida/suave), atraso ao tirar o mouse (ms) e recolher por inatividade
- 🟡 Os indicadores de microfone/câmera da pílula foram substituídos pelo LED verde; o detalhe continua na página Sistema — **hoje a pílula não mostra indicador nenhum** (com o LED fora, mic e câmera só aparecem na página Sistema)
- 🟡 Largura recolhida padrão agora 150 (use "Restaurar layout padrão")
## Etapa 8 — LED à direita, ícones reais, contador e scroll
- ✅ LED agora no lado direito da pill; brilho por gradiente radial + fade cruzado laranja/verde (o DropShadowEffect reprocessado a cada frame era a causa do engasgo) — **removido depois:** sem LED, o direito da pílula hoje é o espectro da faixa ao vivo
- ✅ Contador do Inbox: número centralizado, anel preto, posição fixa no canto do ícone e "pulo" elástico ao mudar
- ✅ Ícones reais (Ui/BrandIcons.cs): Claude, OpenAI/ChatGPT, Codex, Cursor, Gemini, Ollama, LM Studio — usados nos agentes de IA, no banner de notificação e nos grupos do Inbox; ícone "faísca" próprio na barra de navegação (no lugar do texto "AI")
- ✅ Scroll reescrito (alvo acumulado + suavização por frame): serve para todas as páginas e para as Configurações
- ℹ️ Logos: vetores do pacote aberto @lobehub/icons-static-svg (MIT); as marcas pertencem aos respectivos donos e aparecem só para identificar o app/agente
## Etapa 9 — Motion design e bordas
- ✅ Bordas que vazavam: `ClipToBounds` em Border com CornerRadius recorta em retângulo. Novo `K.RoundClip` (recorte arredondado) aplicado no cartão de Mídia, capas, miniaturas de arquivos e espelho da câmera
- ✅ Expandir/recolher reescrito: largura, altura e raio em molas diferentes (morph), conteúdo entra depois com escala + subida; ao recolher o conteúdo some primeiro e só depois a forma encolhe
- ✅ Causa do engasgo: BlurEffect no painel inteiro a cada frame (renderização por software) — removido; região da janela só é recriada quando muda
- ✅ Camada `Motion` (Core/Motion.cs): presets de mola, Reveal/RevealAll/RevealPage; menu inferior e cartões de todas as páginas entram em cascata (também ao trocar de aba e de sub-aba)
## Etapa 10 — Premium Night Black (v2.1)
- ✅ **Clássico colado na borda:** `Floating` estava fixo em `true` (o Clássico nunca era aplicado). Agora segue `S.Style`; no Clássico a ilha sobe até `y = 0`, sem margem, com a silhueta de notch (`NotchGeo`: topo reto, ombros côncavos, base arredondada) e borda só nas laterais/base
- ✅ Paleta global neutra: preto puro, cartões #141416, bordas 1 px, acento monocromático (branco). Cada seção usa no máximo uma cor (violeta na mídia, azul na água, verde nos switches). Tokens renomeados: `Coral`→`Accent`, `CoralGradient`→`AccentGradient`, `Blue`→`Sky`
- ✅ Fonte **Inter** embutida (pasta `Fonts/`, licença OFL) com algarismos tabulares nos números; rótulos em caixa alta espaçada (`K.Cap`/`K.Spaced`); se a fonte falhar, cai para Segoe UI Variable
- ✅ **Timers** refeito no layout da referência: Pomodoro (anel branco), Temporizador (ondas + chips + Iniciar/Cancelar), Cronômetro (lista de voltas rolável), Beber água (gotas + switch verde)
- ✅ **Mídia** no estilo "Now Playing": capa arredondada, origem + equalizador, barra violeta com bolinha, três botões. Capa de vídeo 16:9 preenche sem corte; capa retrato/ultrawide pode ser mostrada inteira (Configurações → Efeitos → "Capa inteira")
- ✅ **Recolhida com mídia tocando:** só o ícone (música/vídeo) à esquerda e o espectro real do áudio à direita (`SpectrumService`: loopback WASAPI + FFT; só captura quando há consumidor)
- ✅ **Notas** no estilo da referência (lista + editor monoespaçado, lixeira vermelha, "salvo HH:mm")
- ✅ **Ambientação (nova):** 8 sons em camadas (chuva, floresta, cafeteria, escritório, lo-fi, fogueira, riacho, ondas), volume por som, volume geral, desligar sozinho em 15/30/60 min (fade de ~12 s) e "Parar tudo"
- ✅ **Início** no layout "Minimal": Sistema (CPU/RAM/disco), Relógio, Tocando agora, Bateria, Som e luz, Clima e Agenda (sem o widget de iniciar apps); role para ver a 3ª linha
- ✅ Barra de seções: lente em mola mais macia, ícones que acendem/crescem conforme a lente passa, página nova entra pela direção certa
- ℹ️ Os sons da Ambientação são **sintetizados** (sem arquivos nem direitos autorais). Para usar gravações reais, coloque `rain.mp3`, `forest.mp3`, `cafe.mp3`, `office.mp3`, `lofi.mp3`, `fire.mp3`, `stream.mp3` ou `waves.mp3` em `Sounds\` ao lado do app (ou em `%AppData%\TzOrbity\Sounds`)
- 🟡 Validado com compilação de tipos fora do Windows e teste numérico do motor de áudio; **não** foi executado em Windows: confira visualmente e me diga o que ajustar
## Etapa 11 — Ajustes após o primeiro teste (v2.2)
- ✅ **Ilha recolhida com atividade ao vivo:** timers em andamento (Pomodoro, Temporizador, Cronômetro) aparecem com ícone + tempo; mídia continua com ícone + espectro; os dois juntos alargam a ilha (timer à esquerda, mídia à direita). Cada troca de combinação é registrada em `log.txt`
- ✅ Seleção legível: o texto ficava escuro sobre fundo escuro e o branco vazava nos cantos porque os chips eram opacos e cobriam o destaque. `ChipRow` refeito em camadas (pílulas → lente branca → texto) com a **mesma mola da barra de seções** (380/21, esticar/achatar, texto acende conforme a lente passa)
- ✅ Barra de seções: botões com o mesmo tamanho e raio da lente (o realce de hover não vaza mais) e ícones vetoriais de traço fino
- ✅ Gotas de água: a área de clique agora é a célula inteira (antes só os pixels do contorno)
- ✅ Caracteres estranhos em "Mix" e "Parar tudo": o código dos ícones tinha barra invertida duplicada
- ✅ **Sistema** refeito no estilo da Início: caixa de itens ativáveis (Bateria, Wi-Fi, Bluetooth, Microfone), caixa de controles (Volume, Brilho, Contraste) e caixa de dispositivos conectados. Wi-Fi e Bluetooth ligam/desligam de verdade pelos rádios do Windows
- ✅ Conjunto de ícones vetoriais novo (35) e ícone de bateria desenhado em código (preenchimento proporcional, cor por nível, raio ao carregar)
## Etapa 12 — Estilos de animação e mídia (v2.3)
- ✅ **Estilo da animação ao abrir/fechar** (Configurações → Efeitos e Fluidez): Fluida (padrão), Elástica, Cristal, Precisa e Bolha. Cada estilo é um perfil de molas em `Core/AnimProfiles.cs` (forma, conteúdo, cascata dos cartões e recolher). Ao trocar, a ilha faz uma prévia sozinha; há também o botão "Pré-visualizar animação"
- ✅ Mídia: o app agora escuta **todas** as sessões do Windows e prefere a que está tocando (antes só a "sessão atual", que podia ser um Spotify pausado enquanto o vídeo tocava no Chrome). Sem capa, a página de mídia mostra um ícone de vídeo/música
## Etapa 13 — Gestos, downloads, agenda, letras, cor da capa, clipboard, foco e sons (v2.4)
- ✅ **Hover corrigido:** o padrão agora é abrir só no **clique**. Configurações → Comportamento tem um seletor único "Abrir a ilha ao: Clicar / Passar o mouse / Os dois" (antes eram duas caixas independentes e o hover continuava ligado). Quem já usava "clicar" é migrado automaticamente (uma vez, via `SettingsVersion`)
- ✅ **Gestos na ilha recolhida:** rolar = volume do sistema (3% por passo, com HUD na própria pílula) · botão do meio = play/pause · arrastar de lado = próxima/anterior (com "empurrão" elástico). Com mídia tocando, para **mover** a ilha segure **Ctrl** e arraste
- 🟡 **Download ao vivo:** a pílula mostra ícone + tamanho baixado + velocidade e uma linha fina animada. **Sem porcentagem:** o navegador não informa o tamanho final à pasta, então a barra é "em andamento" (indeterminada) e só enche (verde) quando o arquivo realmente termina. Detecta .crdownload (Chrome/Edge/Brave), .part (Firefox), .opdownload (Opera)
- ✅ **Próximo compromisso:** a pílula avisa "Título · em 9 min" e, nos últimos 5 min, contagem regressiva mm:ss em laranja; "agora" por 1 min. Antecedência configurável (0 = desligado). Eventos de dia inteiro são ignorados. RRULE/TZID foram tratados depois (ver Etapa 30)
- ✅ **Letra sincronizada** (LRCLIB, gratuito, sem chave): botão no canto da página de Mídia; linha atual centralizada com rolagem em mola; cache em disco; faz fallback para letra sem tempo; só envia título/artista/duração. Pode ser desligada em Privacidade
- ✅ **Cor dinâmica da capa:** cor dominante "viva" extraída da capa (matiz mais pesado por saturação) → espectro e barra de progresso da página de Mídia, espectro e HUD da pílula, brilho atrás da capa. Transição suave entre faixas
- ✅ **Histórico da área de transferência** (nova seção, ícone de prancheta): texto, imagens e arquivos; fixar/desafixar, remover, filtro Tudo/Fixados; clique copia, duplo clique cola (Ctrl+V na janela ativa). Só os **fixados** vão para disco; conteúdo marcado como privado por gerenciadores de senha é ignorado
- ✅ **Não perturbar no Pomodoro:** durante o foco os banners ficam retidos (as notificações seguem para o Inbox). No fim, um único aviso com o resumo. Alarme do Timer, fim do foco e bateria crítica não são retidos
- ✅ **Sons de abrir/fechar:** opcionais (desligados por padrão), sintetizados em código, volume ajustável e botão "Testar som"
- ✅ **Atualização pelo GitHub:** verifica os Releases de th-alves/TzOrbity (a cada N horas), avisa na ilha e, ao tocar no banner, baixa o `TzOrbity-Setup.exe` do Release e atualiza sozinho. Configurações → Comportamento → Atualizações
- ⚠️ Validação: sintaxe de todos os arquivos conferida com Roslyn; **compilação WPF e execução não foram feitas** (sem Windows aqui). Rode `dotnet build` e me mande qualquer erro
## Pendente (decisões tomadas em 19/12/2026)
- 🔁 *(revisto na Etapa 103)* Distribuição: **ficar no Velopack**. MSIX só entra se as notificações do Windows (Inbox/WhatsApp) virarem prioridade de produto; a migração é única, sem manter os dois (docs/DISTRIBUICAO.md).
- ✅ i18n: **adiado**. O app continua em pt-BR inline; extrair para `.resx` só quando o inglês entrar no escopo.

## Etapa 14 — Correções e organização (v2.4.1 / v2.4.2)
- ✅ **Temporizador com segundos:** role o mouse sobre os minutos ou sobre os segundos para ajustar (Shift = de 5 em 5). A dica fica abaixo dos números
- ✅ **Barra inferior organizável:** Configurações → Módulos, setas ‹ › em cada módulo e "Restaurar ordem padrão da barra"
- ✅ **Cartões do Início organizáveis:** mostrar/ocultar e reordenar em Configurações → Módulos; "Tocando agora" sempre ocupa 2 colunas
- ✅ **Letra da música:** volta a aparecer (a cor de fundo sem `#` derrubava a montagem das linhas e o app mostrava "Sem conexão"); linha cantada centralizada no painel, com fundo próprio e sombra
- ✅ **Ilha não some no print:** a camada de captura (Win+Shift+S, ShareX, Greenshot, Lightshot, Snagit…) não é mais tratada como app em tela cheia
- ✅ Armazenamento local: texto genérico, sem mostrar o caminho do perfil do usuário

## Etapa 15 — Mixer de volume (v2.5.0)
- ✅ **Mixer de volume na ilha:** volume e mudo de cada app que usa o som, com o ícone real do programa e medidor ao vivo; rolar o mouse ajusta de 2 em 2 (Shift = 10)
- ✅ **Geral:** volume e mudo do sistema, com o nome da saída atual
- ✅ **Saída:** troca o dispositivo de áudio padrão (fones, caixas, monitor) com um clique
- ✅ Só atualiza enquanto a página está aberta. Módulo "Mixer de volume" em Configurações → Módulos

## Etapa 16 — Ícone oficial (v2.5.1)
- ✅ **Novo ícone "Tz" neon:** no exe, na barra de tarefas, na janela de Configurações, na bandeja do sistema e no instalador (Assets/TzOrbity.ico, 16–256 px)

## Etapa 17 — Barra lateral e nova página de Notas (v2.6.0)
- ✅ **Barra de seções na lateral direita:** ícones em coluna, lente deslizando na vertical, engrenagem fixa embaixo, rolagem com bordas esmaecidas quando há muitas seções; troca de páginas na vertical
- ✅ **Notas redesenhadas:** painel de formatação (Negrito, Itálico, Riscado, Código, Lista, Numerada, Título) + editor em cartão, expansível
- ✅ **Cabeçalho das notas:** contador, alternador Lista/Formatar, indicador de salvo, nova, exportar (.txt), excluir e ajuda com atalhos
- ✅ Formatação salva junto da nota (campo `Rich`), notas antigas continuam abrindo
- ✅ Correções: lente fora do lugar ao abrir a ilha; editor não recebia teclado

## Etapa 18 — v2.7.0
- Sistema: bateria dos dispositivos Bluetooth com anel de LEDs animado, ícone por tipo, layout compacto quando o card é baixo; clique abre o Bluetooth do Windows.
- Correção: destaque da barra lateral ia para o Início ao abrir o Inbox.

## Etapa 19 — Motion centralizado e continuidade (v2.9.0)
- ✅ **Relógio único:** `Core/Motion/MotionHost.cs` — uma assinatura de `CompositionTarget.Rendering` para o app inteiro e um `dt` por quadro. `MotionLoop`, rolagem suave, espectro, anel de bateria e página Foco passaram a ser consumidores desse relógio (antes eram ~25 assinaturas independentes).
- ✅ **Posse de propriedade:** `Core/Motion/MotionEngine.cs` — cada (objeto, propriedade) tem no máximo uma track. Retarget preserva velocidade e parte do valor visual atual; ao assentar, o valor vira local e a track sai do registro (fim do `FillBehavior.HoldEnd` preso). `Interaction` (hover/press/tint), cores, opacidades e escalas passam por aí.
- ✅ **Sem saltos na interrupção:** reabrir no meio do fechamento não salta mais (`_expO <= 0,001` em vez de 0,05); troca de página não força o fim da anterior; mudar configuração não assenta mais as molas.
- ✅ **Páginas em tracks:** saída e entrada independentes; a página só sai da árvore quando a opacidade assenta (fim do hack `_pg`/`_incoming`/`FinishTransition` forçado).
- ✅ **Menos layout por quadro:** lente da barra e destaque dos chips esticam por **escala** (não por Width/Height); geometria do modo Flutuante é reaproveitada (`RectangleGeometry` mutável); a largura da pílula só muda quando muda de verdade.
- ✅ **Sem blur de software por quadro:** o antigo `Soft()` foi removido; a borda (`_outline`) engrossa conforme a velocidade da forma — identidade a custo zero, repouso idêntico ao anterior.
- ✅ **Custo em repouso:** a página Foco desliga o laço quando nada se move (relógio por evento + texto a 16 Hz); respiração do anel de bateria e do LED viraram tracks pausáveis; `_clockT` só roda recolhida; a checagem de tela cheia não enumera processos quando o modo é "normal".
- ✅ **Configurações granulares:** `SettingsChange` (Look/Layout/Motion/Modules/Behavior). Arrastar um slider não reconstrói a barra de seções nem mata animações.
- ✅ **Intensidade do movimento:** Configurações → Efeitos e Fluidez → Discreto / Natural / Expressivo, mapeado em amplitude, defasagem e firmeza sobre os mesmos cinco presets (Natural = comportamento anterior).
- ✅ **Medidor de quadro:** `Ctrl+Shift+M` mostra p50/p95, quadros longos e consumidores ativos.
- ✅ **Tokens:** `Core/Motion/Tz.cs` concentra molas (Form/Edge/Content/Fade/Lift/Lens/Sheet/Exit/Settle), defasagens e distâncias.
- 🟡 **Ainda não implementado:** morph de conteúdo com matched geometry (LED → bloco, tempo recolhido → anel, espectro contínuo) e sombra externa — dependem de redesenhar as três superfícies e de decidir região/hit-test da janela.
- ⚠️ Validado por `dotnet build` (0 erros). **Não executado visualmente** — confira as animações e me diga o que ajustar.

## Etapa 20 — Matched geometry, sombra externa e cor por mola (v2.9.1)
- ✅ **Matched geometry (Etapa 4):** `Core/Motion/Matched.cs` mede origem e destino no layout real e leva um **portador** por transformação (posição + escala), revelando o herói na chegada. O ícone/LED da pílula recolhida viaja até a **capa** (Mídia) ou o **anel** (Foco) — `PageBase.Hero`. Medida que falha = nenhum efeito: nunca quebra layout, no pior caso não há continuidade.
- ✅ **Espectro contínuo:** a fase das barrinhas vem do relógio global (`MotionHost.Now`); trocar de superfície (pílula ↔ página) não reinicia mais a animação.
- ✅ **Sombra externa:** halo real (`DropShadowEffect`) atrás da silhueta; a região da janela cresce 24 px e o halo **não** rouba cliques — fora da ilha o `WM_NCHITTEST` devolve `HTTRANSPARENT`. Só no estilo Flutuante (no Clássico os ombros côncavos deixariam preto nos "ears"). Interruptor em Configurações → Efeitos e Fluidez → "Sombra externa".
- ✅ **Cor por mola:** `MotionEngine.ToColor(..., SpringSpec)` — o tom assenta em vez de parar numa duração; `Interaction.Tint` passou a usar.
- 🐞 **Correção de runtime:** `Math.Clamp(x, 0, negativo)` lançava `ArgumentException` quando uma mola ultrapassava zero no fechamento rápido; a exceção era engolida pelo handler global e **abortava o resto do quadro**. Geometria agora nunca recebe valor negativo, a região da janela ignora medidas inválidas e dois clamps com máximo calculado (notch, thumb de slider estreito) foram blindados.
- ✅ Verificado em execução: app inicia e permanece vivo; avisos `--notify` sem exceção no log; hit-test real da janela → corpo `HTCLIENT` (1), halo `HTTRANSPARENT` (-1).
- ⚠️ Aparência (portador, halo, cascatas) **não verificada visualmente** — precisa ser olhada rodando.

## Etapa 21 — Observabilidade, energia, backup, testes e verificação visual (v2.10.0)
- ✅ **Diagnóstico embutido:** `Core/Diagnostics.cs` guarda as exceções agrupadas por assinatura (as do `Log.Write` agora contam) e monta um relatório copiável. Configurações → **Diagnóstico**: contadores (sessão, erros, quadros longos), assinaturas mais frequentes, "Copiar relatório", "Abrir pasta de dados", "Limpar registro". Antes um erro engolido pelo handler global degradava a ilha em silêncio (foi assim que um `Math.Clamp` abortava o quadro).
- ✅ **Orçamento de energia:** `MotionHost.Paused` agora **para** o laço de render (não só impede novos quadros); a ilha pausa em `PowerModeChanged` (suspender) e `SessionSwitch` (bloquear/desconectar), ao ficar invisível e ao entrar em tela cheia. Espectro roda a **30 fps** (metade dos quadros) e só com a pílula visível; relógio e checagem de tela cheia param junto.
- ✅ **Backup dos dados:** `Core/Backup.cs` exporta/importa um `.zip` de `%AppData%\TzOrbity` (ajustes, notas, tarefas, água, fixados) sem o log, e **recusa** entradas com subpasta ou `..` (zip é entrada não confiável). Botões em Configurações → Diagnóstico → Dados.
- ✅ **Testes do núcleo:** `Tests/` (runner próprio, sem dependências externas): molas (assentamento, overshoot, atraso, cancelamento), perfis de intensidade, geometria do notch em tamanhos degenerados, cascata radial, backup (round-trip e zip malicioso) e agrupamento do diagnóstico. **26/26 passam** com `dotnet run --project Tests`.
- ✅ **Verificação visual por PNG:** `TzOrbity.exe --shot pasta\ [--state collapsed|banner|expanded] [--page media] [--scale 2] [--style classic|floating]` renderiza a ilha sem animar e sem passar pelo mutex/bandeja/serviços. Primeira validação real feita com ele: silhueta do notch (ombros côncavos), halo da sombra no Flutuante, borda fina, lente da barra e as três páginas conferidas.
- ✅ **Esc fecha a ilha expandida** (antes só o mouse).
- ⏳ Fora desta etapa: paleta de comandos (Ctrl+K), MSIX, assinatura de código, OSD nativo de volume/brilho, i18n, API local para scripts e acessibilidade completa por teclado.

## Etapa 22 — Redesign "Cupertino Dark" (v3.0 visual)
- ✅ **Tokens de superfície:** `K.Surface` virou gradiente vertical (`#19` → `#0E`) em vez de cor chapada, com `K.Raised` (hover/controle) e `K.Knob` (item selecionado). A borda passou de cinza opaco (`#1D1D20`) para **branco translúcido** (`#14FFFFFF` / `#2EFFFFFF`), que é o que lê como "material" em vez de contorno de dashboard.
- ✅ **Acento azul de sistema:** `K.Accent`/`AccentGradient` agora são `#0A84FF` → `#0071E3`. O branco ficou reservado para a ação primária (pílula "Iniciar"); verde/vermelho/laranja só para estado. Sliders de volume e barras de progresso voltaram a ser **brancos** (o azul ficou só onde indica seleção/estado: controles das Configurações e ícone ativo da barra lateral).
- ✅ **Tipografia sem caixa alta:** `K.Cap` deixou de aplicar `ToUpperInvariant` + haircut de tracking e virou rótulo de 11 px em caixa normal. Isso muda todos os cabeçalhos de cartão de uma vez (efeito "developer" → "app de sistema"). `FK.Header`, Inbox e Configurações seguiram o mesmo padrão.
- ✅ **Contraste:** `K.Faint` subiu de `#6E6E73` (~3,8:1) para `#8E8E93`; `K.Dim` para `#B4B4BA`. Atenção: sobre **Liquid Glass claro** textos em `Faint/Muted` somem — rótulos de cabeçalho continuam em `Muted`.
- ✅ **Cartões:** `FK.Card`/`K.CardBox` com raio/padding padronizados (14/16/18/20 + 16,14) e borda hairline translúcida.
- ✅ **Configurações estilo macOS:** seções sem bolinha e sem caixa alta, linhas com 44 px de altura e divisor interno, chips de escolha com `K.Knob` em vez de branco puro, sidebar com item ativo em cinza `Raised` + ícone azul, fundo `K.Bg`.
- ✅ **Ilha:** grão procedural de 96×96 repetido a 3% (`ImageBrush` tiled) por cima do tint, quebrando o banding do preto. LED de repouso ficou **estático** (sem respiração; só o estado ativo pulsa). Destaque ativo da barra lateral virou tile **opaco** (`Raised`) — antes era branco a 16%, que clareava sobre o vidro e apagava o ícone branco.
- ✅ **Ícones:** emoji do clima substituído por ícones vetoriais de traço (`sun`, `partly`, `cloud`, `fog`, `drizzle`, `rain`, `snow`, `storm`) em `WeatherService.Icon`. Nenhum emoji colorido na interface.
- ✅ **Espaçamento:** padding dos cartões do Início e das páginas com cartão alinhado em 16/14; a grade do Início manteve 148/124 de altura para a 3ª linha continuar aparecendo na rolagem.
- ⚠️ **Backdrop nativo não aplicável:** a janela é `AllowsTransparency=false` com região recortada, então Acrylic/Mica do DWM não compõe. O vidro continua sendo a captura desfocada; o ganho veio do grão + composição.
- 🐞 **Borda sobrando ao trocar Clássico → Flutuante:** com a ilha parada, `SetState` sai cedo (mesmo estado) e nenhum quadro rodava depois de `ApplySettings`, então o recorte e a `_outline` ficavam com a silhueta do notch desenhada em volta da pílula. `ApplySettings` agora reaplica a geometria (`Frame()`) na hora.
- 🐞 **"Cancelar" espremido no Temporizador:** o botão dividia a linha com "Pausar" em colunas proporcionais e cortava o texto. Virou um alvo redondo de 32 px com ✕ (a coluna anima em pixels, não em estrelas), e a pílula principal ficou com a largura restante.
- ✅ Verificado com `--shot` (home, focus, media, system, settings, collapsed) + `dotnet build` 0 erros. Não há teste automatizado de pixel: mudanças de cor/raio precisam de uma olhada rodando.

## Etapa 23 — Custo em repouso (v3.1 de desempenho)
- ❌ **Teto de quadros (desfeito):** a tentativa de acumular o vsync em passos de 13,5 ms foi revertida — nos monitores de 120/144 Hz ela dava um passo a cada dois quadros e a animação passou a parecer travada. `MotionHost.OnRender` voltou a dar exatamente um passo por quadro entregue pelo vsync, com o `dt` real.
- ✅ **Captura do vidro pela metade:** `CaptureBackdrop` copia a tela e reduz para 50% antes de virar `_backdrop` (metade da RAM do bitmap residente, indistinguível atrás do desfoque e da opacidade).
- ✅ **Um tique por segundo:** `IslandWindow` trocou `_clockT` (1 s), `_statsT` (1 s) e `_fsT` (2 s) por um único `_tickT` → `OnSlowTick()`: relógio recolhido, medidor de quadro e checagem de tela cheia (a cada 2 tiques). O tique para junto no sono/sessão bloqueada.
- ✅ **Microfone sob demanda:** `AudioService` só liga o `DispatcherTimer` de 4 s quando `MonitorMicrophone` está ligado (e religa/desliga em `Settings.Changed`), em vez de acordar 15×/min para sair cedo.
- ✅ **Fixadas da área de transferência:** o PNG fixado é decodificado em 1024 px para a prévia (o arquivo em disco continua no tamanho original) — antes cada item carregava o bitmap inteiro na inicialização.
- ⚠️ **Não medido:** as mudanças são de custo estrutural (quadros, wakes, bitmaps). Use `Ctrl+Shift+M` antes/depois para comparar p50/p95; nenhuma captura de CPU/RAM foi feita nesta etapa. *(Medido na Etapa 24: ver docs/PERF.md.)*

## Etapa 24 — v3.1 fechada: versão, medição, CI, agenda, teclado, paleta, CLI e dados (v3.1.0)
- ✅ **Versão:** `.csproj` passou de 2.9.0 para **3.1.0** — o Velopack empacota essa versão, e o Diagnóstico/Sobre mostram o valor real. Sem isso, quem já tinha 2.9.0 nunca receberia a atualização.
- ✅ **Baseline medido e guarda de regressão:** `--bench N [--expanded]` sobe o app completo e imprime CPU do processo, RAM privada e p95 de quadro (também em `bench.txt` e no cartão Diagnóstico). Medido em 26/11/2026: **recolhido 0,5% CPU / 96 MB / p95 7,5 ms** · **expandido 2,2% / 107 MB / 7,4 ms**. Limites de regressão em **docs/PERF.md** (+0,5 p.p. de CPU, +10 MB, +1,5 ms de p95).
- ✅ **CI no Windows:** `.github/workflows/windows.yml` roda `dotnet build` e `dotnet run --project Tests` em `windows-latest` a cada push/PR. Os testes saíram de 26 para **46** casos (agenda, manifest de backup, rotação de log, durações da CLI).
- ✅ **Agenda com RRULE e TZID:** DAILY/WEEKLY/MONTHLY/YEARLY com INTERVAL, COUNT, UNTIL e BYDAY; `EXDATE` remove ocorrências; `RECURRENCE-ID` substitui a ocorrência remarcada (com a duração herdada do mestre); `TZID` converte da zona do calendário para a local. Expansão em janela de 90 dias com pulo direto para perto de "agora" (um diário de 2015 não custa milhares de iterações).
- ✅ **Teclado e acessibilidade (fatia da barra):** `Tab`/`Shift+Tab` e ↑/↓ trocam de página na barra lateral, com anel de foco visível; `Enter`/`Espaço` ativam o botão focado; `AutomationProperties.Name` em todos os botões só de ícone (a barra, a engrenagem e os controles criados por `K.IconBtn`).
- ✅ **Paleta de comandos (Ctrl+K):** busca sobre páginas e ações (Pomodoro, timer de 25 min, Não perturbar, mudo/volume, trocar saída de áudio, colar o último fixado, editar cartões, atualizar, configurações, recolher). ↑/↓/Enter/Esc. O atalho só é capturado com a ilha aberta (registrar Ctrl+K global roubaria o atalho de editores).
- ✅ **API local / CLI:** `--timer 25m`, `--dnd on|off|toggle`, `--volume 40|+5|-5`, `--mute`, `--page media` e `--media play|pause|next|prev|toggle`, pelo pipe nomeado já existente. Relativo de volume é resolvido na instância principal.
- ✅ **Proteção dos dados:** backup agora tem **manifest** (esquema, versão, data, arquivos) e **recusa** um backup de esquema mais novo em vez de importar pela metade; **backup automático diário** em `backups\` mantendo os 7 últimos; fixados da área de transferência (índice e imagens) gravados com **DPAPI CurrentUser** (`clipboard.bin`, PNG cifrado) com migração do formato em claro.
- ✅ **Log com rotação:** ~1 MB, mantendo `log.txt` + `log.1.txt` + `log.2.txt`; o tamanho é rastreado em memória em vez de reler o arquivo a cada evento.
- ✅ **Modo economia automático:** em bateria abaixo de 20% ou com a economia do Windows, o tique passa de 1 s para 4 s, espectro/HUD param e clima/calendário são suspensos até voltar à tomada. Nenhuma animação muda.
- ✅ **Decisão de distribuição documentada:** **docs/DISTRIBUICAO.md** recomenda manter o Velopack agora e migrar para MSIX de uma vez se o Inbox do Windows virar prioridade (não manter os dois).
- ⏳ **Fora desta rodada:** i18n (extração para `.resx`), acessibilidade das páginas internas e MSIX.
- ⚠️ **Verificado:** `dotnet build` 0 erros, 46/46 testes, `--bench` recolhido e expandido. A paleta, o foco por teclado e o anel de foco **não foram inspecionados visualmente** nesta rodada.

## Etapa 25 — Correção: área morta de cliques em volta da ilha (v3.1.1)
- ✅ **Causa:** a janela da ilha (880×444 px, sempre no topo) não era mais recortada por `SetWindowRgn` desde a reescrita do motor de animação; o click-through dependia de `HTTRANSPARENT`, que só repassa cliques para janelas da mesma thread. Para outros apps, toda a área vazia da janela engolia os cliques.
- ✅ **Correção:** `UpdateRegion()` voltou (ilha + `ShadowPad` no Flutuante), chamada a cada quadro e no `Place()`; `SuppressFrame()` é reaplicado a cada nova região para não voltar o contorno de 1 px.
- ⚠️ **Verificado:** `WindowFromPoint` nos cantos e no centro com a ilha recolhida e expandida; prints sem contorno. Modo Clássico e multi-monitor não testados.

## Etapa 26 — Relógio na pílula, Manrope e texto nítido (v3.2.0)
- ✅ **Horário na ilha recolhida:** `HH:mm` centralizado na pílula, na tipografia do app (Manrope SemiBold, algarismos tabulares) e não na fonte padrão do Windows; atualiza no tique de 1 s e só troca o texto quando o minuto vira. O LED e a faixa ao vivo (mídia, timer, download, compromisso) vão para as bordas e a pílula alarga 60 px para o horário caber. Fica no palco do mini, irmão do LED e da faixa, então nunca herda a opacidade animada de outro elemento.
- ✅ **Fonte do app: Inter → Manrope:** `Fonts/Manrope.ttf` (variável 200–800, OFL: um arquivo cobre Regular, Medium e SemiBold) no lugar dos três arquivos da Inter; `K.Font`, `K.FontMedium` e `K.FontSemi` apontam para ela com o mesmo fallback Segoe UI Variable. `Fonts/**` fica só como Resource (os .ttf não vão soltos para a publicação).
- ✅ **Texto nítido:** fundo da ilha e das Configurações de `#000000` para `#0F0F11` e cartões de `#0E0E10–#19191D` para `#141416–#1A1A1D` (branco puro sobre preto puro "irradia" e realça cada degrau de pixel); texto de `#F5F5F7` para `#F2F2F5`; texto comum em Medium e títulos/números em SemiBold; `TextOptions` ClearType + Hinting Fixed e `FormattingMode` Ideal nas duas janelas (o Display encaixa as letras na grade e deixa a Manrope torta); sombra e largura do mini arredondadas para pixel inteiro.
- ✅ **Convenção de commits documentada:** `docs/CONVENCAO-DE-COMMITS.md`, montada a partir do histórico real (tipos, escopos, formato, anti-padrões, checklist).
- ⚠️ **Verificado:** `dotnet build` 0 erros, 46/46 testes. Prints em `shots/relogio/` e `shots/nitidez/`. O modo Clássico, multi-monitor e DPI diferente de 100% **não foram inspecionados** nesta rodada.

## Etapa 27 — Cliques na silhueta e recolhimento confiável (v3.2.1)
- ✅ **Cliques ao redor da ilha:** a região que recorta a janela seguia a caixa cheia (pílula + 24 px do halo da sombra), então essa faixa invisível engolia cliques em abas e botões dos apps de baixo. A região agora é a **silhueta exata** (`HitRegion`, em `Core/Motion.cs`: degraus de 1 px nos cantos redondos, ombros côncavos no Clássico) e o halo foi para uma **janela própria click-through** (`WS_EX_TRANSPARENT`), fora da região da ilha.
- ✅ **Recolher ao tirar o mouse:** o recolhimento dependia de `MouseLeave`/`IsMouseOver`, que a região recortada deixa de entregar (o ponteiro segue dentro do retângulo da janela). Agora um vigia de 200 ms lê o cursor de verdade (`GetCursorPos`) e compara com a mesma silhueta; `KeepOpen` só considera campo de texto **desta** janela, porque com `WS_EX_NOACTIVATE` o botão clicado mantém o foco de teclado para sempre — era o que prendia a ilha aberta depois de abrir por clique.
- ✅ **Foco do editor:** clicar fora do campo de texto solta o foco de verdade (o caret para e as setas voltam para a ilha).
- ⚠️ **Verificado:** `dotnet build` 0 erros, 56/56 testes (10 novos da região de cliques). O recolhimento com mouse real **não foi confirmado nesta versão**; Clássico e DPI diferente de 100% também não foram inspecionados.

## Etapa 28 — Borda da ilha lisa nos dois modos e em DPI ≠ 100% (v3.2.2)
- ✅ **Causa:** o serrilhado não vinha do desenho e sim do `SetWindowRgn`, que recorta em pixels inteiros e cortava o degradê antialiasado da borda; a região ganhou folga (`HitRegion.Grow`) para devolver esses pixels (invisíveis, transparentes na forma).
- ✅ **Folga de 2 px, não 1:** medido renderizando a silhueta como o app desenha (clip arredondado e notch) e comparando pixel a pixel o alfa desenhado com o que a região deixa passar, em 100 casos. Com **1 px** sobravam pixels cortados em DPI ≠ 100% (até **21 px, alfa 219** no Clássico 320×36 a 200%), porque `left*dpi` cai no meio do pixel e a origem da região é arredondada; com **2 px** o corte é **zero** em todos os casos (100/125/150/175/200%, deslocamentos fracionários de 0 a 0,75 px, Flutuante 420×44 e 760×300, Clássico 420×44 e 320×36).
- ✅ **Clássico no topo da tela:** a folga faz a região começar em `y = -2`; testado numa janela real que o `SetWindowRgn` aceita a região negativa e o sistema mantém a coordenada — nada a recortar.
- ✅ **Cobertura virou teste:** o experimento de alfa agora roda em `Tests/Program.cs` (`Silhouette`), na mesma suíte dos outros: 4 DPI (100/125/150/200%) × Flutuante/Clássico × recolhido (150×36 r18) e expandido (760×356 r22), alinhado ao pixel e meio-pixel fora, comparando o que o WPF desenha com a região que `HitRegion.Island` gera. Com a folga em 1 px os 8 casos de DPI/modo falham (até alfa 223 cortado); com 2 px passam. Para não repetir a região, `BuildHitRgn` e o `Frame` passaram a usar os mesmos raios de `HitRegion` (`Radius`, `Ear`, `NotchBottom`) que o teste desenha.
- ⚠️ **Verificado:** `dotnet build` 0 erros, **74/74** testes (2 da folga e 16 da silhueta). **Não inspecionado na tela** nesta rodada: a suavidade foi conferida por medição de alfa, não a olho; mouse real nos dois modos e em DPI ≠ 100% fica com quem usar.


## Etapa 29 — Supervisão de serviços, molas em forma fechada e posição recuperável (v3.3.0)
- ✅ **Supervisor de serviços** (`Core/Health.cs`): cada serviço registra o último sucesso e o último erro, declara como sabe que quebrou e, se souber, como reiniciar. Um passo por minuto, espera dobrando (1, 2, 4… até 15 min) e desiste depois de 6 tentativas. Mídia (SMTC), Bluetooth e notificações do Windows entram no vigia; o Diagnóstico e as Configurações mostram o estado de cada um.
- ✅ **Molas em forma fechada** (`Spring.Solve`): a mola amortecida é resolvida pela solução analítica nos três regimes (sub-amortecida, crítica e super-amortecida) em vez de Euler com sub-passos de 4 ms. O resultado não depende da taxa de quadros: 1 quadro de 32 ms cai no mesmo ponto que 2 de 16 ms, e a sobra de um atraso já vira movimento no mesmo quadro. `PropTrack` e `ColorSpringTrack` usam a mesma solução.
- ✅ **Posição recuperável:** coordenada livre que não existe mais (monitor desconectado, ponto fora de todas as telas) volta para o topo ao carregar; **Ctrl+Alt+Home** (fixo) e o item "Centralizar a ilha no topo" na bandeja trazem a ilha de volta mesmo com o ícone da bandeja oculto.
- ✅ **Arrasto entre monitores sem piscar:** o `Place()` disparado pela troca de DPI puxava a janela de volta a cada atravessia; a flag `_moving` deixa o mouse mandar durante o `DragMove()` (região e halo continuam atualizando).
- ✅ **Encaixe no monitor certo:** na âncora livre o monitor vem de `Screen.FromPoint` (o salvo podia ser o anterior) e o encaixe mede o retângulo da ilha, não o da janela; a notificação de DPI é adiada para depois do drop, e o notch cola no topo quando a fresta é de até 12 DIPs (só no Clássico).
- ✅ **Matriz de DPI no harness:** `--shot pasta --dpi 150` (um caso) e `--shot pasta --matrix` (100/125/150/200% × Clássico/Flutuante = 8 PNGs + `dpi-report.txt`).
- ✅ **Boas-vindas:** cartão no Início com os quatro atalhos que ninguém descobre sozinho; some para sempre no "Entendi" (`Settings.WelcomeDone`).
- ✅ **Correções desta rodada:** brilho serializa a varredura de monitores (duas ao mesmo tempo mexiam nos mesmos handles de DDC/CI); o mixer libera as sessões COM a cada varredura e lê o medidor a 10 Hz; o SMTC não empilha handlers no reinício e descarta refresh atrasado; backup leva e restaura as imagens fixadas (`clips/*.png`); "apagar dados" apaga o cofre DPAPI e os PNGs (antes montava `clipboard.bin.json` e não apagava nada); o pipe nomeado tem 4 atendentes e reenvia uma vez; `--timer 90s` vale 1:30; "Atualizar agora" aplica o pacote antes do processo encerrar; a janela desassina os eventos de vida longa no `OnClosed`.
- ⚠️ **Verificado:** `dotnet build` 0 erros e 0 avisos, **125/125** testes. A matriz de DPI **não foi executada** (abriria 8 janelas no desktop); a suavidade das molas novas foi conferida por testes numéricos, não a olho.

## Etapa 30 — Matriz de DPI sem abrir janela (CI)
- ✅ **Harness offscreen:** `--shot pasta --matrix` agora usa `IslandWindow.RenderOnly`: a janela é criada fora da tela (`Left/Top = -20000`), sem `Place()`, sem atalhos globais, sem a janela do halo e sem captura de tela. Antes a matriz abria 8 janelas no desktop e, por isso, era a verificação que sempre terminava em "não foi executada" — desde a Etapa 29.
- ✅ **Caso vazio reprova:** cada PNG é relido (`Shot.Inspect`: tamanho em pixels + fração de pixels com alfa) e comparado com o esperado; tinta abaixo de 5% ou tamanho diferente conta como falha, e o processo sai com código 1. O `Main` gerado pelo WPF é `void`, então `Shutdown()` sempre saía com 0 e a matriz não podia ser gate.
- ✅ **CI:** `.github/workflows/windows.yml` roda a matriz em Release (`dotnet run --no-build`) depois dos testes e sobe `shots/dpi-matrix` como artefato, para dar para olhar os PNGs quando algo falhar.
- ✅ **Documentação:** `docs/DESENVOLVIMENTO.md` descreve a matriz e a limitação — sem captura de tela, o vidro sai sem o fundo (geometria, silhueta e contraste continuam válidos).
- ✅ **Verificado localmente:** build 0 erros, **129/129** testes (4 novos do `Shot.Inspect`), matriz offscreen com 8 PNGs (tinta 67–69%, coerente com a área da ilha), caminho negativo sai com 1 e o `--shot` de um caso (com janela) continua idêntico.
- ✅ **Confirmado no runner (push do v3.4.0, run 46287611380):** a sessão do `windows-latest` desenha o WPF — o passo “Matriz de DPI (offscreen)” passou e o artefato `dpi-matrix` subiu com 1,2 MB. A verificação que sempre terminava em “não foi executada” agora roda em todo push.

## Etapa 31 — Modo livre dentro dos limites da tela
- ✅ **Aviso de "não cabe":** com "Ajustar largura e altura separadamente" ligado, a nota da seção Dimensões acusa quando a largura/altura digitada passa da área de trabalho do monitor ativo — ex.: "Não cabe na tela de 1366×768 a 150%: expandida cabe até 910 de largura e 512 de altura." A conta converte a área (pixels físicos) para DIPs pelo DPI do monitor; sem isso o aviso mentia em 125/150/200%.
- ✅ **Ajuste ao trocar de monitor:** escolher outro monitor em Configurações → Posicionamento ou soltar a ilha em outro monitor (arrasto) reduz o tamanho livre ao que cabe, nunca abaixo dos mínimos do modo livre (460×240 expandida, 140×28 recolhida). Os campos e o aviso se atualizam na hora (`SizePair` passou a devolver o refresh dos campos).
- ✅ **Proporcional intocado:** `Placement.FitManualSizes` sai cedo quando `ManualSize` está desligado — as porcentagens 86–118% continuam sendo a garantia de encaixe do modo proporcional.
- ✅ **Testes:** 11 casos novos em `Tests` (conversão por DPI, mínimo do modo livre, área desconhecida, DPI inválido, proporcional sem efeito, recolhida junto, sem excesso devolve false).
- ⚠️ **Verificado:** build 0 erros e **140/140** testes; a aba Aparência renderizada por `--shot --settings` (o modo proporcional aparece, os campos livres estão abaixo da dobra e o `ManualSize` do usuário está desligado, então o aviso em si **não foi visto na tela**).

## Etapa 32 — Silhueta e desempenho nos tamanhos do modo livre
- ✅ **Silhueta nos extremos:** o teste `Silhouette` agora desenha 6 tamanhos (recolhida 140×28 / 150×36 / 360×56, expandida 460×240 / 760×356 / 900×520) × 4 DPIs × Flutuante/Clássico — 96 comparações de alfa contra a região real, em vez de 32.
- ✅ **Raios reais:** o teste passou a usar o mesmo raio de `IslandWindow.Target` (expandido 36 no Flutuante e 28 no Clássico; recolhida h/2 ou 55% até 20). Antes usava 22/18 fixos — media uma silhueta que o app não desenha.
- ✅ **`--bench --size`:** `--size min|max|820x400` mede no tamanho pedido sem gravar no `settings.json`, e a linha do bench mostra o tamanho usado.
- ✅ **Régua medida (8 s):** 460×240 → 113 MB · 760×356 → 120 MB (Debug) / 122 MB (Release) · 900×520 → 141 MB / 146 MB. *(Números substituídos pela Etapa 33, medida com 10 s.)* O máximo custa ~+24 MB sobre o padrão, então a guarda de +10 MB passa a valer **por tamanho** — registrado em `docs/PERF.md`, junto do aviso de que o baseline de 107 MB desta máquina já aparece como 122 MB e precisa ser remedido.
- ⚠️ **Verificado:** build 0 erros, **140/140** testes (suíte em ~4,5 s), bench nos três tamanhos em Debug e no padrão/máximo em Release. CPU e p95 **não** foram comparados com o baseline: com o laço pausando em repouso, 8 s amostram ~100 quadros (a animação de abrir), não o estado estável.

## Etapa 33 — Revisão da Etapa 32 e baseline remedido
- ✅ **Regra de raio sem duplicata:** `HitRegion.ExpandedRadius(floating)` e `HitRegion.CollapsedRadius(floating, h)` são a fonte única — `IslandWindow.Target` usa para desenhar e o teste de silhueta usa os mesmos valores, em vez de repetir 36/28.
- ✅ **Faixa do modo livre num só lugar:** `Placement.ManualMax*` juntou-se aos `ManualMin*`; os campos das Configurações, o clamp do modo proporcional e o `--size` do bench leem daí (antes 460/900/240/520 apareciam em três arquivos).
- ✅ **`--bench --size` mais simples:** não liga mais `ManualSize` — o piso de 86% do `Settings.Load()` já rodou antes; só ajusta os dois números em memória.
- ✅ **Baseline remedido (Release, 10 s nos quatro estados):** recolhido 99 MB / 12,2 ms / ~1260 quadros · expandido 123 MB · 460×240 112 MB · 900×520 141 MB. O p95 do expandido **não** serve de gate (o laço pausa em repouso e a janela de 10 s pega ~100 quadros da animação); o do recolhido é estável. A tabela de 26/11 foi substituída em `docs/PERF.md`, com o motivo (outra condição de tela, ~144 Hz contra ~126).
- ⚠️ **Verificado:** build 0 erros, **140/140** testes; medições com repetições só no recolhido (3) e no expandido padrão (2), para medir a variação.

## Etapa 34 — `--bench` descarta a abertura
- ✅ **Repouso medido de verdade:** o `--bench` espera a ilha assentar — piso de 1,5 s e, na expandida, o laço parar de pedir quadros (teto de 3 s) —, zera `MotionStats` e reinicia a base de CPU antes de contar o intervalo. Antes, o p95 do expandido era o pior da abertura: 10 s rendiam ~100 quadros de 30+ ms e o número não comparava nada entre versões. O piso fixo se mostrou curto: em uma das execuções a cascata ainda estava viva aos 1,5 s, e foi isso que motivou a espera adaptativa.
- ✅ **A abertura virou métrica própria:** o p95 dos primeiros quadros é capturado antes do reset e aparece como “abertura p95 X ms/N quadros” na linha do bench — medir animação e medir repouso são perguntas diferentes.
- ✅ **Sem amostra, “n/d”:** com 0 quadros no intervalo a linha diz “nenhum quadro em repouso (p95 n/d)” em vez de imprimir p95 0,0, que parecia ótimo.
- ✅ **O que a medição revelou:** com nada tocando, o expandido em repouso **não desenha nenhum quadro** (o laço pausa), então o p95 dele não pode ser gate — o gate passou a ser 0 quadros + CPU ~0 + RAM. No recolhido o laço roda contínuo (~1280 quadros) e o p95 é 12,6 ms. Com widget ao vivo (mídia tocando) o laço continua: uma execução no máximo mediu 701 quadros e p95 25,8 ms — por isso a linha mostra a contagem.
- ✅ **Baseline e guarda atualizados em `docs/PERF.md`:** recolhido 0,0–2,9% / 97–99 MB / 12,6 ms · expandido 118–120 MB / 0 quadros / abertura 36 ms (32–39) · mínimo 110–111 MB / 30 ms · máximo 136–138 MB / 32–41 ms. A guarda ganhou regra para a abertura (**+10 ms** na mediana de 3 execuções, porque a variação entre execuções é ~10 ms) e para “0 quadros em repouso”.
- ✅ **Revisão do formato:** uma única montagem de linha (`repouso:` / `abertura:` como campos), sem duplicar o cabeçalho nos dois ramos nem formatar CPU/RAM em dois lugares; plural de quadro longo corrigido (“1 longo”).
- ✅ **Medição inválida se denuncia:** com a tela dormindo o vsync para e todo p95 vira 250 ms (o teto do clamp de `dt`); no recolhido o sintoma é zero quadro. Nesses casos a linha ganha `AVISO: vsync interrompido … medição inválida` em vez de entregar um número que parece ótimo — foi exatamente o que aconteceu nas últimas rodadas desta sessão.
- ⚠️ **Verificado:** build 0 erros, **140/140** testes; dez execuções de bench em Release, espaçadas de 3 s (três no recolhido, três no expandido padrão, duas no mínimo, duas no máximo).

## Etapa 35 — Caminho de volta (rollback) e teste da atualização
- ✅ **Aceita versão menor:** o `UpdateManager` passou a usar `UpdateOptions { AllowVersionDowngrade = true }`. Um release ruim pode ser retirado publicando a versão boa como a mais recente, e quem já atualizou aceita voltar; antes o app respondia "você está na versão mais recente" e ninguém saía da versão quebrada.
- ✅ **Sabe de onde veio:** `LastRunVersion` e `PreviousVersion` no `settings.json`, gravados na abertura. É o que dá ao botão um destino que existe de verdade e permite dizer de qual versão se está voltando.
- ✅ **"Voltar para a versão X"** (Configurações → Atualizações): baixa o pacote cheio daquela versão direto do Release (`<packId>-3.3.0-full.nupkg`, 72 MB), confere id e versão antes de mover o arquivo, apaga o pacote mais novo que estivesse baixado (senão o `SetAutoApplyOnStartup` desfaria a volta na abertura seguinte), fixa a versão de origem e aplica no fechamento pelo mesmo `ApplyAndRestart` da atualização normal.
- ✅ **A volta não é desfeita:** `UpdateHoldVersion` esconde a versão de onde se voltou; uma versão mais nova passa sozinha e limpa a pausa. "Retomar atualizações" libera na mão.
- ✅ **Regras puras em `Core/Updates.cs`:** leitura de versão, destino da volta, pausa e endereço do pacote — 16 casos novos em `Tests`, sem depender de instalação Velopack.
- ✅ **Documentação:** `docs/VELOPACK.md` ganhou o roteiro do teste de atualização (verificação, aplicação, delta, dados intactos, sem laço) e os dois caminhos de rollback (um usuário × release inteiro).
- ⚠️ **Não testado ponta a ponta numa instalação real:** esta máquina tem a 3.4.0 instalada e rodando (a do próprio usuário); instalar a 3.3.0 por cima a rebaixaria. O teste honesto é numa máquina/conta limpa, seguindo o roteiro novo. Verificado aqui: build 0 erros, **156/156** testes e o endereço do pacote 3.3.0 respondendo 200 no Release.

## Etapa 36 — O recolhido para de desenhar parado (e a régua mede trabalho)
- ✅ **Causa medida:** o `--bench` passou a listar os consumidores de quadro e mostrou `WaveTrack×4, EqBars` no recolhido ocioso. As quatro eram o LED **ativo** respirando com opacidade 0: `SetLed` ligava a respiração sempre que havia atividade (mídia tocando), mesmo com a faixa ao vivo ocupando o lugar do LED e ele invisível. Um laço infinito animando o que ninguém vê mantinha a ilha desenhando a taxa do monitor.
- ✅ **Correção:** a respiração só começa com o LED **à mostra** (`_live == Live.None`) e é encerrada quando ele some; o `RefreshMini` passou a decidir a faixa ao vivo antes do LED. O espectro também só roda com som saindo — pausado ele redesenhava barras paradas a 30 fps para sempre.
- ✅ **Resultado (Release, 10 s):** recolhido ocioso **24 quadros e 0 consumidores** (era ~1280), CPU **0,0%**, 99 MB; expandido e mínimo continuam com 0 quadros. Com mídia tocando sobra só o espectro: 383 quadros, CPU 2,8%, 94 MB.
- ✅ **A régua separa custo de cadência:** `MotionStats` ganhou o **trabalho p95** por quadro (tempo dentro do passo de animação, medido em `MotionHost.OnRender`) e a linha lista os consumidores ativos. O p95 de intervalo depende do monitor (60/120/144 Hz); o trabalho é o número que uma mudança de código muda — 0,56 ms no recolhido ocioso, 0,01 ms com o espectro rodando.
- ✅ **`--bench` espera assentar nos dois estados:** o recolhido deixou de animar em repouso, então a espera adaptativa (piso 1,5 s, teto 3 s) vale também para ele; antes era fixa com o comentário de que "o relógio anima para sempre".
- ✅ **`Ctrl+Shift+M`** mostra o trabalho por quadro e os consumidores junto de p50/p95.
- ✅ **`docs/PERF.md`** atualizado: baseline de 30/11 com as duas condições do recolhido (nada tocando × mídia tocando), abertura 16,7 ms no padrão e 16,3 ms no mínimo, e guarda nova (trabalho p95 ≤ 2 ms e 0 consumidores no repouso).
- ⚠️ **Não verificado a olho:** que o LED ocioso ficou imóvel e o verde só respira quando aparece. O comportamento foi provado pela contagem de consumidores e de quadros, não por inspeção visual.

## Etapa 37 — Abertura protegida e superfície local endurecida
- ✅ **Modo seguro de abertura** (`Core/BootGuard.cs`): a instância principal grava uma marca antes de ler os ajustes e a apaga quando chega viva aos 15 s ou fecha normalmente. Duas aberturas seguidas que não chegam vivas aos 15 s (trava na abertura, exceção fora do dispatcher, encerramento à força) fazem a próxima abrir com **ajustes padrão**, preservando o arquivo antigo como `settings.bad.json` e avisando na ilha. Antes, um valor ruim em `settings.json` podia trancar o app fora das Configurações para sempre. `--safe-mode` força o caminho.
- ✅ **A marca é da instância principal:** a segunda instância (`--notify`, `--agent`) e os modos `--bench`/`--shot` não registram nem limpam tentativa — senão um `--notify` apagaria a marca de uma abertura que falhou.
- ✅ **Pipe só do usuário atual:** o servidor de IPC passou a usar `PipeOptions.CurrentUserOnly` em vez de depender da DACL padrão do token, que varia com a política da máquina. Antes, quem conectasse ao pipe podia trocar volume, abrir páginas e forjar notificações.
- ✅ **Rollback conferido contra o Release:** o pacote baixado para voltar de versão agora é comparado com o **feed daquele Release** (tamanho + SHA256, ou SHA1 em feed antigo) antes de ser aplicado. Antes a integridade dependia só do TLS do download — um proxy com CA própria reescreveria o arquivo.
- ✅ **`docs/SEGURANCA.md`:** superfície local, dados em disco, atualização, rede e as pendências (a maior delas é o instalador não assinado).
- ✅ **Testes:** 12 casos novos (feed do Release, escolha do pacote cheio, checksum, e a máquina de estados do `BootGuard`, incluindo marca ilegível) — **168/168**.
- ⚠️ **Não exercitado em execução:** o modo seguro não foi disparado de propósito (exigiria matar o app duas vezes na sua instalação) e o `CurrentUserOnly` não foi testado com outro usuário do Windows. Ambos compilam e a lógica do `BootGuard` tem teste; o que falta é a prova em runtime.

## Etapa 38 — O erro deixa de ser silencioso e o relatório chega ao autor
- ✅ **Aviso de erro recorrente:** `Diagnostics` expõe `Recurring` e dispara quando a **mesma assinatura** chega a 3 casos na sessão (um aviso por problema, `Clear()` rearma). O app assina e mostra uma notificação na ilha: "Algo está falhando em segundo plano — Configurações → Diagnóstico → Copiar relatório", com teto de 3 avisos por sessão para uma tempestade de erros não virar tempestade de banners. Um caso isolado (dispositivo removido, arquivo em uso) continua sem interromper ninguém.
- ✅ **Relatório com destino:** novo botão **Abrir issue com o relatório** monta uma issue já preenchida (`Diagnostics.OpenIssueUrl`, relatório truncado em 5.000 caracteres para caber na URL). Nada é enviado sozinho — o usuário confere no navegador. O destino é a constante `Diagnostics.IssueUrl`, o único ponto a trocar quando o repositório deixar de ser público.
- ✅ **Privacidade do relatório:** `Diagnostics.Sanitize` troca caminhos (`C:\Users\Nome\...`) por `<caminho>`. O prometido no comentário ("sem caminhos do perfil") agora é verdade: stack traces levavam o nome do usuário para um link público.
- ✅ **Testes:** 6 casos novos (aviso só na repetição, não repetir o mesmo aviso, URL limitada e escapada, caminho removido) — **174/174**.
- ⚠️ **Não verificado a olho:** o banner do aviso na ilha e a aba da issue não foram abertos nesta máquina.

## Etapa 39 — "A ilha não aparece" com resposta
- ✅ **Diagnóstico da ilha** (`Core/IslandHealth.cs`, puro e testável): nomeia a causa em vez de deixar o usuário adivinhar — tamanho degenerado, opacidade ~0, fora de todos os monitores, escondida por tela cheia ou janela oculta. Testa o **centro** da ilha (meio para fora ainda aparece) e não acusa nada quando a consulta de monitores falha. Cada veredito diz se dá para consertar sozinho.
- ✅ **Opacidade saiu do diagnóstico:** o desenho limita o vidro a 1% (`Math.Clamp(S.Opacity, 0.01, 1)`) e ela só pesa o tint — nunca apaga a ilha. A primeira versão tratava <2% como defeito e **sobrescrevia 90% em cima da escolha do usuário** a cada abertura; revisão com olhos frescos pegou. A causa e o conserto foram removidos, não só ajustados.
- ✅ **Correção na abertura:** depois do primeiro layout (`DispatcherPriority.Loaded`), o app registra `abertura: ilha em (x,y) ... · visível` no log e, se a causa for consertável, conserta e avisa na ilha. Escondida por tela cheia não é "consertada": é estado do momento, não defeito.
- ✅ **`IslandWindow.Fix(veredito)`:** mexe só no que o veredito aponta e só há duas coisas para consertar — tamanho degenerado (restaura as dimensões padrão) ou posição fora da tela (volta a âncora ao monitor principal). Nenhum ajuste de aparência é tocado e quem já está no lugar certo não perde a âncora livre. Um `Settings.Apply(Layout)` só. O `Recenter` (bandeja, Ctrl+Alt+Home) segue sendo o resgate genérico.
- ✅ **Retângulo físico, não DIP:** `Health()` usa `GetWindowRect` e o DPI do monitor da janela. Multiplicar `Left/Top` (DIP) pelo DPI erra quando a janela está entre monitores e transformaria escala diferente (150%) em "fora da tela" com conserto indevido.
- ⚠️ **Limite conhecido:** se o app for aberto com um jogo em tela cheia já em primeiro plano, o veredito é "escondida por tela cheia" e nada é feito — correto, mas no log fica parecendo ausência de problema até a tela cheia sair.
- ✅ **Configurações → Diagnóstico → "A ilha não aparece?":** veredito, posição/monitor/âncora em uma linha (`Describe()`) e o botão **Trazer a ilha para cá**. O relatório copiável passou a levar a linha da ilha e o veredito — o chamado de suporte chega com o estado, não com "não aparece".
- ✅ **Testes:** 7 casos novos (tamanho zero, fora da tela, meio para fora, tela cheia, janela oculta, lista de monitores vazia, caso normal) — **181/181**.
- ⚠️ **Não verificado em execução:** o aviso de abertura só dispara com um `settings.json` degenerado de propósito; o botão do Diagnóstico não foi clicado nesta máquina.

## Etapa 40 — Aba Diagnóstico padronizada e balão que não gruda
- ✅ **Layout da aba:** as ações das três seções (saúde, ilha, dados) passaram a ficar em linha, quebrando quando não cabem (`BtnRow` + `BtnIn`, mesmo visual do `Btn`), em vez de cinco botões empilhados ocupando o cartão inteiro. Cada cartão tem o **seu** status (`StatusText`): antes uma única linha no fim da primeira seção respondia por backup e por "trazer a ilha", então a mensagem aparecia longe do botão que a gerou.
- ✅ **Balão eterno corrigido:** o tique de recolher o banner era **único** e desistia quando o cursor estava sobre a ilha (`if (_st == St.Banner && !CursorOnIsland())`). Com o ponteiro no topo da tela — exatamente onde a pílula fica e onde estão as abas do navegador durante um download — o balão nascia embaixo do mouse e ficava até o clique. Agora o tique tenta de novo a cada 700 ms e tem teto de `BannerSeconds × 3` (12 s no padrão), então nenhum banner pode viver para sempre, com ou sem o cursor em cima.
- ✅ **Verificado:** build 0 erros, **181/181** testes, e o app sobe limpo no `--bench 3` (a mudança está no construtor da ilha, então a abertura exercita o caminho).
- ⚠️ **Não verificado a olho:** a aba nova e o balão recolhendo — a instância rodando nesta máquina é a 3.4.0 instalada, então a tela do build novo não pôde ser aberta aqui.

## Etapa 41 — Diagnóstico em linhas e caminho para sons reais
- ✅ **Diagnóstico no padrão das Configurações:** a saúde virou linhas "rótulo → valor" com separador de 1 px (sessão, desempenho, cada serviço com o estado colorido, erros como `assinatura → 3×`, último erro), em vez de frases soltas. A seção da ilha usa as mesmas linhas (`Estado`, `Posição`) e cada cartão tem o seu status, no rodapé, logo abaixo dos botões.
- ✅ **Caminho dos sons reais:** `Sounds/<id>.mp3` (ou `.wav`) é tocado no lugar do som sintetizado — o `FileLayer` já existia, faltava o arquivo, a embalagem e a documentação. `Sounds/README.md` explica nomes, licença e o que evitar (loop com evento único, nível fora dos outros); o `.csproj` copia `Sounds\*.mp3/*.wav` para a pasta do app.
- ✅ **`tools/fetch-sons.py`:** baixa CC0 da Freesound por id, ordenado por avaliação, e escreve `Sounds/ATTRIBUTION.md`. **Exige `FREESOUND_TOKEN`** — a chave é do dono do app e não entra no projeto nem no binário.
- ⚠️ **Por que nenhum áudio entrou ainda:** sem chave da Freesound não há como baixar de lá. A alternativa sem chave (Wikimedia Commons) foi testada e recusada: a busca devolve conteúdo fora do tema (um discurso de 1939 casou com "stream") e arquivos de 30 min. Entregar som que não pôde ser ouvido, num app pago, é pior do que não trocar — nada foi baixado.
- ✅ **Verificado:** build 0 erros, **181/181** testes.
- ⚠️ **Não verificado a olho:** a aba reorganizada.

## Etapa 42 — Sons reais na Ambientação (Freesound, CC0)
- ✅ **Oito gravações reais** em `Sounds/<id>.mp3` (9 MB no total): chuva na janela, floresta brasileira, cafeteria, escritório, lo-fi a 70 bpm, fogueira, queda d'água e ondas. Títulos, autores e duração em `Sounds/ATTRIBUTION.md`; só **CC0** (uso comercial, sem atribuição obrigatória), conferido pelo script antes de baixar. O `FileLayer` já tocava arquivo no lugar do sintetizado — o que faltava era o áudio, o empacotamento e o nível certo.
- ✅ **Nível medido, não estimado** (`Services/AmbienceEngine.cs`): as gravações variavam de -21 a -42 dBFS RMS e o `Norm` era **um único** dicionário, calibrado para o sintetizador. Agora são duas tabelas medidas com NAudio (RMS e pico em mono, como o mixer vê): `FileGain` para os arquivos e `SynthGain` para o fallback, as duas levando cada camada a ~-32 dBFS na saída do mixer. O sintetizador estava de **-67 dBFS (chuva, praticamente inaudível) a -27 dBFS** (lo-fi) — parte da queixa "os sons são ruins" era desequilíbrio, não só timbre.
- ✅ **Escolha por medição, não por título:** um candidato de floresta tinha dois estouros nas pontas e ~-49 dB no miolo (30 s de quase silêncio) e foi trocado antes de entrar. A busca passou a filtrar `license:"Creative Commons 0" duration:[15 TO 100]` na própria API — a consulta longa anterior era E lógico e devolvia **zero** resultados para chuva e cafeteria.
- ✅ **`tools/fetch-sons.py`:** `--check` (valida a chave com uma busca mínima), `--detail` (descrição dos candidatos), `--pick rain=869851` (fixa o arquivo por som), `--out` (pasta de destino) e a chave lida de `FREESOUND_TOKEN` **ou** de `.freesound-token(.txt)`. O arquivo é necessário na prática: variável exportada em outro terminal não chega aos processos do projeto. Ambos os nomes ficam no `.gitignore`.
- ✅ **Instalador:** o `installer.iss` levava só `publish\TzOrbity.exe` — os `.mp3` ficariam de fora da instalação. Agora leva `publish\Sounds\*.mp3`; o `dotnet publish` já copia a pasta (conferido na saída) e o Velopack empacota o `publish` inteiro.
- ⚠️ **Não ouvido por mim:** a escolha saiu de título, descrição, autor, licença, duração, nível e uniformidade **medidos** com NAudio — não de escuta. Emenda de loop: o salto entre o último e o primeiro sample ficou entre 0,0000 e 0,002 (abaixo de -54 dBFS) nos oito, o que descarta clique; não garante, porém, que o trecho emende musicalmente (o lo-fi tem 32 s e reinicia).
- ✅ **Verificado:** build 0 erros, **181/181** testes, `--bench 3` (CPU 1,8%, 235 quadros, 0 longos), `dotnet publish` com `Sounds/` completo (8 arquivos, 9 MB).

## Etapa 43 — Três temas, três materiais
- ✅ **Os temas deixaram de convergir:** em 100% de opacidade Liquid Glass, Dark Glass e Solid Black mostravam o mesmo desenho. Cada um virou um material próprio em `ApplyLook`: vidro claro com reflexo no topo e desfoque amplo, vidro fumê mais denso e mate com desfoque curto, e preto opaco sem captura nem desfoque. A opacidade passou a ajustar cada tema **dentro** do próprio material em vez de empurrar todos para o mesmo ponto.
- ✅ **Faixa de vidro no cabeçalho** (`_headerFrost`/`_headerBlur`): a mesma captura, desfocada a 90 px (contra 30 do resto) e recortada na altura do cabeçalho — só em Liquid e Dark. Antes o topo da ilha lia como uma tarja mais escura sobre o vidro, sem o afundamento que a linha de título pedia.
- ✅ **A pílula recolhida ganhou captura:** ela nascia sem fundo (só o tint), porque a captura só acontecia na abertura expandida.
- ✅ **Halo preso à ilha:** a sombra mora numa janela topmost separada, então esconder a ilha (jogo ou vídeo em tela cheia) deixava o halo pairando sobre a tela. `SyncShadowWindow` acompanha o `IsVisibleChanged`.
- ✅ **Configurações explica o tema:** o combo passou a se chamar "Tema da ilha", com nota descrevendo os três materiais, e a linha de resumo mostra o tema escolhido junto de opacidade e desfoque.
- ✅ **`--shot --look liquid|dark|solid`:** fotografa um tema sem gravar nada no `settings.json` — antes só dava para conferir o tema que já estava salvo.
- ⚠️ **Não verificado em execução:** os três temas foram conferidos em render (`--shot --look`), não com a ilha sobre janelas reais; o blur do cabeçalho sobre fundo claro e escuro real segue sem olho humano.

## Etapa 44 — Módulos e cartões do Início arrastáveis
- ✅ **Cartões em vez de linhas:** as duas listas de Configurações > Módulos ("Módulos Corporativos" e "Cartões da página Início") eram linhas com setinhas; agora são cartões arrastáveis com alça, ícone, nome e interruptor, e cada seção traz uma **prévia** do resultado (faixa de ícones da barra e grade de 3 colunas do Início, com "Tocando agora" em duas). A ordem deixou de ser abstrata.
- ✅ **Um só componente para as duas listas:** `DragGroup` (formato do arraste, ordem atual, os dois movimentos e as palavras do menu) + duas instâncias — `ModuleDrag` e `HomeDrag`. `DragCard` monta o cartão, o menu do botão direito e calcula o índice do alvo; antes isso era duas cópias com lambdas próprias.
- ✅ **Cursor correto:** o cartão precisa de `AllowDrop = true`; sem ele o WPF não levanta `DragOver`/`Drop` e o Windows mostra o cursor de proibido — a primeira versão parecia "não arrastar" por isso.
- ✅ **Matemática do índice num lugar só** (`Core/Ordering`: `Resolve`, `Swap`, `MoveTo`): `Modules` e `HomeWidgets` viraram cascas finas sobre ela. `MoveTo` corrige a posição quando o item sai de antes do alvo — sem isso, "depois do último" caía no lugar errado.
- ✅ **`armed` não é código morto:** soltar o botão sem ter arrastado precisa zerar `armed`; sem isso, um clique solto seguido de arrastar outro cartão por cima iniciava um arraste acidental. Ficou com comentário para não ser removido de novo.
- ✅ **Cortes da revisão:** `HomePreview` perdeu o array de ocupação e o `while` (o cursor está sempre na primeira célula livre); `FirstScroll` virou `SettingsWindow.ScrollForShot`; `Tag = id` e o `lit` paralelo saíram.
- ✅ **Verificado:** build 0 erros, **181/181** testes, e dois renders da aba (`shots/settings-3@1x.png`, com e sem `--scroll 640`) conferidos a olho — mesmo layout de antes.
- ⚠️ **Não verificado com mouse real:** o gesto de arrastar e soltar não foi exercitado (o harness `--shot` não simula entrada). O cursor "válido" e a ordem resultante dependem dessa conferência.

## Etapa 45 — Um passo por quadro, região única e medição em três rodadas
- ✅ **Corrida no motor de animação:** um `UpdateLayout`/`SetWindowPos` dentro de um passo (o canvas encolhendo quando o recolhimento assenta) fazia o WPF reentrar em `OnRender` pelo `MediaContext.Resize`, e o segundo passo limpava o `Buffer` no meio da enumeração do primeiro — "Collection was modified". Agora um passo por quadro, com guarda de reentrada.
- ✅ **Silhueta com uma chamada:** `ExtCreateRegion` monta a região de dezenas de faixas de uma vez, em vez de um `CreateRectRgn`+`CombineRgn` por retângulo a cada quadro do morph. O `Grow` também dilata no próprio vetor.
- ✅ **Menos alocação por quadro:** o pincel do anel de foco é único e congelado (era um `Pen` novo a cada redesenho) e a fase do Pomodoro é comparada como enum, não por `ToString()`.
- ✅ **`--bench` mede o que faltava:** pico de RAM, alocação por segundo, handles GDI/USER e estado do espectro — além de **três rodadas com a mediana** na linha principal e uma linha por rodada abaixo (uma leitura isolada varia ~10 ms, então valor único não compara versões).
- ✅ **`--settings --tab N --scroll PX`:** as abas longas passaram da altura da janela e não havia como fotografar a metade de baixo.
- ✅ **Verificado:** build 0 erros, **181/181** testes, e `docs/PERF.md` registra o perfil de memória (heap gerenciado 9,5 MB contra 118 MB privados) e as duas capturas de `powercfg -energy` que não citam o TzOrbity.

## Etapa 46 — O gesto inteiro: lista como alvo, auto-rolagem, desfazer e teclado
- ✅ **O alvo é a lista, não o cartão:** `DragList` põe o `AllowDrop` no painel e calcula o índice pela posição do ponteiro — soltar no vão entre dois cartões ou na faixa vazia do fim passou a valer. Antes só o cartão aceitava, então o gesto mais natural (soltar no espaço entre dois) devolvia o cursor de proibido. O cartão não carrega mais a propriedade: esquecê-la deixou de ser possível.
- ✅ **Rolagem durante o arraste:** a seção do Início fica abaixo da dobra; o tique de 40 ms rola 16 px perto das bordas da aba e se desliga sozinho quando o arraste para de mandar posições (drop fora, Esc).
- ✅ **Desfazer:** depois de um movimento aparece a linha “Ordem alterada · Desfazer”, que regrava a ordem anterior pelo mesmo `Commit` que o arraste usa. O modo de edição da ilha cancela com Esc porque o gesto ainda existe; aqui ele já terminou, e a única volta era “Restaurar padrão”, que apaga tudo.
- ✅ **Teclado e leitor de tela:** o cartão tem foco, ↑/← e ↓/→ movem uma posição, e o `AutomationProperties.Name` diz de que cartão se trata.
- ✅ **A lista do Início chega à grade:** `SyncHomeNatives` não desiste mais quando a seção Início ainda não tem lista própria (era por isso que reordenar em Módulos podia não mudar a grade) e preserva a posição dos cartões vindos de outras seções. A prévia mostra só o que está de fato na grade e diz, em texto, quais cartões estão em outra seção. **Este item estava incompleto:** ver a linha seguinte.
- ✅ **Por que a ordem do Início divergia (a origem, não o sintoma):** a ordem é escrita duas vezes — `HomeOrder` (lista de Módulos) e `CardOrder["home"]` (grade) — e o `Settings.Load` normalizava só a primeira. Pior: a reescrita da grade preenchia cada vão nativo com o próximo da lista **sem olhar onde o cartão mora**, então um cartão deixado em outra seção era copiado de volta e ficava nas duas listas; dali em diante `HostOf` (a primeira lista que contém o id) respondia conforme a ordem de leitura do dicionário e a mesma instalação mostrava o cartão na grade e fora dela em execuções seguidas. Agora `CardCatalog.ReconcileHome` é o único caminho que escreve a grade a partir da lista (nativos na ordem da lista, visitantes onde estão, nenhum vão para quem mora em outra seção), `HostOf` responde pela seção de origem antes de qualquer outra lista, o `Load` reconcilia antes de qualquer tela existir e o "Restaurar padrão" também reconcilia em vez de só limpar. O "Fora da grade hoje" passou a significar só o que diz.
- ✅ **Span vindo do cartão:** a prévia usava `id == "nowplaying" ? 2 : 1`; passou a ler `MovableCard.ColSpan` pelo `CardCatalog`.
- ✅ **Testes:** 13 casos para `Ordering` (ordem salva com id desconhecido/repetido, troca nos limites, "depois do último", índice negativo, ida e volta) e 4 para a reconciliação da grade (arquivo sem grade, visitante na posição, cartão em outra seção que não volta, idempotência) — **198/198**.
- ⚠️ **Não verificado com mouse real:** soltar no vão, a rolagem perto da borda e o desfazer foram conferidos por build e render, não pelo gesto em si — o harness `--shot` não simula entrada.

## Etapa 47 — Um gesto só: os ícones da barra também arrastam

- ✅ **A lista arrastável saiu das Configurações:** `DragGroup`, o `AllowDrop` no painel (nunca no item), o índice por ponteiro, a rolagem automática e o marcador de destino viraram `Ui/DragList.cs` — usado pelas duas listas de Configurações e pela barra da ilha. O gesto existia duas vezes, com regras diferentes; agora é um só para o app inteiro.
- ✅ **Ícones da barra reordenáveis:** no modo de edição, arrastar um ícone na barra lateral muda a ordem da barra (`NavOrder`) por drag and drop. O arraste só começa depois de 6 px, então um clique continua trocando de página; ↑/↓ movem o ícone em foco, como nas listas de Configurações.
- ✅ **Desfazer na barra de edição:** aparece um "Desfazer" depois do primeiro reordenamento de ícone. Nos cartões o gesto pode ser cancelado com Esc porque ainda existe; aqui ele já terminou, e sem o botão um ícone solto no lugar errado só se consertava arrastando de volta.
- ✅ **Desligados não andam:** o índice do arraste conta só os ícones visíveis; a ordem gravada inclui os módulos desligados, que ficam onde estão até serem religados.
- ✅ **Pendência encerrada:** "reordenar/ocultar ícones da barra inferior por arrastar" — reordenar agora é arrastando, e ocultar é o interruptor de cada módulo em Configurações > Módulos.
- ⚠️ **Não verificado com mouse real:** o arraste na barra e o Desfazer foram conferidos por build, pelos 203 testes e pelo render das Configurações, não pelo gesto — o harness `--shot` não simula entrada.

## Etapa 48 — Acessibilidade das páginas internas

- ✅ **Interruptor (`SwitchToggle`) deixou de ser mouse-only:** recebe foco (`Focusable` + `IsTabStop`), mostra o anel de foco compartilhado, responde a Espaço/Enter e ganhou um par de automação com `TogglePattern` — sem o par, o nome dado ao controle não chegava a nenhum leitor de tela. `Toggle()` passou a ser o caminho único de clique, teclado e automação.
- ✅ **Nome em todos os interruptores:** `FK.Named(...)` na própria declaração do campo — rótulo da linha em Configurações, título do cartão nos Módulos, "Wi-Fi"/"Bluetooth" em Sistema, "Lembretes de beber água" no Foco.
- ✅ **Botões desenhados à mão com nome e foco:** `FK.Accessible(...)` aplicado em `PillButton`, `GhostPill` e `RoundButton` (cobre as páginas Foco, Mídia, Sistema, Espelho, Ditado e Configurações de uma vez) e nos botões locais de Notas (ferramentas de formatação, modo lista/formatação, lista de notas), Atalhos da Produtividade, arquivos de Arquivos, fixar/remover da Área de transferência, "Parar todos os sons" da Ambência, abas e opções de Configurações.
- ✅ **Rótulos de escolha (`ChipRow`):** cada opção agora é focável, tem nome, responde a Enter/Espaço e anuncia qual está escolhida (`SetItemStatus`), porque o rótulo sozinho não dizia o estado.
- ✅ **Uma regra só:** `FK.Focusable(elemento, nome)` (nome + foco + tab stop + anel `K.Ring`) substituiu o mesmo bloco de quatro linhas que estava copiado no interruptor, nas opções e no botão de letra; `FK.Accessible` virou o atalho dos botões. O anel de foco passou a ter `TargetType="FrameworkElement"` — com `Control` ele era ignorado em silêncio nos controles que não são `Control`.
- ✅ **Tab stop morto removido:** o botão de ajuda das Notas (só tooltip, clique vazio) deixou de ser focável e ganhou nome em português em vez de anunciar o id interno "info".
- ✅ **Campo de texto e letra da música:** o campo ganhou nome vindo da dica já exibida nele; o botão de letra (um `Border` clicável) ganhou nome, foco, anel e teclado.
- ✅ **`PillSlider` saiu do mouse:** foco, tab stop e anel como os demais, nome no ponto de uso (`Named`), setas ←/→ e ↑/↓ de 2%, Shift para 10%, PageUp/PageDown para 10% e Home/End para os extremos. Barra só de leitura (progresso da música) fica fora da tabulação, porque não há o que o teclado faça nela. O caminho de mudança é um só (`Apply`), então arraste, teclado e leitor de tela disparam o mesmo `Changed`. Ganhou `IRangeValueProvider`, para o leitor anunciar valor e permitir ajuste.
- ⚠️ **O que continua mouse-only:** o anel do Pomodoro e as rodas de tempo do Timer respondem a clique e rolagem (o campo numérico ao lado é a alternativa por teclado). É o que resta se a acessibilidade seguir adiante.

## Etapa 49 — Faixa preta do morph e respiro das chaves

- ✅ **Faixa preta embaixo da ilha ao recolher e ao expandir:** o degradê de fim de rolagem (`EdgeFadeAdorner`, `Ui/UiKit.cs`) é um adorner e morava na camada do `AdornerDecorator` da janela, que não é recortada pela silhueta nem segue a escala do morph. Com a ilha menor, ele continuava pintado no pé da página aberta, no tamanho da página aberta: uma barra de ~890×20 px por cima do papel de parede. Agora a ilha tem a própria camada de adorners (`_island.Child = new AdornerDecorator { Child = _layers }`), então o recorte e o morph valem para ele. Medido a 125% sobre laranja `#E06A18`, no mesmo quadro do morph: antes mínimo `#000000`, média 299, 3159 px escuros; depois mínimo `#E06A18`, média 354, 0 px escuros. O pé da página (o próprio degradê) mede igual antes e depois.
- ✅ **Harness do morph:** `--cycle … --burst` captura o meio da animação quadro a quadro (`Core/Shot.CaptureArea` roda fora da thread da interface). A captura de repouso de 700 ms nunca via a faixa, que era transitória.
- ✅ **Respiro das chaves em Configurações:** linhas com `SwitchToggle` ou com controle segmentado (`Check`, `Combo` e a linha "Ajustar largura e altura separadamente") passaram a usar `K.GapToggle` (16 DIP) acima e `K.GapLabel` abaixo, em vez do vão único de 9,6. A 125%: cabeçalho → "Abrir a ilha ao" foi de 44 para 52 px, e "Abrir a ilha ao" → "Tempo de espera" de 24 para 36 px; o vão até a barra ficou igual (34 px).
- ⚠️ **Não verificado com mouse real:** o respiro foi medido em render a 125%; a faixa preta foi medida em captura de tela real (harness `--cycle --burst`).

## Etapa 50 — Miniatura na pílula recolhida e capa atrasada

- ✅ **A pílula recolhida mostra a capa da faixa** no lugar do ícone de música/vídeo (`UpdateLiveArt` + `CoverThumb`, `Ui/IslandWindow.cs`): 22 px de altura, canto de 7 px, proporção da capa preservada — música 22×22, vídeo 16:9 39×22 sem corte, teto de 54 px para capa ultrawide. Sem capa, o ícone de antes continua. Hora e espectro ficam no lugar; só o slot da mídia cresce.
- ✅ **Desenho só na troca de faixa:** o slot guarda num único campo o que está lá (a capa por referência ou o id do ícone). Play, pause e seek não redesenham; a miniatura é decodificada uma vez por faixa.
- ✅ **Capa que chega depois do app:** `MediaService.PollCover` relê a sessão enquanto falta capa, com espaçamento que dobra (2, 4, 8, 16 e 30 s) e zera ao chegar. Antes o slot ficava no ícone para sempre, porque o navegador publica a arte depois de a sessão aparecer.
- ✅ **Custo:** o tique da pílula sobe para 1 s só enquanto `WantsCoverRetry` (primeiras tentativas, ~30 s); depois volta ao tique do minuto e continua tentando uma vez por minuto.
- ✅ **Verificado:** build 0 erros; espaçamento 2/4/8/16/30 s medido no log com a falha de capa simulada (linha temporária, já removida); capa de live 400×223 (1,794:1) desenhada na pílula em captura de tela real.
- ⚠️ **Não verificado:** capa chegando atrasada de um navegador de verdade (o caminho foi testado com a falha simulada).

## Etapa 51 — Boas-vindas no lugar do player vazio e espectro com ganho automático

- ✅ **O aviso de boas-vindas não empurra mais "Tocando agora":** ele deixou de ser um cartão acima da grade (~100 DIP, mais do que a folga da ilha) e passou a ocupar o cartão do player enquanto ele está vazio (`SyncWelcome`, `Ui/Pages/HomeMediaInbox.cs`). Com sessão de mídia, o aviso sai e o cartão mostra capa, título e espectro; sem sessão ele volta. "Entendi" continua gravando `Settings.WelcomeDone`. Se o módulo do player estiver desligado, o aviso volta para o fluxo da página. O cartão do player é escondido enquanto o aviso ocupa o lugar: dois cartões translúcidos empilhados deixavam o conteúdo de baixo aparecer por cima do texto.
- ✅ **Espectro com ganho automático** (`Ui/EqBars.cs`): a captura devolve pico ~0,35 com som calmo e ~0,9 com música, então o mesmo desenho ficava apagado num caso e cheio no outro. A altura passou a ser calculada contra o pico dos últimos segundos (queda de 0,35/s, ganho máximo 2,5×), com o primeiro bloco definindo a escala para o início da música já sair cheio.
- ✅ **Medido com áudio real:** `Sounds/rain.mp3` a 80% de volume, `live=True`, cartão da Início já rolado e capturado quadro a quadro. Antes: barra mais alta 8 px de 16. Depois: 14 px já no primeiro quadro (média das 10 mais altas 14,0). O ataque e a queda não mudaram (23% e 8,5% por quadro).
- ✅ **Harness:** `--shot --welcome` fotografa a primeira execução sem tocar no `WelcomeDone` do usuário (como o `--look` faz com o tema).
- ⚠️ **Não verificado ao vivo:** o retorno do aviso quando a sessão de mídia termina foi conferido em render separado (`--welcome`, sem sessão), não em vídeo contínuo tocando e parando.

## Etapa 52 — Minutagem do vídeo que só aparecia depois de pausar e dar play

- ✅ **Linha do tempo com recuperação** (`MediaService.Timeline`): quando o player não informa a duração, o app agora (1) procura outra sessão do SMTC que tenha a linha do tempo e a adota, (2) reanexa ao gerenciador no máximo a cada 10 s (sessão morta devolve leitura vazia) e (3) depois de 5 s sem duração pede ao player que publique de novo, com um seek para a própria posição — o mesmo efeito do pausar/play, uma vez por sessão.
- ✅ **Tempo decorrido mesmo sem duração:** antes, duração desconhecida zerava também a posição, e o cartão ficava em "00:00 / --:--". Agora a posição vale: o minuto conta e só o total mostra "--:--".
- ✅ **Medido com vídeo real:** Chrome + YouTube, app aberto no começo do vídeo. Primeiros quadros: `dur=0,0` com posição avançando (2,0 → 3,0 s); 2 s depois o Chrome publicou `dur=3693,9` e a posição seguiu de 1 em 1 s. O aviso de seek não disparou nesse caso (a duração chegou antes dos 5 s).
- ⚠️ **Não reproduzido:** o caso em que a duração não aparece por minutos (o relato do usuário). As três recuperações cobrem as causas possíveis no lado do app; se voltar, o log traz a linha "sem duração há 5 s" com o app e a decisão do seek.

## Etapa 53 — Respiro do relógio recolhido, capa 16:9 e Controles sem vão

- ✅ **Respiro do relógio recolhido:** a linha do grid entre a hora e a data (e entre o grau e o clima) era 2 DIP e virava 3 px a 125%. Agora é `HomePage.InkGap` = 7,2 DIP, o mesmo vão de 9 px do relógio expandido. O cartão não mudou de tamanho (403×182 DIP).
- ✅ **Capa do player:** a arte ocupava a altura inteira do cartão (168×216 DIP) e ditava a altura da linha. Agora a caixa segue a proporção da arte com piso de 16:9 e teto quadrado (`MediaFit.CoverHeight`), corta o excedente (cover) e nunca estica: 168×94 DIP para 16:9. O título para em 2 linhas com reticências.
- ✅ **Controles:** as linhas eram auto/auto/*, então toda a sobra virava um vão único acima de Bluetooth/Headset (~80 DIP). O bloco Volume+Brilho agora fica centrado (`*`, `auto`) e a sobra se reparte: o vão caiu para 9 DIP e os dois cartões da linha medem 190 DIP.
- ✅ **Clima "Nublado" com sol na tela:** sem mudança de código. O Open-Meteo devolveu `weather_code: 3` e 94% de nuvens para São Paulo, e o app traduz código 3 para "Nublado"; o METAR do SBSP dizia `CAVOK`, mas o número que o app mostra é o do provedor. O ícone é o de nuvem.
- ✅ **Harness:** o fixture do Início fotografa capa 16:9, título longo e brilho ligado, e **reprova** se a capa esticar, o título passar de 2 linhas, o vão acima da faixa passar de 16 DIP ou o PNG sair vazio. Corrigida uma corrida com o serviço de mídia que fotografava "Nada tocando" em 100% e 200%.
- ✅ **Medido (4 DPIs, DIP):** player 190 · controles 190 · capa 168×94 · título 2 linhas · vão acima da faixa 9 · respiro 7,2.
- ✅ **O fixture não altera a máquina:** o modo `--shot` retorna antes de `BootGuard`, bandeja e serviços; `settings.json` saiu idêntico (hash antes/depois) e `boot.state` continua ausente.
- ✅ **Verificado:** build 0 erros; **237** testes passando; fixture com `exit 0` nos quatro DPIs.
- ⚠️ **Não verificado ao vivo:** as três telas foram conferidas nos PNGs do harness, não no app aberto no monitor.

## Etapa 54 — Versão 3.8.3 para a correção chegar a quem já estava na 3.8.2

- ✅ **Causa:** a build 3.8.2 instalada nesta máquina é de 13/12 e a release de 14/12 saiu com o mesmo número. O `UpdateManager` não baixa uma versão igual à instalada, então a tela mostrava 3.8.2 sem as três correções da Etapa 53.
- ✅ **Correção:** a versão subiu para 3.8.3 com o mesmo código da 3.8.2. Agora o app vê uma versão maior e baixa a atualização.
- ⚠️ **Não verificado ao vivo:** a atualização no app instalado; as três telas foram conferidas nos PNGs do harness.

## Etapa 55 — A versão que não se repete e a build que se identifica

- ✅ **Republicar o mesmo número é recusado:** o `release.ps1` lê a versão atual do `.csproj` e, antes de qualquer passo, recusa uma versão menor. Recusa também uma tag que já existe no GitHub — e, quando a tag existe **e** o csproj está na mesma versão, a mensagem diz o porquê (o app instalado não troca de build sem uma versão maior). Era exatamente o caminho da 3.8.2: Release publicado, csproj igual, nada chegando a quem já tinha instalado.
- ✅ **A build publicada é testada antes de empacotar:** depois do `dotnet publish`, o script roda `publish\TzOrbity.exe --shot <temp> --fixture` e aborta se o fixture do Início reprovar. Antes, um pacote com a tela errada saía e o erro só aparecia no monitor do usuário.
- ✅ **O feed é conferido pela versão, não só pelo 200:** o passo final da conferência lia o feed com `HEAD` (qualquer resposta era "feed OK"). Agora lê o JSON e reprova se o feed não serve a versão publicada. A publicação já aconteceu nesse ponto, então a saída é vermelha e o script sai com 1: quem publicou precisa abrir o Release.
- ✅ **A tela de atualizações diz de quando é a build:** a linha única virou "Versão instalada: 3.8.3 · build de 14/12 às 13:20 · última verificação 14/12 às 14:02 — <estado>". A data do executável em execução é o que distingue duas builds com o mesmo número; o estado continua explicando o motivo (já é a mais recente, pausada, baixada, sem conexão). A frase é montada por `UpdatePlan.DescribeLine` (puro, testável), não no código da janela.
- ✅ **Acentos do `release.ps1`:** o arquivo era UTF-8 sem BOM e o PowerShell 5.1 o lia como ANSI — "versão inválida" saía como "versǜo invǭlida". Agora tem BOM e as mensagens saem legíveis.
- ⚠️ **Verificado:** `dotnet build` 0 erros, **240/240** testes (3 novos da linha de estado); `release.ps1 3.8.2` e `release.ps1 3.8.3` param com código 1 e a mensagem certa, sem publicar nada. **Não verificado a olho:** a linha nova nas Configurações e o fixture dentro do `release.ps1` (rodar o script de verdade publicaria uma versão).

## Etapa 56 — A barra de seções encolhe com poucos módulos

- ✅ **Altura pelo conteúdo:** a cápsula da barra usava a altura inteira da ilha (356 no padrão). Com 3 ou 4 módulos sobrava um vão vazio embaixo dos ícones. Agora ela mede `20 de margem + N × 36 de ícone + 40 da engrenagem`, sem passar da altura da ilha — com muitos módulos continua do tamanho de antes e a lista rola.
- ✅ **Uma conta só:** `IslandWindow.RailHeightFor(ícones, altura da ilha)` é usada pelo layout, pelo halo e pela região do mouse, com as medidas dos próprios botões (`NavItemH`, `NavFootH`, `NavPadV`) em vez de números soltos.
- ✅ **Região e halo acompanham:** a área da barra na região da janela e o halo desenhado usavam a altura da ilha. Sem mudar isso, a faixa abaixo da barra curta engolia cliques dos apps de baixo e o halo continuava até o pé da ilha. A chave do cache da região e do bitmap do halo agora inclui a altura da barra.
- ✅ **Harness `--shot --nav N`:** fotografa a barra com apenas N módulos, desligando os outros só na cópia em memória (como `--look` e `--size`; nada é gravado no `settings.json`). É a verificação que faltava para uma mudança que só aparece com poucos módulos ligados.
- ✅ **Verificado:** `dotnet build` 0 erros, **247/247** testes (7 novos da conta da altura); renders com 4 módulos (barra de 168 DIP, engrenagem logo após os ícones) e com todos os módulos (barra de 356, igual a antes) conferidos a olho. O gesto de arrastar ícones na barra e o clique na área ao lado da barra curta **não** foram exercitados com mouse real.

## Etapa 57 — Captura rápida: uma nota com um atalho

- ✅ **Atalho global:** `Ctrl+Alt+N` (configurável em Configurações → Atalhos, vazio desliga) abre a ilha em Produtividade, numa **nota nova**, com o cursor no editor. Antes, anotar uma ideia de dentro de outro app custava abrir a ilha, achar Produtividade, achar Notas e clicar em "nova".
- ✅ **Mesma ação na paleta:** `Ctrl+K` → "Nova nota (captura rápida)". O atalho e a paleta chamam o mesmo caminho (`IslandWindow.QuickCapture` → `ProductivityPage.Capture` → `NotesView.NewNote`), então não há dois comportamentos para manter.
- ✅ **Módulo desligado não vira atalho quebrado:** sem a página montada, a ilha avisa "Produtividade está desligada" e aponta Configurações → Módulos, em vez de não fazer nada.
- ✅ **Atalhos no fechamento:** o `OnClosed` desregistrava só os ids 1–4 (o 5, centralizar, ficava de fora). Agora vai até o 6, que inclui o novo.
- ⚠️ **Não verificado em execução:** o atalho não foi pressionado, nem o foco do editor conferido com teclado real. Verificado: `dotnet build` 0 erros e **247/247** testes (a suíte não cobre tecla global). Sem a prova de foco, o caminho mais seguro é testar `Ctrl+Alt+N` com a ilha fechada e digitar na hora.

## Etapa 58 — A barra mais perto da ilha e centrada

- ✅ **Vão de 6 DIP:** a cápsula ficava 12 DIP à direita do corpo e lia como solta. O vão é a constante `RailGap`, usada pela posição, pelo halo e pela região do mouse, então tudo se moveu junto.
- ✅ **Centralizada na altura:** com poucos módulos a cápsula curta ficava colada no topo. Agora desce metade da sobra (`RailOffsetFor`), e volta ao topo quando a lista chega à altura da ilha — a posição de sempre.
- ✅ **Erro corrigido no teste de clique:** o `WM_NCHITTEST` testava a barra como se ela começasse no topo da ilha; depois da centralização, a metade de cima podia não receber clique. Agora usa o topo e a altura reais da cápsula.
- ✅ **Uma conta só para os três usos:** `PlaceRail` monta altura e posição; o halo e a região partem do mesmo valor. O halo também deixou de usar a altura do corpo em animação (recriava o bitmap por quadro).
- ⚠️ **Verificado:** `dotnet build` 0 erros, **262/262** testes (3 novos da centralização), renders com 4 e 9 módulos. A área de clique e o halo não foram exercitados com mouse real.

## Etapa 70 — Versão 3.9.2 (capa do YouTube no Chrome, barra lateral animada e contraste)

- ✅ **Versão 3.9.2 no `TzOrbity.csproj`** e Release publicado com o `release.ps1` (fixture do Início conferido antes de empacotar, feed conferido pela versão).
- ✅ **Capa do vídeo do YouTube no Chrome:** quando o site não publica arte, o Chrome manda o próprio logotipo; o fallback lê a URL da aba ativa (UI Automation) e baixa a miniatura `mqdefault` de `i.ytimg.com` (`Services/YouTubeArt.cs`). Só aceita janela do Chrome cujo título contém o título da sessão de mídia — outra janela do YouTube não troca a capa. 10 testes novos (`YouTubeTests`).
- ✅ **Barra lateral da ilha com as mesmas molas:** a cápsula acompanha o conteúdo aberto em fade, escala e subida (`_railScale`, `_railShift`), replicando perfil, intensidade, `Animations` e Reduzir Movimento.
- ✅ **Tela cheia sem troca de janela:** a varredura de 2 s fica ligada enquanto a ilha está acordada e para no sono; F11/jogo exclusivo esconde a ilha sem esperar o próximo Alt+Tab. Mudar o modo em Configurações reavalia na hora.
- ✅ **Revisão visual:** textos de leitura em `K.Label` (#92949A) no lugar de `K.Muted`; estados vazios em Agentes de IA, Arquivos e clima do Início; IA com módulo desligado não sobrepõe o estado vazio; placeholder do campo de texto em `K.Label` e alinhado ao campo; faixa de aparelhos do Início centralizada em cada metade.
- ✅ **Harness:** `--shot --all-modules` liga todos os módulos só na cópia em memória (não grava `settings.json`).
- ✅ **Validado em uso real:** duas janelas do YouTube no Chrome (sessão do PSY com a janela de outro vídeo acima na ordem de empilhamento e uma janela sem YouTube na frente — a capa foi a da sessão); abertura/recolhimento da barra lateral em captura de quadros; as 9 páginas ligadas visitadas ao vivo. A sessão do Windows estava a 96 DPI; a 125% foi conferida pelos renders do harness nas 13 páginas.
- ⚠️ O log registrou "supervisor: inbox sem resposta, reiniciando (tentativa 1/6)" três vezes durante o teste (o mesmo tipo de aviso já existia antes desta versão); não afetou telas nem mídia.

## Etapa 69 — Versão 3.9.1 (mídia de volta, ajustes efêmeros e espectro por app)

- ✅ **Versão 3.9.1 no `TzOrbity.csproj`** e Release publicado com o `release.ps1` (fixture do Início conferido antes de empacotar, feed conferido pela versão).
- ✅ Entram nesta versão as Etapas 67–68: as ferramentas (`--bench`, `--doctor`, `--shot`, `--smoke`) não gravam ajustes no `settings.json` — o `--no-media` da medição tinha desligado o módulo Mídia da máquina do usuário — e o espectro captura só o áudio do app da sessão de mídia (loopback por processo), sem a voz do Discord, com queda para o loopback do dispositivo.
- ⚠️ Segue sem prova em execução: o espectro no app aberto com vídeo e Discord ao vivo e o loopback de processo em outra máquina; a captura isolada com a `TzOrbity.dll` foi conferida (AUMID → PID e bytes recebidos).

## Etapa 68 — Espectro segue o app da mídia, sem a voz do Discord

- ✅ **Causa:** o `SpectrumService` usava o loopback do dispositivo padrão (`WasapiLoopbackCapture`), que captura todo o som que sai no PC. Com vídeo e Discord tocando juntos, a voz do Discord entrava no espectro.
- ✅ **Loopback por processo:** novo `Services/ProcessLoopback.cs` ativa o dispositivo virtual `VAD\Process_Loopback` do Windows e captura só o processo da sessão de mídia e seus filhos (WASAPI de processo, build 20348+). O `AppProcess.FindByAppUserModelId` acha o PID do app pelo AUMID da janela (o Zen usa `F0DC299D809B9700`).
- ✅ **Integração:** o `MediaService` expõe `AppId` (AUMID da sessão escolhida). O `SpectrumService` escolhe o loopback de processo quando há alvo, cai no loopback do dispositivo quando não acha o PID ou o Windows não suporta, e troca de captura quando o app da sessão muda (`Svc.Media.Changed`).
- ⚠️ **Limites:** o loopback de processo exige Windows 10 build 20348+ ou Windows 11; sem alvo (app sem janela com AUMID), volta ao som misturado do sistema.
- ✅ **Revisão (olhos novos):** o alvo passou a ser comparado pelo `AppId` (AUMID) e não por uma chave `app:pid`: trocar de faixa no mesmo app não enumera janelas nem reinicia captura. Saíram o retorno sempre verdadeiro de `StartProcLocked` e o `TargetKey` (o PID é resolvido só quando o app muda). Depois de falhar o loopback do processo e cair no dispositivo, `_appId` fica como está, para não refazer a tentativa falha a cada evento de mídia. O restart do dispositivo (`OnStopped`) volta direto ao dispositivo, e o loopback de processo não anuncia `Ready` depois de um pedido de parada.
- ⚠️ **Verificado:** `dotnet build` 0 erros, **308/308** testes. Num teste isolado com a `TzOrbity.dll` compilada: AUMID do Zen → PID 8204, captura do próprio processo com `ready=1`, 0 falhas e 276.480 bytes em 1,5 s. O espectro dentro do app aberto (vídeo + Discord ao vivo) **não** foi visto.

## Etapa 67 — Mídia sumiu: ferramentas de medição gravavam `--no-media` nos ajustes

- ✅ **Causa:** o `--bench` aplica `--no-media` em `Settings.Current.Modules["media"] = false`. O comentário dizia que valia só em memória, mas o app gravava os ajustes no disco ao sair (`Settings.Flush`) e os serviços chamavam `Settings.Save`. O `settings.json` da máquina ficou com `"media": false`; o módulo Mídia ficou desligado e, por isso, nem a pílula recolhida nem o cartão agregavam o player.
- ✅ **Correção:** `Settings.Ephemeral` novo. Quando verdadeiro, `Settings.Save` e `Settings.Flush` não escrevem no disco. O `App` liga a flag em `--bench`, `--doctor` (antes de `Settings.Load`), `--shot` e `--smoke` (no início de `RunShot`/`RunSmoke`). Assim os flags de ferramenta (`--no-media`, `--size`, `--look`, `--nav`, `--welcome`) não mexem mais no arquivo do usuário.
- ✅ **Revisão (olhos novos):** faltava `--smoke`, que também carrega os ajustes; e a flag do `--shot` estava solta num `if` de uma linha só do `OnStartup`. Cada ferramenta agora marca a sessão efêmera no próprio início, antes de `Settings.Load`.
- ✅ **Máquina do usuário:** `Modules.media` voltou a `true` (backup em `%AppData%\TzOrbity\settings.json.bak-media`).
- ⚠️ **Verificado:** `dotnet build` 0 erros, **308/308** testes. Não rodei `--bench` de novo nem abri o app na tela para ver a mídia voltar; o arquivo de ajustes foi conferido e é JSON válido.

## Etapa 66 — Versão 3.9.0 (rotinas, Não perturbar por microfone, avisos e memória)

- ✅ **Versão 3.9.0 no `TzOrbity.csproj`** e Release publicado com o `release.ps1` (fixture do Início conferido antes de empacotar, feed conferido pela versão).
- ✅ Entram nesta versão as Etapas 55–65: rotinas, Não perturbar pelo microfone, histórico do Foco, "reduzir movimento" do Windows, aviso de fechamento inesperado com causa provável, páginas escondidas soltas ao recolher, barra lateral sem recolher com o mouse em cima e rótulo "Numerada" sem corte.
- ⚠️ Segue sem prova em execução: chamada real no microfone, recolhimento com o mouse na barra, redutor ligado no Windows, aviso de queda com causa e execução de rotina pela paleta.

## Etapa 65 — Aviso de fechamento inesperado com a causa provável

- ✅ **Causa anotada na queda:** o tratador global de exceção não tratada (`AppDomain.UnhandledException`) grava a assinatura da exceção (tipo + mensagem curta, até 100 caracteres, com caminhos trocados por `<caminho>`) na marca `running.state` antes de o processo morrer. `BootGuard.Signature`, `NoteFail` e `LastReason`.
- ✅ **Aviso com a causa:** na abertura seguinte o banner diz "O app fechou inesperadamente — Na última vez o TzOrbity não encerrou direito (InvalidOperationException: …)" e continua apontando Configurações → Diagnóstico. Sem causa gravada (fim à força, StackOverflow), o texto continua genérico.
- ✅ **Testes:** 9 casos novos no `BootGuard` (causa nula sem anotação, assinatura com tipo e caminho escondido, corte de 100, não-exceção, persistência, aviso com e sem causa, sessão limpa, limpeza da causa no fechamento normal).
- ⚠️ **Limites:** só a exceção não tratada deixa causa. Erro no dispatcher da interface é capturado e o app continua (`Handled = true`), então não gera aviso. Não mexi no item 2 da lista (prova em execução) porque precisa abrir o app na sua tela.
- ⚠️ **Verificado:** `dotnet build` 0 erros, **308/308** testes. O aviso com causa **não** foi visto em execução: não provoquei uma queda de propósito.

## Etapa 64 — Memória em repouso: medir e soltar as páginas escondidas

- ✅ **Medido antes (15/12, `--bench 10`, 3 rodadas, esta máquina):** expandido **122 MB** (pico 160 MB); recolhido sem mídia **85 MB**. O expandido acompanha a área (`--size min` 106 MB, `--size max` 121 MB) e o tema muda pouco (`--look liquid` 114 MB, `solid` 113 MB). Os 236 MB de 06/12 no `docs/PERF.md` são de outra condição de tela e ajustes; a tabela nova está lá.
- ✅ **Páginas escondidas soltas ao recolher:** cada página visitada guardava a própria árvore visual até o app fechar (Mídia com a capa, Arquivos com miniaturas, área de transferência com imagens, Notas…). Agora `IslandWindow.DropHiddenPages` solta ao recolher as páginas que não são a aberta, nem servem cartão emprestado (`_guestOn`), nem são páginas de cartões (os cartões moram num registro global). A página aberta fica: reabrir continua instantâneo.
- ✅ **Regra pura testável:** `Core/PageCache.cs` (`DropOnCollapse`) decide o que fica; 6 testes novos cobrem página aberta, convidada, página de cartões, sobra solta e lista vazia.
- ✅ **Captura crua do vidro:** o campo `_glassSrc` guardava a foto crua (expandido, até a foto seguinte; ao recolher, até receber uma nova) sem uso depois do desfoque. O campo saiu: a foto vai por parâmetro direto para `ApplyGlassBlur`, que é o único lugar que a lê.
- ✅ **Revisão (olhos novos):** `_glassSrc` eliminado (parâmetro de `ApplyGlassBlur`); `DropHiddenPages` virou uma consulta só a `PageCache.DropOnCollapse` com os quatro grupos que ficam (aberta, convidada, cartões, no palco).
- ⚠️ **Limites:** página solta é reconstruída na próxima visita (a Produtividade reabre na aba Notas; estado de tela não é preservado). Página de cartões nunca é solta. O ganho aparece depois de visitar páginas e recolher; o expandido recém-aberto (só o Início) fica no mesmo valor medido.
- ⚠️ **Verificado:** `dotnet build` 0 erros, **299/299** testes. O caminho de recolher e reabrir **não** foi exercitado no app aberto: medi com `--bench`, que não recolhe.

## Etapa 63 — Aviso de fechamento inesperado

- ✅ **Marca da sessão:** na abertura, a instância principal grava `running.state` em `%AppData%\TzOrbity` e só apaga no fechamento normal (`OnExit`). O `boot.state` do modo seguro é apagado aos 15 s de vida, então uma queda depois disso passava calada; esta marca fica enquanto o app roda.
- ✅ **Aviso na abertura seguinte:** se a marca sobrou (erro, fim à força, sem `OnExit`), a ilha mostra o banner "O app fechou inesperadamente" com o caminho do relatório (Configurações → Diagnóstico → Copiar relatório). O aviso não passa pelo Não perturbar. Quando o modo seguro já dispara, fica só o aviso dele, sem dois banners.
- ✅ **Ferramentas fora da conta:** `--doctor` e `--bench` não gravam nem apagam a marca, para não mexer na sessão de um app aberto. O harness `--shot` e o `--smoke` já retornam antes do `BootGuard`.
- ✅ **Testes:** 6 casos novos do `BootGuard` (sessão limpa, marca gravada, marca sobrando gera aviso com "Diagnóstico", limpeza no fechamento normal, limpar sem marca). `Core/BootGuard.cs`, `App.xaml.cs` e `docs/SEGURANCA.md` atualizados.
- ✅ **Revisão (olhos novos):** `Healthy` e `CleanExit` eram a mesma função de apagar arquivo; agora as duas usam um `Remove` privado. `MarkRunning` não recebe mais a versão (ninguém lia o valor; grava a hora da abertura) e `WasRunning` virou uma linha.
- ⚠️ **Verificado:** `dotnet build` 0 erros, **293/293** testes. O aviso **não** foi visto em execução: não matei o app para forçar a marca, e um desligamento do Windows (que também passa pelo `OnExit`) não foi testado.

## Etapa 62 — Ajustes: rótulo da nota, barra lateral e "reduzir movimento" do Windows

- ✅ **"Numerada" sem corte:** o painel de formatação das Notas tinha 4 colunas de 59 px e o rótulo não cabia. O painel passou de 236 para 252 px e o botão ficou sem folga lateral (o texto ganhou 8 px).
- ✅ **Ilha não recolhe com o mouse na barra lateral:** duas causas. O vigia do cursor comparava a barra com a altura do corpo, não com o topo e a altura reais da cápsula (agora usa `RailTop` e `RailDip`, iguais ao teste de clique). E só o corpo renovava a atividade do mouse; mexer o mouse na barra não contava como uso e o recolhimento por inatividade disparava. Agora o canvas inteiro renova a atividade.
- ✅ **Reduzir movimento do Windows:** o app lê "Efeitos de animação" do Windows (`SPI_GETCLIENTAREAANIMATION`) na abertura e quando a preferência muda. Com ele desligado, `SystemMotion.Reduced` fica verdadeiro: as molas vão direto ao alvo (`Spring.To`), as transições do motor de movimento terminam em um quadro (o callback roda como antes), a oscilação dos cartões não começa e o fade do halo sai. `Settings.Animate` combina a opção do app com o Windows; a aba Aparência avisa disso.
- ✅ **Revisão (olhos novos):** o retângulo da barra estava escrito duas vezes (teste de clique e vigia do cursor), uma delas com uma conta própria diferente do lugar onde a cápsula é desenhada. Virou `OnRail`, usando `RailLeft` e `RailTop`. O resto ficou como estava: a opção do app e o redutor do Windows se combinam em `Settings.Animate`, e o motor de movimento e as molas são o ponto único por onde o redutor age.
- ⚠️ **Verificado:** `dotnet build` 0 erros, **287/287** testes (4 novos do redutor); render das Notas mostrando "Numerada" inteiro. O recolhimento com o mouse real na barra e o redutor ligado no Windows **não** foram vistos em execução: não abri o app na sua tela nem mudei a preferência do Windows.

## Etapa 61 — Microfone em uso liga o Não perturbar

- ✅ **Chamada segura os banners:** com a opção nova (Configurações → Privacidade, ligada por padrão), enquanto um app usa o microfone os banners ficam retidos, como no foco do Pomodoro. Ao soltar o microfone, aparece um resumo do que chegou.
- ✅ **Uma regra só:** `Hub.DndRule(manual, foco, microfone)` soma as três causas; `DndActive` só passa os valores dos serviços. A regra é pura, então dá para testar sem microfone.
- ✅ **Reavaliação nos dois lados:** o `AudioService` chama `Hub.EvaluateDnd` a cada mudança de uso do microfone e ao ligar/desligar a opção, então o não perturbar entra e sai sem precisar de outra ação.
- ✅ **Resumo neutro:** a entrega dizia "durante o foco", o que ficava errado numa chamada. Agora "2 notificações esperando".
- ✅ **Revisão (olhos novos):** saiu o ajudante `EvaluatedDnd`, que fazia exatamente o mesmo que `EvaluateDnd` (ligar já marca o estado). A limpeza da lista de microfone estava escrita duas vezes e virou `ClearMic()`, e o tique do microfone ficou com duas linhas de saída em vez de uma condição aninhada.
- ⚠️ **Limites conhecidos:** a detecção vem do `AudioService`, que olha o microfone a cada 4 s — o não perturbar pode entrar até 4 s atrasado. Sem o monitoramento de microfone, a opção não faz nada (o texto nas Configurações avisa).
- ⚠️ **Verificado:** `dotnet build` 0 erros, **283/283** testes (9 novos da regra e do resumo). A entrada e saída de uma chamada real **não** foi vista: não abri o app na sua tela, e a suíte não toca em dispositivo de áudio.

## Etapa 60 — Rotinas: vários comandos numa ordem só

- ✅ **Um vocabulário só:** cada passo de uma rotina é o comando de linha de comando sem o `TzOrbity.exe` — `dnd on`, `timer 25m start`, `page focus`, `volume 40`, `mute on`, `media play` — separados por `;`. `Routine.Parse` monta os passos e usa o `Cli` que já existia, então não há dois formatos para manter. Passo errado é ignorado e não derruba os outros.
- ✅ **Rotinas salvas:** Configurações → Atalhos tem o campo "Rotinas salvas", uma por linha (`Trabalho = dnd on; page focus`). Cada uma vira um comando na paleta (`Ctrl+K` → "Rotina: Trabalho"). Vem uma de exemplo, "Foco".
- ✅ **Linha de comando:** `TzOrbity.exe --routine "dnd on; page focus"` roda os passos na hora; `--routine Trabalho` roda a rotina salva pelo nome. Sem passo reconhecido, a ilha avisa "Nada para executar" a aponta o formato.
- ✅ **Aspas:** `notify "Oi; tudo bem"` é um passo só — o `;` dentro das aspas não separa.
- ✅ **Revisão (olhos novos):** os dois divisores (passos e palavras) eram o mesmo laço de aspas duas vezes; agora é um `Split` só, e as aspas ficam no texto (as palavras tiram depois). O `Resolve` lia `Settings.Current`, contra o próprio comentário de "conta pura": agora recebe as rotinas salvas por parâmetro, e o teste não mexe mais nos ajustes.
- ⚠️ **Verificado:** `dotnet build` 0 erros, **274/274** testes (11 das rotinas); render das Configurações → Atalhos com a seção nova e o exemplo. A execução de uma rotina de verdade (paleta ou `--routine`) **não** foi vista: não abri o app na sua tela.

## Etapa 59 — Histórico do Foco: minutos por dia e sequência

- ✅ **Minutos por dia:** cada sessão de foco concluída soma os minutos do dia em `%AppData%\TzOrbity\focus-history.json` (chave `yyyy-MM-dd`). Pular a fase não grava; a pausa longa não conta.
- ✅ **Sequência e semana:** `FocusLog` calcula os dias seguidos com foco (um dia ainda sem sessão não corta a marca de ontem) e os minutos da semana, de segunda até hoje. A conta é pura e o arquivo guarda só um ano de dias.
- ✅ **Linha no cartão do Pomodoro:** "Hoje 50 min · semana 60 min · 3 dias seguidos"; sem nada ainda, "Sem sessões ainda".
- ✅ **Revisão (olhos novos):** a classe `FocusHistory` era um embrulho do `JsonStore` com um evento que ninguém ouvia; saiu, e o `FocusService` usa `JsonStore<FocusLog>` direto. Também saiu o `Math.Max(1, …)` (o `Add` já ignora valor não positivo) e o comentário do `Prune` que dizia 400 chaves.
- ⚠️ **Verificado:** `dotnet build` 0 erros, **263/263** testes (11 do histórico, incluindo o teto de 24 h por dia); render da página Foco com a linha no pé do cartão. Uma sessão real até o fim **não** foi corrida no app, então a gravação em disco não foi vista acontecendo.

## Etapa 71 — 4.0.0: consolidação visual, estabilidade e identidade

- ✅ **Identidade:** `<Version>` do csproj em **4.0.0**, com metadados do executável (`Product`/`AssemblyTitle` "TzOrbity", `Description` "Dynamic Island para Windows", `Company` "Thigas", `Copyright`). A sidebar das Configurações mostra "Configurações · 4.0.0" e o Diagnóstico ganhou a seção **Sobre** (versão + data da build, nome do app, "Abrir página do projeto"). O título da janela e o ícone (`Assets/TzOrbity.ico` e `icon-256.png`) já eram os definitivos e não mudaram.
- ✅ **Cabeçalho de página padrão no Espelho e no Ditado:** as duas únicas páginas fora do `K.PageHead` das demais agora abrem com ícone + título ("Espelho", "Ditado"), no mesmo tamanho, peso e margem de Sistema/Arquivos/Inbox. No Espelho o cabeçalho em caixa alta dentro da coluna direita saiu; no Ditado a linha do microfone + status desceu para a segunda linha.
- ✅ **Lente da barra no harness:** o `--shot` (que não usa `RenderOnly`) fotografava com o destaque na página anterior ou em nenhum ícone — a animação da lente não tinha quadro para assentar antes do PNG. `ShotPage` agora chama `MoveDot(true)` (salto direto + pintura dos ícones) e, em `RenderOnly`, o `MoveDot` também assenta. Conferido por PNG a 125%: Foco → ícone do timer, Prateleira → prancheta, Espelho → câmera, Ditado → microfone.
- ✅ **Estabilidade (`--soak [N]`):** novo harness offscreen que repete a volta completa pela ilha — 13 páginas, recolhido/expandido/banner, 2 estilos e 3 temas por rodada, 3 rodadas por padrão — e compara handles GDI/USER, heap gerenciado depois do GC e erros contra a amostra depois do aquecimento. Régua pura `Core/Soak.cs` (folga de 8 handles e 8 MB) com 7 testes. Roda no CI depois do smoke. Medido nesta máquina: aquecimento GDI 20 / USER 27 / heap 5,3 MB; rodadas 1–3: GDI 0 · USER +1 · heap 0,0 / +0,1 / −0,2 MB · erros +0.
- ✅ **`release.ps1` com BOM de volta:** o arquivo estava UTF-8 sem BOM (o diff em andamento tinha perdido o BOM que a Etapa 55 corrigiu para o PowerShell 5.1); as mensagens em pt-BR voltam a sair legíveis no shell antigo.
- ✅ **Dependências:** `dotnet list package --vulnerable --include-transitive` = nenhum pacote vulnerável; NAudio 2.2.1, System.Management 8.0.0 e Velopack 1.2.161. Registrado em `docs/SEGURANCA.md`, junto do aviso de que há versões maiores (NAudio 3.4.0, System.Management 11.0.1) não adotadas nesta linha.
- ✅ **Verificado:** build Release 0 erros/0 avisos, **683/683** testes, `--soak` ok (3 rodadas), `--smoke` 4/4, `--fixture` nas 4 DPIs, `--matrix` 8 PNGs ok, `--doctor` ok, `--bench 10 --no-media --gate` (recolhido 0,0% / 135 MB / 0 quadros) e `--bench 10 --expanded --no-media --gate` (0,2% / 227 MB / abertura p95 15,4 ms / 0 quadros) = GATE ok. Renders a 125%: Foco, Prateleira, Espelho, Ditado e Configurações → Diagnóstico (Sobre) conferidos a olho.
- ⚠️ **Não verificado:** o botão "Abrir página do projeto" não foi clicado; o `--soak` não exercita a captura real do vidro nem a janela de Configurações (são caminhos de tela aberta); 8/24 h de uso contínuo e multi-monitor seguem sem medição.

## Etapa 72 — Fase 11: um módulo defeituoso não derruba a ilha (11.3)

- ✅ **Isolamento (`Core/Isolate.cs`):** `Isolate.Run(módulo, ação)` executa o passo de um módulo e devolve `false` em vez de propagar a exceção. A falha continua registrada: o log recebe a linha com o nome do módulo e a exceção original, e o `Diagnostics.Record` conta o erro como antes.
- ✅ **Início dos serviços (`Services/Svc.cs`):** cada serviço essencial (bateria, áudio, arquivos, prateleira, notificações, água, tarefas, economia, mídia) inicia dentro de um `Isolate.Run`. Antes, uma exceção em um deles (ou no construtor preguiçoso do `Svc`) abortava `Svc.Start()` e a janela nem chegava a abrir; agora os demais sobem e a ilha aparece. O início secundário e o tique usam o mesmo isolamento.
- ✅ **Páginas (`Ui/IslandWindow.cs`):** `GetPage` isola o construtor de cada página. A página que lança fica fora (`_failedPages` evita repetir a tentativa) e o usuário recebe um aviso único ("Módulo indisponível") com o caminho do Diagnóstico; as outras páginas e a barra continuam funcionando. `Shown`/`Hidden` de todas as páginas passam por `PageShown`/`PageHidden` (também no recolher, nos convidados e no fechar), então uma página que lance ao mostrar ou esconder não interrompe a troca de aba nem o recolhimento.
- ✅ **Testes:** 5 casos novos em `Tests` (ação que passa, exceção que não propaga, contagem no Diagnóstico, assinatura preservada, ação seguinte roda) — **843/843**.
- ⚠️ **Não verificado em execução:** o caminho de falha real (uma página lançando no construtor) não foi provocado; foi coberto por build, testes do helper e pelos harnesses normais. `--soak 2 --defaults --burst` (GDI 0, USER 0, heap +0,4 MB, 0 erros) e `--pages` (todas as páginas abrem, escondem e reabrem) rodaram sem erro.

## Etapa 73 — Versão 4.1.0 (Prateleira, Início, páginas e isolamento)

- ✅ **Versão 4.1.0 no `TzOrbity.csproj`** e Release publicado com o `release.ps1` (fixture do Início conferido antes de empacotar, feed conferido pela versão).
- ✅ Entram nesta versão o novo visual da Prateleira e do Início, os serviços secundários após o primeiro quadro, o harness `--pages`, o isolamento de falhas por módulo (Etapa 72) e ajustes de vidro, animação e cartões.

## Etapa 74 — Fase 11.1: corrida longa (`--endurance`)

- ✅ **Plano:** medir 1 h, 4 h e 8 h de execução em sequência, amostrando CPU, RAM privada, heap, GDI/USER, threads e erros; em repouso, exigir 0 quadros e 0 consumidores do `MotionHost` (olhos e mídia desligados no harness para piscadas e espectro não contarem), com uma rajada curta a cada 5 min (abrir, trocar páginas, recolher) para exercitar transições e páginas.
- ✅ **Harness (`App.xaml.cs`, `--endurance <horas> [--every] [--activity] [--out]`):** ilha offscreen (`RenderOnly`, `StressTransitions`) com serviços de fundo em sessão efêmera; amostra a cada 30 s, grava CSV ao lado do relatório e fecha com `Core/Endurance.cs` (GDI/USER +8, heap +8 MB, RAM +24 MB, threads +8, erros 0; repouso com 0 quadros/consumidores e CPU média ≤ 0,5%).
- ✅ **Régua testada:** `EnduranceTests` (9 casos) em `Tests`; build Release 0 avisos/0 erros e a suíte completa de `Tests` passa.
- ✅ **Corrida curta de validação (0,004 h, ~14 s, atividade aos 5 s):** exit 0, GDI 0 · USER 0 · heap +0,1 MB · RAM −4,3 MB · threads 0 · erros +0 · repouso com 0 quadros, nenhum consumidor e CPU média 0,41%. Achou e corrigiu um defeito do próprio harness: quadros/CPU da rajada entravam na amostra de repouso; agora ele espera `MotionHost.Running` parar e zera a contagem/base de CPU antes de voltar a amostrar.
- ✅ **Corridas de 1 h e 4 h (21/12/2026, harness anterior à correção):** terminaram com recursos estáveis — 1 h (109 amostras + base): GDI 0 · USER +1 · heap +0,7 MB · RAM −8,6 MB · threads 0 · erros 0 · CPU em repouso 0,01% média / 0,06% pico · pico 213,8 MB; 4 h (433 amostras + base): GDI 0 · USER +1 · heap +2,2 MB · RAM +1,5 MB · threads 0 · erros 0 · CPU 0,01% / 0,05% · pico 229,8 MB. O exit code foi 1 só por uma única amostra de repouso no fim (175 quadros aos 3601 s; 74 aos 14401 s).
- ✅ **Causa do falso positivo e correção:** não era vazamento. O `WaterTracker` dispara o banner legítimo "Hora de beber água" a cada 60 min, e o banner anima por alguns segundos; nas demais horas a rajada de atividade mascarava os quadros, mas no fim da corrida caía na amostra de repouso. `RunEndurance` agora desliga os lembretes de água (`Svc.Water.SetReminders(false)`) e os alertas de bateria (`Svc.Battery.AlertsEnabled = false`) na sessão efêmera e o cabeçalho diz "olhos, mídia, lembretes de água e alertas de bateria desligados"; a régua de `Core/Endurance.cs` não mudou. CSVs preservados em `tmp/endurance-{1,4}h.csv`.
- ⚠️ **8 h (1ª tentativa):** interrompida externamente aos 2 h 07 min (7652 s, 230 amostras + base), sem relatório final, crash, dump WER ou evento de energia no log do Windows; recursos estáveis até então (GDI 0 · USER 20–22 · heap 3,1–4,4 MB · pico 226,3 MB · threads 21 · erros 0 · CPU 0,01% / 0,05% · 0 quadros em repouso). Provavelmente caiu junto com a árvore de processos que a lançou. **Ainda não há corrida de 8 h concluída.**
- 🟡 **Relançamento (22/12/2026):** 1 h e 8 h rodadas em segundo plano com o harness corrigido, numa cópia do build em `bin/endurance-run` para não travar `bin/check`. A 1 h terminou às 12:59:04 com exit 1: recursos estáveis (GDI +6 · USER +11 · heap +0,4 MB · RAM −10,9 MB · threads 0 · erros 0 · repouso com 109 amostras, 0 quadros, nenhum consumidor e CPU média 0,02%), mas o USER passou do limite de +8. A de 8 h começou às 12:59:04 e segue em andamento; acompanhe em `tmp/endurance-status-r2.txt` e `tmp/endurance-{1,8}h-r2.*`.
- ⚠️ **Limites:** `RenderOnly` não exercita o vidro ao vivo, a bandeja, arquivos/notificações/área de transferência nem mouse/teclado reais; os serviços rodam em sessão efêmera (não gravam ajustes, e Arquivos/Notificações/Clipboard, Clima, Calendário, Agentes e Atualizações não iniciam; a mídia é suprimida). Lembretes de água e alertas de bateria ficam desligados no harness para banners legítimos não contaminarem o repouso.

## Etapa 75 — Fase 11.2: estresse ampliado (`--soak --stress`)

- ✅ **Bloco de estresse no `--soak --stress`:** 1000 inversões em voo (12 ms entre cada; assenta e confere o estado a cada 100), 80 avisos simultâneos (banner, caixa limitada a 200 itens, sons desligados no harness) mais 20 retidos em Não perturbar e entregues em resumo, 3 voltas de trocas rápidas por todas as 12 abas, 30 mudanças consecutivas de aparência (estilo, tema, animação, intensidade e cor, com inversões no meio) e 10 ciclos de suspensão/retomada simulada (`IslandWindow.StressAsleep` → `SetAsleep` + ocultar/mostrar + troca de aba). Compara GDI/USER, heap e erros contra a linha de base com a régua do `--soak`.
- ✅ **Verificado:** build Release 0 avisos/0 erros em `bin/check11` (o `bin/check` estava em uso pela corrida longa); `--soak 2 --defaults --burst --stress` exit 0 — rodadas GDI 0 · USER 0 · heap +0,1/+0,4 MB · erros 0; pós-estresse GDI 0 · USER +2 · heap +4,3 MB · erros 0 · privada 288,5 MB; caixa com 100 itens; a suíte completa de `Tests` passa.
- ✅ **No CI (22/12/2026):** etapa `--soak 2 --stress --defaults` offscreen adicionada ao `.github/workflows/windows.yml`. Uma execução fora do CI acusou GDI +36 de forma intermitente: o Mixer (primeira abertura) inicializa a lista de ícones do shell, handles GDI/USER únicos do processo, e isso podia cair depois da linha de base. O soak agora faz o priming do Mixer (`Svc.Mixer.Refresh(devices: true)`, até 3 tentativas, mais `Svc.Mixer.WarmShellIcons()` para inicializar a lista de ícones do shell mesmo sem sessão de áudio ativa) depois do aquecimento e antes da linha de base; **8/8** execuções com `--defaults` (`tmp/soak-fix-1..4.txt`, `tmp/soak-warm-1..3.txt` e `tmp/soak-fase11-final.txt`) passaram com base estável (GDI 54 / USER 25), rodadas GDI 0 · USER 0 · heap −0,2–+1,5 MB · erros 0 e pós-estresse GDI 0 · USER +3 a +4 · heap +2,6–+4,2 MB · erros 0 · privada 263,6–286,5 MB. A mesma execução sem `--defaults` (`tmp/soak-stress-sem-defaults.txt`, depois do `WarmShellIcons`) passou com base 54/25 e pós-estresse USER +4 · heap +0,3 MB · privada 281,9 MB; o bloco de avisos força banners ligados/DND desligado e limpa a caixa, então funciona sem depender do perfil.
- ⚠️ **Limites:** suspensão/retomada é simulada (`SetAsleep` + visibilidade), não o evento real de energia; o bloco roda offscreen (`RenderOnly`), sem vidro ao vivo; a RAM privada não tem gate no soak (só handles, heap e erros). O CI remoto ainda não executou os passos novos.
- 🟡 **Fase 11.1:** ver Etapa 74 — a 1 h relançada terminou com USER +11 (exit 1); a de 8 h começou às 12:59:04 e segue em andamento.

## Etapa 76 — Fase 11.3: falha real, recuperação e diagnóstico WPF

- ✅ **Harness `--fault` (`App.xaml.cs`, `Ui/IslandWindow.cs`):** injeta uma exceção real no construtor da página `media` (`IslandWindow.FaultPage` dentro de `Make`), sem `try/catch` em volta de `ShowPage`, e verifica na execução real (`RenderOnly`): a ilha continua aberta e em `home`; há um único aviso `Módulo indisponível` no Inbox com o nome do módulo; `Diagnostics.Errors` sobe 1 e a assinatura contém `página media` e `falha simulada`; a segunda tentativa não repete aviso nem erro; `focus` abre depois da falha sem novo erro. Saída observada: exit 0 nas 6 verificações. A etapa `--fault --defaults` entrou no CI.
- ✅ **Diagnóstico e recuperação:** `TaskScheduler.UnobservedTaskException` registra e marca como observada; `Hub.Notify` fica protegido por `try/catch` (não derruba o chamador se `Application.Current`/Dispatcher sumir) e o aviso dentro de `GetPage` também; `Settings.Apply` isola cada assinante de `Changed`/`ChangedKind` (um que lança não impede os demais); `AtomicFile.Reset()` limpa as marcas estáticas ao trocar de `DataDir` e falhas de reparo pelo `.bak` ficam explícitas no log; `BootGuard` grava o estado por troca atômica (`*.tmp` + `File.Move`) e `AppDomain.UnhandledException` só anota a causa quando `IsTerminating`; `OnExit` para o timer de abertura, desinscreve handlers estáticos (`SystemEvents`, `Settings.Changed`, `Diagnostics.Recurring`) e protege cada passo do encerramento.
- ✅ **Testes e harnesses:** novos `NotifyFailureTests`, `SettingsSubscriberTests`, casos de `AtomicFile.Reset`, `BootGuard` (temporário órfão e concorrência) e `SettingsMigrationTests`. Suíte completa de `Tests` passa; build Release 0 avisos/0 erros; `--smoke` exit 0 (4 casos); `--fault --defaults` exit 0 (6 verificações); `--soak 2 --defaults --stress` exit 0.
- ⚠️ **Limites:** a falha em `Shown`/`Hidden` ficou coberta pela Etapa 80 (isolada e logada, sem marcar a página como indisponível); `DispatcherUnhandledException` segue engolindo exceções de UI durante o encerramento; o evento real de suspensão/retomada do Windows não foi testado; o bloco de estresse continua offscreen.

## Etapa 77 — Fase 11.4: auditoria pré-lançamento

- ✅ **Código morto/fontes:** removidos `Fonts/Manrope.ttf` e `Fonts/LICENSE-Manrope.txt` (não referenciados; `K.Font` é Inter estática), a entrada `<None Include="Fonts\LICENSE-Manrope.txt">` do csproj, o alias sem uso `K.DisplayFont` e comentários que ainda diziam "Manrope" em `UiKit`/`FocusKit`; `docs/DESENVOLVIMENTO.md` atualizado. Sem mudança de render esperada (a fonte ativa não mudou), conferido com o build Release e os harnesses visuais.
- ✅ **Migrações de `settings.json`:** `SettingsMigrationTests` cobre o pipeline real (`Settings.Load`/`Reset`) com v0→atual, v1/v2→v3, v3→v4 e normalização `<7` para 620×290, v4/v5/v6→v7, `ManualSize`, piso de 86%, `Monitor`, `NavOrder`/`HomeOrder`/`CardOrder["home"]`, `RepairMedia`, modo seguro (`settings.bad.json`) e `Reset()`. O passo `<4` sobe para 430 px e troca para Flutuante, mas o `<7>` logo depois normaliza para 620×290 quando `!ManualSize`; o teste afirma o resultado real final.
- ✅ **Dependências:** `dotnet list package --vulnerable --include-transitive` (22/12/2026) não aponta nenhum pacote vulnerável. Pacotes diretos seguem NAudio 2.2.1, System.Management 8.0.0 e Velopack 1.2.161; as versões maiores (NAudio 3.x, System.Management 11.x) continuam adiadas como decisão à parte.
- ✅ **Documentação:** `docs/VELOPACK.md` alinhado ao `<Version>` 4.1.0 e com o status explícito de que instalação/atualização/rollback da linha 4.x em máquina limpa ainda não foi testado; `docs/SEGURANCA.md` registra que a assinatura de código segue pendente, sem prazo nem decisão; `docs/DISTRIBUICAO.md` registra o estado Velopack 4.1.0/MSIX não iniciado; `docs/PERF.md` recebeu os resultados das corridas longas e do estresse.
- ❌ **Pendências abertas:** teste real de instalação/atualização/rollback Velopack da linha 4.x em máquina limpa (precisa de máquina/conta limpa); instalador e executável continuam sem assinatura (lacuna conhecida); `installer.iss` legado mantido na raiz (decisão do dono); `AGENTS.md` continua não rastreado e fora do `.gitignore` (decisão do dono ao commitar). Nenhum commit, tag ou Release foi feito.

## Etapa 78 — Versão 4.2.0 (corrida longa, estresse e resiliência)

- ✅ **Versão 4.2.0 no `TzOrbity.csproj`** e Release publicado com o `release.ps1` (fixture do Início conferido antes de empacotar, feed conferido pela versão).
- ✅ Entram nesta versão as Fases 11.1 a 11.4 (Etapas 74–77): `--endurance`, `--soak --stress` com priming do Mixer e bloco de avisos hermético, `--fault`, isolamento de falhas em notificações/ajustes/encerramento, remoção da fonte Manrope morta e auditoria de documentação e dependências.
- ✅ `AGENTS.md` local passou para o `.gitignore`.

## Etapa 79 — Correção: CI sem saída de áudio

- ✅ **Causa:** no runner do GitHub Actions não há dispositivo de áudio; `GetDefaultAudioEndpoint` lança `COMException 0x80070490` (elemento não encontrado), que `MixerService.Refresh` registrava no Diagnóstico como erro. O `--soak` reprovava na linha de base com "1 erro(s) no aquecimento" e os passos seguintes do CI (`--stress`, `--fault`, matriz e fixtures) não rodavam.
- ✅ **Correção:** `MixerService.NoAudioEndpoint` reconhece E_NOTFOUND como ausência normal de saída de áudio; `Refresh` continua limpando o estado e lendo as saídas, mas não registra esse caso no Diagnóstico. Outras exceções continuam registradas uma vez.
- ✅ **Verificado:** `MixerTests` (2 casos novos) na suíte, sem falhas; build Release 0 avisos/0 erros; `--soak` local exit 0 (aquecimento com erros 0; rodadas GDI 0 · USER 0 · erros +0). CI remoto verde no commit `c509aa0` (run 51117835196): `--soak`, `--stress`, `--fault`, matriz e fixtures passaram.

## Etapa 80 — `--fault` cobre `Shown` e `Hidden`

- ✅ **Instrumentação (`Ui/IslandWindow.cs`):** além de `FaultPage` (construtor), `FaultPhase` escolhe `"ctor"`, `"shown"` ou `"hidden"`; o auxiliar `Fault` compara id normalizado (`NavId`) e fase e lança a exceção. `PageShown`/`PageHidden` recebem o id da página e injetam a falha dentro do `Isolate.Run`, então a exceção é isolada e registrada como antes (`"FocusPage (mostrar)"` / `"FocusPage (ocultar)"`). A página não fica marcada como indisponível e volta a abrir quando a falha é desligada.
- ✅ **Harness (`App.xaml.cs`, `--fault`):** novos cenários de falha em `Shown` e em `Hidden` na página `focus` — a ilha continua aberta, a troca de aba chega ao destino, não há aviso novo de módulo indisponível, o Diagnóstico sobe 1 por fase com a assinatura certa e `focus` volta a abrir depois. `--fault --defaults` local: exit 0 nas 11 verificações.
- ✅ **Testes (`Tests/Program.cs`):** `FaultTests` com página falsa cobre injeção por fase em `PageShown`/`PageHidden`, fase diferente não injeta, outra página não recebe a falha e sem falha configurada as fases rodam. Build Release 0 avisos/0 erros; suíte completa de `Tests` passa. Documentação de `docs/DESENVOLVIMENTO.md` atualizada.

## Etapa 81 — Abertura com cometa (opção "Cometa ao abrir")

- ✅ **Tokens (`Core/Motion/Tz.cs`):** `Tz.Comet` (voo 0,75 s, potência do giro, laço de largura/altura fixas 360×150 DIP — não usa a largura escolhida pelo usuário — cisalhado 0,32 para o caimento diagonal, entrada, núcleo/brilho/rastro/faísca, escala inicial 0,5) e `Tz.Springs.Comet` (240/15,5, sobra ~16%).
- ✅ **Curva testável (`Core/Motion/CometIntro.cs`):** `Sample` (0→1) sai do centro do topo, dá 360° numa elipse cisalhada (diagonal, sempre abaixo do topo) em volta da ilha com aceleração `t^1,35` e volta ao ponto de batida; `Orbit`/`Fit` encolhem o laço só se a tela não comportar; `Spark` (anel cresce, opacidade some); `Duration`/`RadiusScale`/`IslandFrom`/`IslandSpring` escalam por `MotionIntensity`; `Allowed` centraliza as regras (opção ligada, `Animate`, visível, fora de offscreen/efêmero, uma vez por execução).
- ✅ **Opção (`Core/Core.cs`, `Ui/SettingsWindow.cs`):** `AppSettings.CometIntro = true`, chave "Cometa ao abrir" e botão "Pré-visualizar cometa" em Configurações → Efeitos e Fluidez (`Settings.RequestCometPreview` → `IslandWindow.PreviewCometIntro`, que recolhe a ilha e toca o cometa na hora, mesmo com a opção desligada, quantas vezes quiser); a nota explica o laço inclinado e respeita Reduzir movimento/animações desligadas.
- ✅ **Pré-visualização (`Ui/IslandWindow.cs`, `Ui/CometIntroWindow.cs`):** o botão não gasta `_cometPlayed` nem muda a opção; `force` na janela do cometa só dispensa o teste de `CometIntro`, mas ainda respeita `Animations` e Reduzir movimento.
- ✅ **Janela do cometa (`Ui/CometIntroWindow.cs`):** janela transparente, topmost, sem ativação e click-through (`WS_EX_TRANSPARENT | TOOLWINDOW | NOACTIVATE`) cobrindo a área útil do monitor da ilha; elementos criados uma vez (brilho, núcleo, 7 pontos de rastro, anel da faísca) e movidos só por transforms; consome o relógio único via `MotionHost` (`IFrameSink`), cancela se a opção/animações mudarem no meio e fecha ao fim da faísca.
- ✅ **Ilha (`Ui/IslandWindow.cs`):** na abertura real (fora de `RenderOnly`/`Ephemeral`, uma vez por processo) a pílula fica com opacidade 0; o cometa toca e, na batida, a ilha aparece com escala `IslandFrom` → 1 na mola `CometIntro.IslandSpring` e fade curto. Abrir, esconder ou fechar antes da batida cancela e mostra a ilha direto. Em Reduzir movimento, animações desligadas, modo jogo silencioso ou opção desligada, nada toca: a ilha aparece como antes.
- ✅ **Reversão fácil:** apagar `Core/Motion/CometIntro.cs` e `Ui/CometIntroWindow.cs`, a região "Cometa ao abrir" de `IslandWindow.cs` (mais a linha `StartCometIntro()` no `Loaded` e `_introScale`/`_introOn`/`_cometPlayed`), `CometIntro` em `AppSettings`/`SettingsWindow` e `Tz.Comet`/`Tz.Springs.Comet`; o resto do app não depende disso.
- ✅ **Testes (`Tests/Program.cs`):** `CometTests` cobre saída/volta ao ponto de batida, 360° na elipse inclinada (direita/baixo/esquerda), largura fixa independente do tamanho da tela, encolhimento em tela pequena, diagonal, limites da área, escala de entrada, duração/laço/mola por intensidade, faísca, padrão da opção e bloqueios (opção, animações, Reduzir movimento, harness/efêmero/segunda vez/oculta).
- ⚠️ **Não verificado:** o caminho offscreen ignora o cometa; `--bench --expanded --gate` não foi rodado depois da mudança. O voo na tela foi conferido em capturas de tela da abertura real (cometa sai do topo, contorna a ilha na diagonal e bate no centro; a ilha aparece com a mola).

## Etapa 82 — Correções do cometa e do aviso de fechamento inesperado

- ✅ **Cometa parado no topo (`Core/Motion/CometIntro.cs`):** o `Fit` antigo exigia que o laço ficasse inteiro abaixo de `top`; com a ilha colada no topo (`top = 0`) ele encolhia o laço para zero e o cometa ficava parado no ponto de batida. O laço agora é uma elipse cisalhada (`Tz.Comet.Skew`), sempre abaixo do topo e sem depender da margem superior; o `Fit` só encolhe pela largura e pela altura disponível.
- ✅ **Aviso repetido "O app fechou inesperadamente" (`Core/BootGuard.cs`):** o aviso só aparece quando a sessão anterior deixou uma causa registrada (`AppDomain.UnhandledException` terminante, via `NoteFail`). Processo encerrado à força (terminal, Gerenciador de Tarefas, reinícios de teste) não gera mais aviso; o modo seguro por duas aberturas curtas segue igual. Testes do `BootGuard` atualizados.
- ✅ **Piscar no canto superior esquerdo (`Ui/CometIntroWindow.cs`):** a janela do cometa já nasce com os elementos invisíveis e no ponto de saída (primeiro quadro aplicado antes de mostrar), então nada aparece no canto antes de o voo começar.
- ✅ **Pré-visualizar cometa:** botão nas Configurações toca o cometa na hora (já descrito na Etapa 81) e agora funciona com o trajeto corrigido.

## Etapa 83 — Descolar e grudar ao arrastar (modo Clássico)

- ✅ **Física testável (`Core/Motion/EdgeBond.cs`, `Tz.Bond`, `Tz.Springs.Bond*`):** pescoço entre a ilha e a borda de cima da tela que afina com a distância, rompe em 44 DIP, recolhe as pontas e só volta a ligar em 12 DIP, abrindo do centro para os lados.
- ✅ **Desenho (`Ui/EdgeNeckWindow.cs`):** janela pequena colada no topo do monitor que segue a ilha, transparente ao mouse, sem ativação e logo abaixo da ilha; a cor vem do vidro da própria ilha, lida uma vez por gesto. Só aparece durante o movimento.
- ✅ **Gesto (`Ui/IslandWindow.Bond.cs`):** o arraste segue sendo `DragMove`. Solta com o pescoço inteiro, a ilha volta à borda por mola e grava a posição ao chegar; depois de romper, fica onde caiu.
- ✅ **Silhueta solta (`Core/Motion.cs`):** longe da borda o Clássico perde os ombros do notch e vira cartão de cantos redondos, também na região de clique.
- ✅ **Limites:** não roda no Flutuante (nunca encosta na borda) nem com animações desligadas ou Reduzir movimento; nesses dois casos o canto redondo ainda é aplicado ao soltar. O arraste depende de "Permitir arrastar para reposicionar".
- ✅ **Harness:** `--shot <pasta> --bond [--open]` repete o gesto sem mouse, sobre um fundo liso, grava quadros da tela e o custo por quadro, e confere esconder e recentralizar no meio do movimento.
- ⚠️ **Não verificado:** o gesto com o mouse de verdade e a passagem entre dois monitores.

## Etapa 84 — Nova abertura com cometa: órbita e eclipse

Substitui o desenho e a física das Etapas 81 e 82; a opção, o botão de pré-visualizar e as regras de quando toca são as mesmas.

- ✅ **Física (`Core/Motion/CometIntro.cs`, `Tz.Comet`):** voo de 1,3 s em que o cometa sai rápido, desacelera no ponto mais distante e volta como estilingue, com profundidade (maior embaixo, menor junto da ilha). A poeira se solta da cauda e, no fim do voo, é sugada para o ponto de batida. Depois da batida, 1 s de clarão, onda, faíscas com arrasto e luz correndo pelo contorno. Tudo é função pura do tempo.
- ✅ **Desenho (`Ui/CometStage.cs`):** fita contínua que vai do branco ao acento, céu e violeta, com pincéis e canetas congelados. O brilho usa a versão viva dos mesmos tons, para aparecer também em papel de parede claro. Acentos quentes passam pelo violeta antes do azul.
- ✅ **Janela (`Ui/CometIntroWindow.cs`):** cobre só o alcance da animação (cerca de 638×280 DIP), não mais o monitor inteiro, e fica logo abaixo da ilha: a luz vaza por trás dela, como um eclipse.
- ✅ **Ilha (`Ui/IslandWindow.cs`):** nasce achatada do ponto de batida e se estica: só a largura quica. A região de clique ganha a folga exata do quique (`CometIntro.Overshoot`) na batida e volta ao normal quando a mola assenta; antes o Windows cortava as pontas. Abrir, arrastar ou reposicionar a ilha encerra o brilho.
- ✅ **Harness:** `--shot <pasta> --comet [--intensity discreet|natural|expressive] [--accent <id>] [--style classic]` grava os quadros e uma folha por fundo (escuro e claro), sem abrir janela. `--comet --live` toca na tela sobre um fundo liso, mede os quadros e confere janela única, esconder no meio do voo e relógio livre ao fim.
- ✅ **Medido (`--comet --live`, monitor de 143 Hz):** quadro p50 7,2 ms e p95 13,9 ms, trabalho p95 0,16 ms, 3 quadros longos em 292. As manchas de luz pequenas são texturas geradas uma vez; com degradê radial a mediana era 13,4 ms.
- ⚠️ **Não verificado:** segundo monitor com outro DPI, bloqueio de sessão no meio do voo e arrastar a ilha com o mouse durante a animação.

## Etapa 85 — Olhos malvados: um rosto redondo que segue o cursor e assiste ao cometa

Os olhos voltam a ser os malvados (lâminas brancas inclinadas, com sobrancelha pesada), retocados e presos a uma esfera. A ideia e a física do rosto esférico vêm do componente "Eye tracker", de Bencho (React, distribuído como MIT), adaptadas para WPF; as opções e a frequência das expressões são as mesmas.

- ✅ **Física (`Core/Motion/EyeBall.cs`, `Tz.Eyes`, `Tz.Springs.Gaze`):** cada olho é um contorno de três Béziers (sobrancelha descendo para o nariz, barriga funda, ponta de fora virada para cima), e um único olhar gira o rosto: o contorno é projetado ponto a ponto na esfera, então o olho perto da borda encurta e afina e o par inclina nas diagonais. O giro é limitado para os dois olhos aparecerem sempre e nenhum perder a inclinação. Aberto, fechado, arregalado e risada têm os pontos na mesma ordem, e a passagem é a média deles.
- ✅ **Desenho (`Ui/BlinkEyes.cs`):** `EyeInk` reescreve os pontos de duas geometrias fixas e serve à ilha e à bolinha do cometa. Um traço branco de junta redonda arredonda as pontas, e o mesmo contorno riscado em cinco larguras na cor de acento forma a brasa em volta da lâmina. A risada é malvada: a pálpebra de baixo sobe, a sobrancelha continua inclinada e a cara treme de leve.
- ✅ **Ilha (`Ui/IslandWindow.Eyes.cs`):** aberta, o olhar segue o cursor também na vertical (os olhos usam a folga em volta da faixa de 12 DIP, `BlinkEyes.Overhang`) e pisca sozinho a cada 2,6 a 6 s, por até 12 s depois do último movimento do olhar (abrir a ilha conta); com o cursor parado não há mais quadros. Recolhida, a curiosidade também olha para cima e para baixo.
- ✅ **Cometa (`Ui/CometStage.cs`, `CometIntro.Watcher`, `EyeMood.Wake`):** uma bolinha com os mesmos olhos acorda, acompanha a volta, arregala quando o cometa vem e fecha os olhos na batida. A ilha nasce dela, abre os olhos, confere os dois lados, ri e devolve o lugar ao relógio. Com agenda, download ou aviso ocupando a pílula na hora da batida, a ilha não faz o despertar. Com os olhos desligados o cometa toca como antes.
- ✅ **Harness:** `--shot <pasta> --eyes [--scale N]` grava `folha-olhos.png` com olhares, aberturas e expressões; estados novos `eyes-curious`, `eyes-wake` e `expanded-look`; `--comet` aceita `--no-eyes`. `--comet --live` espera o despertar terminar antes da volta seguinte e mede cometa e despertar em separado.
- ✅ **Medido (monitor de 143 Hz):** em rodadas alternadas, cometa com olhos p50 7,2 a 7,3 ms e p95 13,6 a 14,5 ms, sem olhos p50 7,1 a 7,4 e p95 13,6 a 14,6; `--bench 10 --no-media --gate` ok, com 0 quadros em repouso na recolhida; aberta, só as piscadas dos primeiros 12 s e depois 0.
- ⚠️ **Não verificado:** seguir o cursor com o mouse de verdade, segundo monitor com outro DPI e bloqueio de sessão durante o despertar.

## Etapa 86 — Água nos timers: um tanque só, visto pelas barras

As barras de cinco minutos do Timer e do Pomodoro mostravam só a duração escolhida, cada uma com a sua onda. Agora são janelas de um mesmo tanque, e a água sobe com o tempo que passa.

- ✅ **Física (`Core/Motion/WaterTank.cs`, `Tz.Water`):** nível que muda quando a frente de água passa, ondulação que anda pelo tanque, bate nas paredes e volta (o volume se conserva) e mar de fundo enquanto o tempo corre. Passo fixo de 1/240 s: a onda é a mesma em qualquer taxa de quadros. Sem alocação no passo.
- ✅ **Timer e Pomodoro (`Ui/Pages/TimerWater.cs`, `FocusPage.Fill`):** parado, as barras cheias são a duração escolhida, e mudar inunda ou esvazia em sequência. Ao iniciar, a água escoa e volta a subir com o tempo decorrido; pausar alisa a superfície e zera os quadros. Substitui `TimerBar` e `WaveFill`.
- ✅ **Copo da aba Água (`Ui/Pages/WaterSurface.cs`):** mesma física num tanque estreito, com respingo ao beber. Passa a respeitar também o corte de animações do modo jogo.
- ✅ **Corrigido:** temporizador iniciado pelo comando rápido ou por `--timer` não ligava o tique do serviço, então não atualizava nem avisava o fim (`FocusService.TimerStart`/`TimerPause`).
- ✅ **Harness:** `--shot <pasta> --waves` grava `folha-ondas.png`; `--elapsed N` adianta o relógio de `--live-*`; `--bench N --expanded --live-pomo` mede a página Foco com o Pomodoro andando.
- ✅ **Medido:** Pomodoro andando à vista, 30 quadros/s só do mar de fundo, CPU 0,5%, trabalho p95 0,02 ms, 1,3 MB/s alocados (era 2,8 com o recorte em grupo). Parado, 0 quadros, recolhida e aberta.
- ⚠️ **Não verificado:** clique e rolagem com o mouse de verdade, modo economia ligando no meio e um Pomodoro inteiro até o fim. O cartão do Início continua com o anel.

## Etapa 87 — A borda da ilha conta o tempo, e as barras viram parte dela

Com um relógio correndo, a pílula recolhida mostrava um anel pequeno à direita. Agora o tempo fica pequeno no canto esquerdo e a própria borda da ilha é o mostrador.

- ✅ **Borda do tempo (`Ui/EdgeTimer.cs`, `Core/Motion/EdgePath.cs`, `Tz.Edge`):** luz laranja que percorre a silhueta com o tempo decorrido de Timer e Pomodoro e fecha no fim; no Cronômetro, uma volta por minuto. Acende com uma luz que dá a volta, a volta completa do Cronômetro apaga aos poucos e o fim natural vira um clarão sobre o balão. Segue o recorte nos dois estilos. Com mídia, capa e espectro passam para a direita.
- ✅ **Barra de seções (`Ui/NavDrop.cs`, `Ui/RailLight.cs`):** mesmo material da ilha (foto desfocada, tint, reflexo, grão e bordas) no lugar do painel cinza. O destaque é uma gota que se estica até a seção nova, com a borda da barra acesa ao lado dela. Ao abrir, a barra nasce da lateral da ilha, a luz dá uma volta e os ícones acendem a partir do ativo.
- ✅ **Barra lateral dos Ajustes:** a mesma gota, a mesma luz e o material da ilha.
- ✅ **Harness:** `--shot <pasta> --edges` grava `folha-borda.png` e `folha-gota.png`; `--bench N --live-watch` e `--bench N --live-pomo` medem a borda na ilha recolhida.
- ✅ **Medido:** Cronômetro na borda, 30 quadros/s, CPU 0,6%, trabalho p95 0,03 ms, 0,39 MB/s alocados. Pomodoro, 0 quadros entre um tique e outro.
- ⚠️ **Não verificado:** clique e arraste com o mouse de verdade, fim real de um timer com o balão na tela, segundo monitor com outro DPI.

## Etapa 88 — Ajustes refeitos: 14 páginas, busca e uma linha só

As opções estavam espalhadas (som em Aparência, letras em Privacidade, Mirror em dois lugares) e quase toda mudança refazia a ilha inteira. A janela foi reescrita em `Ui/Settings/*`.

- ✅ **Organização:** três grupos na barra lateral. Ilha: Aparência, Movimento, Comportamento, Ilha recolhida. Conteúdo: Módulos, Foco e timers, Mídia e som, Notificações, Integrações. Aplicativo: Geral, Atalhos e rotinas, Jogos e energia, Privacidade e dados, Diagnóstico.
- ✅ **Busca (`Core/SettingsSearch.cs`):** Ctrl+F procura em todas as páginas, sem acento. Enter leva à opção e pisca a linha.
- ✅ **Visual:** toda opção é a mesma linha (título, ajuda, controle à direita). O que depende de outra opção fica apagado e diz por quê. A Aparência abre com uma prévia da ilha que muda junto com as escolhas.
- ✅ **Atalhos (`Core/Hotkeys.cs`):** grava-se apertando a combinação. A tela diz se está ativo, inválido ou em uso por outro programa; antes a falha era silenciosa.
- ✅ **Ilha recolhida:** música, vídeo e timers ficam sempre à vista. Um compromisso chegando escondia os dois por até 10 minutos; agora vira aviso e só ocupa a ilha quando ela está livre (`IslandWindow.PickLive`).
- ✅ **Corrigido:** a cidade do clima não era salva; `Ctrl+5` registrava Tab; redefinir fazia voltar a oferta de uma versão recusada; cada ajuste regravava "iniciar com o Windows" no registro; opções de capa e letra só valiam na faixa seguinte; textos que diziam coisas falsas sobre internet, alfinete e atalhos.
- ✅ **`SettingsChange.Service`:** opção que só um serviço lê não refaz mais a ilha.
- ✅ **Harness:** `--tab <id>|all`, `--search`, `--win LxA`, `--live-media` e `repouso.txt`.
- ✅ **Medido:** 0 animações vivas com a janela parada nas 14 páginas; fotos a 100%, 125% e 200% e na janela mínima (940×560) sem corte.
- ⚠️ **Não verificado:** com mouse e teclado de verdade: arrastar módulos, gravar um atalho, F11, exportar e importar backup, busca de cidade pela rede. Também o aviso de compromisso com música tocando e a troca de monitor.

## Etapa 89 — Seções no mesmo desenho, animações mais fluidas e bateria de verdade

- ✅ **Oito seções redesenhadas:** Ambientação, Notificações, Produtividade, Mixer, Sistema, Agentes de IA, Espelho e Ditado usam a barra superior de Início, Mídia, Foco e Prateleira (título, bateria, data, hora, alfinete). Cada uma tem um elemento próprio: discos de som com o volume no anel, faders verticais (`Ui/VFader.cs`), azulejos de conexão, anel de estado por agente, palco de câmera e onda de voz (`Ui/Pages/VoiceWave.cs`). `AiPage`, `MirrorPage`, `DictationPage` e `InboxPage` ganharam arquivo próprio.
- ✅ **Bateria:** o anel ao lado da data era só enfeite. Agora mostra o nível (verde carregando, vermelho até 20%), some sozinho em PC sem bateria e pode ser desligado em Aparência (`ShowBattery`).
- ✅ **Animações:** o conteúdo cresce e encolhe junto com a forma, os cinco estilos têm caráter distinto e sobra controlada (`AnimProfile.Overshoot`), a página antiga sai em ~100 ms antes de a nova entrar, o balão segue o estilo escolhido e o corpo empurra a barra lateral em vez de passar por baixo dela.
- ✅ **Corrigido:** a região da janela cortava a sobra das molas; a capa aparecia dobrada no fim do voo; a foto do vidro era tirada no meio do recolhimento; o reflexo dos olhos abria uma faixa na ponta da ilha recolhida e o olho da ponta era cortado; o anel de uso dos agentes congelava o acento e a próxima troca de cor falhava; canto dos Ajustes passando da borda da janela.
- ✅ **Ilha recolhida:** com mídia e timer juntos, capa e espectro ficam à esquerda e o tempo à direita.
- ✅ **Harness:** `--demo`, `--battery`, `--anim`, `--motion`, `--collapse`; `--page` liga o módulo na sessão isolada.
- ⚠️ **Não verificado:** câmera, ditado e mixer com aparelhos de verdade nas telas novas; arraste dos faders com o mouse; canto dos Ajustes numa tela real.

## Etapa 90 — Olhar livre, Claude Code ao vivo e bateria em cápsula

- ✅ **Olhos com mídia tocando:** estavam presos à largura do relógio e só subiam e desciam. Agora usam o vão real entre a capa, o espectro e o tempo (`BlinkEyes.SetRoom`), com folga própria de cada lado.
- ✅ **Claude Code:** o app lê o fim da sessão local (`Ai/ClaudeSession.cs`) e mostra a ferramenta em uso, a pergunta pendente e a conclusão, sem configurar nada. Pedido de permissão continua dependendo de hook.
- ✅ **Bateria:** cápsula com o número dentro (`Ui/BatteryPill.cs`), raio e reflexo ao carregar; a opacidade da carga garante 4,5:1 com qualquer cor de destaque.
- ✅ **Régua do foco:** o fundo de foco só aparece para quem chega pelo teclado; o clique não o mostra mais.
- ✅ **Harness:** `--live-agents` e `--animate`.
- ⚠️ **Não verificado:** mouse de verdade sobre a ilha recolhida e a régua; troca de tomada com a ilha aberta.

## Etapa 91 — Balão de notificação

- ✅ **Visual (`Ui/BannerCard.cs`):** ícone grande na cor de quem avisou (marca, bateria, água, agenda, foco), origem, título e texto; "Instalar" quando o aviso é de versão nova.
- ✅ **Entrada (`Core/Motion/BannerIntro.cs`, `Tz.Banner`):** uma gota de luz sai do centro da pílula, dá uma volta e bate no lugar do ícone; da batida saem onda, faíscas, texto e a luz do contorno. Em "Discreto" ficam só o voo e uma onda.
- ✅ **Tempo do aviso:** a luz do contorno encolhe até o ícone; com o mouse em cima ela enche e o balão espera (até o teto de três vezes a duração).
- ✅ **Ajustes → Notificações → Ver um exemplo**; harness `--banner [--live]`.
- ⚠️ **Não verificado:** mouse de verdade segurando o balão.

## Etapa 92 — Versão 4.3.0 (cometa, olhos, ajustes e avisos)

- ✅ **Versão 4.3.0 no `TzOrbity.csproj`**, com as Etapas 81 a 91.
- ⚠️ **Falta antes de publicar:** atualizar uma instalação 4.2.0 de verdade e conferir se os ajustes continuam. Release ainda não gerado.

## Etapa 93 — Primeira troca de nome

- ✅ **Dados (`Core/Rebrand.cs`):** a primeira abertura copia a pasta de dados do nome anterior para a nova; se falhar, o app segue na antiga e tenta de novo na próxima. Excluir dados limpa todas. Backups antigos continuam sendo aceitos.
- ✅ **Início com o Windows:** o valor passa para o nome novo e respeita quem o desativou no Gerenciador de Tarefas.
- ✅ **Não mudam de propósito:** `packId`, mutex e pipe (ver `docs/VELOPACK.md`).
- ✅ **Instalação real da 4.3.0 atualizada com um pacote local:** atalho, item em Aplicativos, início com o Windows e dados conferidos.

## Etapa 94 — Versão 4.4.0

- ✅ **Versão 4.4.0 no `TzOrbity.csproj`**, com a Etapa 93.
- ✅ **`release.ps1` esvazia `publish\` antes de gerar:** sobras de builds antigas iam no pacote (253 arquivos na 4.3.0), e um executável antigo ali impediria a migração dos dados. O pacote cheio cai de 181 MB para 106 MB.
- ⚠️ **Falta depois de publicar:** atualizar uma 4.3.0 pelo feed do GitHub.

## Etapa 95 — Início editável, chiclete na troca de formato e vidro sem fantasma

- ✅ **Vidro sem janela fantasma:** minimizar, restaurar ou trocar a janela de trás refaz a foto; sem foto nova o vidro fica sem fundo, nunca com o antigo. Harness `--glass-live`.
- ✅ **Opacidade do Liquid e do Dark (`ToneFor`):** faixa mais larga, e sobre fundo claro o tint sobe até o texto ficar legível. A prévia dos Ajustes usa a mesma conta.
- ✅ **Recolhida menor:** de 60% (90×22) para cima no controle único e até 90×20 nos campos separados; o conteúdo ao vivo encolhe junto.
- ✅ **Barra superior:** ícone, alfinete e lápis à esquerda; data, hora e bateria à direita. O lápis só existe no Início.
- ✅ **Início editável (`HomeBoard`, `HomeTiles`):** até 4 widgets por aba, com remover, vaga e galeria. Novos: Relógio mundial, Sistema, Timer rápido, Notas, Atalhos, Som, Ambientação e Bateria.
- ✅ **Configurações pela marca:** o ícone do TzOrbity no topo de cada página abre as Configurações, com dica. A engrenagem saiu da barra lateral e só volta se todos os módulos estiverem desligados.
- ✅ **Ctrl+Alt+E edita o Início:** abre a ilha já na edição dos widgets e, de novo, conclui. Era Ctrl+Alt+Espaço, que outros programas ocupam; quem estava no padrão antigo muda sozinho (ajustes v8). Dá para trocar em Ajustes → Atalhos. Harness `--home-edit`.
- ✅ **Ctrl+Alt+Home traz a ilha de volta:** o app registrava Ctrl+Shift+Home, então o atalho prometido não respondia e o de seleção de texto parava em todos os programas. A combinação agora mora só em `Hotkeys.Rescue`.
- ✅ **Chiclete na troca Clássico/Flutuante (`StyleHop`):** a ilha descola ou gruda de verdade. Harness `--hop [--open]`.
- ⚠️ **Não verificado:** edição com o mouse de verdade (o teste aperta os botões por código); troca de formato em dois monitores com DPIs diferentes.

## Etapa 96 — Versão 4.5.0

- ✅ **Versão 4.5.0 no `TzOrbity.csproj`**, com a Etapa 95.
- ⚠️ **Falta depois de publicar:** instalar em outro computador e atualizar uma 4.4.0 pelo feed do GitHub.

## Etapa 97 — Painel de widgets, seções compactas e Ditado que explica o erro

- ✅ **Painel de widgets embaixo da ilha (`IslandWindow.Tray`, `WidgetTray`):** editar o Início abre os 15 widgets em prévia real, com o que já está na aba marcado. Um toque adiciona ou remove; tocar numa vaga escolhe o destino. Entra na região de clique, no vidro e no halo da mesma janela.
- ✅ **Seções compactas:** o padrão passou de 620×290 para 660×240, a mesma área do Início. Ajustes v9 levam quem usa o controle proporcional ao padrão novo, uma vez; largura e altura separadas ficam como estavam. A altura agora sai sempre da mesma escala da largura.
- ✅ **Ditado:** sem o pacote de fala do idioma, o Windows devolvia um código sem texto ("erro desconhecido"). A página diz o que falta e tem o botão que resolve (instalar o pacote ou abrir o ajuste do Windows). Harness `--dictation-error`.
- ⚠️ **Não verificado:** a instalação do pacote de fala pelo botão (pede administrador e baixa do Windows Update); o painel em monitor com DPI diferente.

## Etapa 98 — Rolagem que se desfaz no vidro, Espelho maior e aviso que fecha no meio

- ✅ **Beiradas da rolagem (`Ui/SoftScroll.cs`):** em todas as seções, o conteúdo que passa do corte desfoca e some no próprio vidro (ou no cartão em que a lista está), em cima e embaixo. Substitui o `EdgeFadeAdorner`, que pintava uma tarja escura. O texto continua com ClearType: quem some é coberto por uma cópia do fundo, sem `OpacityMask` no conteúdo.
- ✅ **Espelho:** com a câmera ligada a ilha cresce para baixo (`RequestHeight`) e a imagem usa a coluna inteira: 455×256 em 16:9 e 456×342 em 4:3, contra 234×176 antes. Desligar ou sair devolve o tamanho; perto do pé da tela a ilha sobe para caber. Desligar virou um botão do tamanho dos vizinhos, com a câmera riscada.
- ✅ **Tempo do aviso:** as pontas da luz andam juntas e se apagam no meio do pé do balão, em vez de voltar ao ícone.
- ✅ **`--sections`:** tela real, com quadro sintético no lugar da câmera. Crescer e encolher sem piscar, e ritmo da rolagem com e sem as faixas.
- ✅ **Resolução do Espelho:** a escolha não valia: no modo compartilhado o Windows recusa a troca (0x80070020), e ela era pedida ao canal de prévia, não ao que o Espelho lê. Agora um formato escolhido reserva a câmera; em "Automática" ela continua compartilhada. Se a câmera recusar, abre como estiver, explica e a lista volta a "Automática". `--camera` confere cada resolução sem iniciar o vídeo.
- ⚠️ **Não verificado:** a imagem do Espelho ao vivo e o aviso com a câmera em uso por outro programa; monitores com DPIs diferentes.

## Etapa 99 — Painel de widgets completo

- ✅ **Galeria (`WidgetTray`):** quatro cartões por linha, com prévia real, ícone, nome e descrição. Cada categoria tem uma cor (`WidgetInk`), a mesma no filtro, no cartão, no medidor e no quadro.
- ✅ **Filtros:** Tudo, Mídia, Organização, Foco, Dia a dia e Sistema. O painel anima até a altura da categoria (`ResizeTray`); a janela, a foto do vidro e o canvas não mudam.
- ✅ **Medidor de espaço** com um trecho por posição, e **Restaurar padrão**, que vira Desfazer até a próxima mudança.
- ✅ **Quadro em edição:** a ilha cresce até 232 de altura e os widgets viram cartões legíveis. Arrastar troca dois de lugar; pela alça, as setas do teclado fazem o mesmo. O lápis vira "Concluir".
- ✅ **Widgets novos:** Espelho (abre a página; a câmera não liga no Início), Avisos e Controles (volume, brilho, silenciar e Não perturbar). São 18.
- ✅ **Harness:** `--kind` fotografa um filtro; `--manual` faz o `--size` valer também no Início; `--tray` confere o painel na tela sem usar mouse, teclado ou foco.
- ⚠️ **Não verificado:** arraste com o mouse de verdade (o teste chama a mesma lógica por código); brilho pelo widget Controles num monitor externo; `--home-edit` não foi repetido nesta etapa.

## Etapa 100 — Ditado que não trava, Monitores, engrenagem e barra lateral nítida

- ✅ **Ditado:** o primeiro `SpeechRecognizer` do processo leva uns 10 s para nascer, e nascia na thread da ilha: ela congelava e os eventos da sessão não chegavam. Agora tudo nasce no pool, a página carrega o reconhecimento ao abrir (sem ouvir) e mostra "Preparando". Medido: a maior pausa caiu de 10,8 s para 46 ms. Harness `--voice`.
- ✅ **Última frase:** parar logo depois de falar jogava fora a frase em andamento; agora ela é esperada, e sem resposta fica o texto provisório.
- ✅ **Widget Monitores:** brilho e contraste, com um botão por tela; começa na secundária e lembra a escolha (`HomeMonitor`). As telas passam a ter o nome de fábrica. São 19 widgets.
- ✅ **Engrenagem no topo:** substitui a marca do TzOrbity na entrada das Configurações.
- ✅ **Barra lateral:** o `OpacityMask` do fim da lista reamostrava a barra inteira e duplicava os traços no pixel vizinho; o esmaecimento agora é na tinta de cada ícone (`NavFade`). Também: luz do item em degradê contínuo (eram 5 faixas), granulado reduzido, fio da borda por dentro do contorno e ícones de 18 com traço em meio pixel.
- ⚠️ **Não verificado:** ditado com fala de verdade (o áudio vai para o serviço da Microsoft, então o teste não abre o microfone); a mudança real de brilho e contraste pelo widget.

## Etapa 101 — "E aí, Orb": comandos de voz no lugar do Ditado

- ✅ **Comandos (`OrbGrammar`, `OrbActions`):** brilho e contraste por tela, volume, música, timer, pomodoro, Não perturbar, água, hora, clima, bateria, abrir seções ligadas, atalhos e rotinas do usuário. A lista é fechada, e por isso reconhecida no próprio PC.
- ✅ **Escuta (`OrbService`):** Ctrl+Alt+D (ou o microfone da página) atende sem o chamado e fecha sozinho em 8 s. "Escutar sempre" espera "E aí, Orb" e vem desligado. Frase incerta nunca vira ação. A resposta sai no balão, sem abrir a ilha.
- ✅ **Troca do Ditado:** o Orb herda o lugar na barra, o liga/desliga e a combinação de teclas. O microfone do Orb não conta como chamada para o Não perturbar.
- ✅ **Reconhecedor que emudece:** depois de alguns segundos de silêncio o Windows às vezes para de receber o microfone sem encerrar a sessão, e o `StopAsync` não volta. A sessão é renovada quando o nível do microfone congela, e parar agora descarta o reconhecedor.
- ✅ **Brilho em várias telas:** `SetBrightness` guardava um pedido só, e o segundo apagava o primeiro. Agora é um por tela.
- ✅ **Harness:** `--voice ouvir` e `--voice brilho`.
- ⚠️ **Não verificado:** acerto e acionamentos por engano com voz de verdade. O motor em português não aceita áudio de arquivo, então só dá para medir falando. Escuta constante por horas também não foi medida.
- ⏭️ **Depois:** mensagens do WhatsApp por voz e resposta pela ilha.

## Etapa 102 — Orb: ajustar sem repetir a frase

- ✅ **Contínuo:** "vai diminuindo o brilho" (ou contraste, ou volume) anda 4% a cada 0,4 s até "para", o atalho ou o limite. "Para" ouvido com pouca certeza também para.
- ✅ **Continuação:** depois de um ajuste, "mais", "menos", "mais um pouco", "bem mais" e "de novo" valem para o mesmo ajuste e a mesma tela. O Orb espera 8 s pela próxima frase (eram 5).
- ✅ **Passos maiores na tela:** 10, 20 e 40% (eram 5, 15 e 30). O volume ficou como estava. A resposta mostra o valor mesmo com várias telas.
- ✅ **Conferido no aparelho:** `--voice brilho` faz o contínuo e o "mais" nas telas reais e devolve o brilho original.
- ⚠️ **Não verificado:** o acerto das frases curtas ("mais", "para") com voz de verdade; no teste elas chegam por código.
- ⏭️ **Em avaliação:** IA só para o que a lista não entende; WhatsApp na ilha (ler exige identidade de pacote assinada, ver docs/MSIX.md).

## Etapa 103 — IA opcional no Orb, timer livre e pacote da Store

- ✅ **Borda do timer:** a luz nascia no canto de cima, à esquerda, e no começo parecia uma mancha. Agora nasce no meio da base, embaixo da hora, e cresce igual para os dois lados.
- ✅ **Timer à direita** da hora, sozinho ou com música, com os números na mesma linha do relógio.
- ✅ **Timer por voz:** segundos (a partir de 5), minutos e meio, horas. Antes só havia minutos na lista, e o Windows escolhia a frase mais parecida.
- ✅ **Abrir programas (`AppCatalog`):** "abrir" e o nome do que está no menu Iniciar, sem IA. Com 131 programas são 8.827 frases, preparadas em 170 ms.
- ✅ **IA opcional (`OrbAi`, `OrbBrain`, `SpeechGate`):** Groq, Gemini ou qualquer endereço compatível com a OpenAI, com a chave do usuário. Atende só o que a lista não entendeu, uma fala por chamado. Executa ações da ilha, responde perguntas e, no Groq, pesquisa na web; nas outras a pesquisa abre no navegador.
- ✅ **Balão mais alto** quando a resposta do Orb é longa, com tempo de leitura conforme o texto.
- ✅ **Pacote MSIX (`msix.ps1`, `Package/`, `Packaged`)** com a identidade do Partner Center. Nele o Velopack não roda e o início com o Windows usa a tarefa do pacote.
- ✅ **`--voice` sem `--shot`** abria a ilha de verdade; agora sai com código 2.
- ⚠️ **Não verificado:** a IA com uma chave de verdade (os testes usam um servidor de mentira); o app instalado pelo pacote: notificações do WhatsApp, início com o Windows e envio à Store.

## Etapa 104 — Aceite para usar a internet e política de privacidade

- ✅ **Aceite (`OnlineAsk`):** na primeira abertura, o Início pergunta se a ilha pode buscar clima, letras e capas de vídeo, dizendo o que vai e para quem. Nada disso sai do PC antes da resposta. Quem já usava o app responde uma vez, e o que estava desligado continua desligado.
- ✅ **Botões:** clima e capas de vídeo não tinham como ser desligados. Agora os três ficam em Privacidade e dados, e também em Integrações (clima) e em Mídia e som (letras e capas).
- ✅ **Política (`docs/privacidade.html`):** conferida com o código; vai para `th-alves.github.io/TzOrbity/privacidade.html`.
- ✅ **`WelcomeDone` saiu:** o cartão de boas-vindas já não existia.
- ⚠️ **Não verificado:** as buscas reais depois do aceite no app aberto; os testes conferem que nada sai antes dele.

## Etapa 105 — Escuta que se recupera e Novidades

- ✅ **Segundo monitor (`DisplayDevice.Seconds`):** o Orb entendia "o que não é o principal do Windows". Com o monitor externo como principal, isso era o notebook. Agora, havendo tela interna, o segundo é o externo; "monitor dois", "monitor externo" e "outro monitor" também valem. O widget Monitores começa nele. Conferido nas telas reais (`--voice brilho`).
- ✅ **Escuta presa:** o vigia que troca a sessão surda só era religado por um aviso da própria sessão. Se ela fosse renovada durante um pedido, o vigia ficava desligado até mexerem na chave. Agora ele anda enquanto o microfone é pedido, cada pedido termina com uma sessão nova, e uma sessão velha é trocada na primeira pausa (45 s) ou aos 3 min: outro programa no microfone (Discord) mantém o nível andando e escondia a surdez.
- ✅ **Atendimento com fim:** frases incertas pedem para repetir uma vez só e não renovam mais o prazo. IA (45 s), ajuste contínuo e abertura do microfone têm teto. Depois de uma falha, tenta de novo em 1, 3, 10 e 30 s (era sempre 30).
- ❌ **Orb falando:** feito com as vozes do Windows e retirado a pedido do dono: soava robótico, e uma voz natural custaria um download de 401 MB ou uma chave de outro serviço. O Orb ouve e responde em texto.
- ✅ **Comandos no cartão:** um assunto por vez, sem rolagem. O teste confere que toda frase sugerida é entendida.
- ✅ **Novidades:** página nas Configurações, da próxima versão até a 4.0.0 (`Core/Changelog.cs`). O teste exige que a versão do projeto esteja lá.
- ✅ **Harness:** `--voice leitura`, `--voice troca`, `--orb-topic`; `--voice ouvir` cobre a renovação no meio de um pedido.
- ✅ **Sessão trocada ouve:** `--voice troca` comparou três sessões substitutas com três abertas do zero; as duas recebem o microfone e detectam fala.
- ⚠️ **Não verificado:** o acerto com voz de verdade. Um teste com o PC falando pelas caixas deu 0 de 14 com o microfone do headset, que provavelmente abafa som distante; saiu junto com a voz. O placar que vale é o de `--voice leitura`, ainda por rodar. Também falta a escuta constante por horas.

## Etapa 106 — Conversa com o Orb e envio pelo WhatsApp

- ✅ **Conversa por texto (`OrbPage`, `OrbService.WriteAsync`):** a caixa fica sempre à mão, com histórico Você/Orb (só na memória, 20 falas) e a faixa "Enviada para…". Escrever não abre o microfone. A página do Orb passou a ter 300 de altura.
- ✅ **"manda um oi pra Maria":** entendido no PC, sem IA (`WhatsApp.Read`). O que pede interpretação ("avisa que ela esqueceu…", duas pessoas) vai para a IA, se ligada. Faltando nome ou texto, o Orb pergunta.
- ✅ **Envio em segundo plano (`WhatsAppSearch`):** o link abre "Enviar mensagem para"; a ilha busca, marca e aperta o botão pela acessibilidade (e, desde a Etapa 107, o Enviar da conversa). O WhatsApp fica atrás das janelas e o foco volta. Com nomes repetidos, os nomes aparecem na ilha para escolher.
- ✅ **Por voz, 5 s para cancelar**, com nome e texto à vista.
- ✅ **Freefall avaliado e não incluído:** pede Python e Rust, é prévia no Windows e age pela mesma acessibilidade que já usamos.
- ⚠️ **Minimizado, o WhatsApp não mostra a tela de envio** (medido). Por isso ele fica aberto no fundo e só depois é minimizado; dá para notar por um instante.
- ⚠️ **Frágil por natureza:** depende da tela do WhatsApp. Se mudar, nada é enviado, a ilha avisa e o registro diz onde parou.
- ⚠️ **Correção:** aqui constava "envio real conferido". Estava errado: o texto ficava no campo da conversa, sem ser enviado. Corrigido na Etapa 107.
- ⚠️ **Não verificado:** o WhatsApp fechado; o pedido por voz com a IA de verdade.
- ⛔ **Responder uma notificação pela ilha:** o Windows documenta ler e dispensar notificações de outros apps, não responder. Ver mensagens chegando depende do app instalado pelo pacote (docs/MSIX.md).
- ⏭️ **Ao publicar a versão:** republicar `docs/privacidade.html`.

## Etapa 107 — O Orb ouve até o fim e o envio chega de verdade

- ✅ **Envio (`WhatsAppSearch`):** o botão de "Enviar mensagem para" só abre a conversa com o texto no campo. Agora a ilha confere a pessoa e o texto nesse campo e aperta o segundo Enviar. Só diz "enviada" quando ele esvazia.
- ✅ **Conferido no WhatsApp de verdade, para o número do próprio usuário:** cinco envios entre 2 e 4 s (texto, várias linhas, só emoji, com o WhatsApp minimizado e aberto). Nos dois feitos por `--voice whatsapp`, a lista de conversas mostrou a mensagem, sem "Rascunho".
- ✅ **Sem pressa para falar (`OrbService.EarAsync`, `SpeechGate`):** 30 s para começar (eram 8), 1,8 s de silêncio para encerrar (eram 0,9) e até 1 minuto de fala (eram 12 s). TV baixa ao fundo conta como silêncio.
- ✅ **Nada é feito no meio da fala:** as frases prontas ficam guardadas até a pessoa se calar. Dois pedidos na mesma fala são feitos na ordem. Se a frase pronta era só um pedaço do que foi dito, a fala inteira vai para a IA.
- ✅ **Rosto e aura (`OrbGlow`, `IslandWindow.Orb.cs`):** os olhos ocupam o balão, abrem mais com a voz e olham em volta enquanto pensam. A aura tem janela própria embaixo da ilha, cresce com a voz e corre pelo contorno ao pensar. Some por completo no fim.
- ✅ **Custo medido (`--orb --live`):** 60 quadros/s e de 26% a 45% de um núcleo, só com o Orb em cena; parado, zero.
- ✅ **Usado pelo dono do app:** por voz e por texto, com o WhatsApp aberto, as mensagens chegaram às pessoas certas.

## Etapa 108 — A chegada do Orb, os cantos da aura e o WhatsApp fechado

- ✅ **"Abra o WhatsApp e envie…" (`WhatsApp.Read`, `OrbBrain.Rules`):** a IA respondia que não sabia para quem mandar, e a ilha nem tentava enviar. Frases como "abra o WhatsApp e envie uma mensagem para X. A mensagem deve ser Y" agora são entendidas sem IA. A IA passou a saber que mandar já abre o WhatsApp, e um "abrir WhatsApp" junto do envio é ignorado.
- ✅ **A IA lembra da conversa (`OrbService.Recent`):** até três trocas dos últimos 3 minutos, só as que já tinham passado por ela. Das ações vai apenas "Feito.".
- ✅ **WhatsApp encerrado (`WhatsAppSearch`):** até 50 s para ele carregar (eram 20), com aviso na ilha, e o link é aberto de novo se a página ficar pronta e a tela não aparecer.
- ✅ **Cantos da aura no Clássico (`OrbGlow.Around`):** a luz era riscada pelo contorno aberto e terminava a prumo nas pontas dele, com um degrau em cada canto de cima. Agora segue além da borda da tela, e o fio de luz se desfaz antes dela.
- ✅ **Chegada (`OrbGlow`):** duas luzes correm pelo contorno e se chocam embaixo; saem ondas e fagulhas, um raio sobe e os olhos abrem num estalo. Só ao chamar por voz ou atalho.
- ✅ **Medido na tela (`--orb --live`):** 69 quadros/s na chegada, com cerca de um núcleo por 1,5 s; depois, de 22% a 27%.
- ✅ **Só com a janela do WhatsApp fechada** (ele ainda em segundo plano): envio real em 4,4 s para o número do próprio usuário.
- ✅ **Com o WhatsApp encerrado por completo:** o usuário testou, e ele abriu e enviou (24/12).
- ⚠️ **Não verificado:** os pedidos novos com a IA de verdade.

## Etapa 109 — O Orb do chamado à resposta, o jeito de escrever e a busca de nomes

- ✅ **Chamado incerto (`OrbService.Convinced`):** o registro mostrava chamados de verdade sendo ignorados porque o Windows não tinha certeza. Sozinho e curto, agora abre uma escuta de 8 s ("Me chamou?"); colado a um pedido, ou quase não reconhecido, vale quando se repete em 8 s. O pedido incerto nunca é executado.
- ✅ **Lista do chamado (`OrbGrammar.CallLines`):** separada e com peso maior no reconhecedor, com mais jeitos de dizer ("e aí orbe", "fala orb"). Cumprimentos parecidos ("e aí, beleza") entram só para não virarem o chamado.
- ✅ **"Orbe" (`OrbText.Own`):** a transcrição recebe a grafia do nome, e o que ainda vier errado é corrigido antes de virar mensagem ou resposta.
- ✅ **Busca de nomes (`WhatsApp.Clean`, `WhatsApp.Queries`):** "Meu número." ia com o ponto e não achava ninguém. O nome vai limpo e em minúsculas; sem resultado, tenta sem acento, sem artigo e com grafias vizinhas (Tiago e Thiago). Só com o primeiro nome, mostra as opções e nunca envia sozinho.
- ✅ **Como o Orb escreve (`OrbText.Style`):** "Começar com letra minúscula" e "Sem ponto final", em Integrações. No meio do texto o ponto vira vírgula; siglas, números, abreviações, endereços e reticências ficam. Vêm desligados.
- ✅ **Olhos em todo o trajeto (`OrbMood.Answering`):** o balão com o rosto fica do chamado à resposta, pelo tempo de leitura, e cresce com o texto. Os olhos seguem o mouse; há onda de voz ao ouvir, luzes ao enviar e reação ao resultado. Avisos comuns não tomam o lugar dele.
- ✅ **"Ouvindo…" (`OrbService.Turn`, `OrbFollow`):** depois de responder, 8 s para emendar outro pedido. A IA recebe o aviso de que a fala pode não ser com ela, e nesse caso ele se cala.
- ⚠️ **Não verificado:** quanto o chamado melhorou na voz do usuário (só dá para medir falando); a grafia "Orb" e a escuta depois da resposta com a IA de verdade.

## Etapa 110 — O chamado pela voz de quem usa, listas e tom, e olhos com vida própria

- ✅ **Ativava sozinho (`OrbService.Convinced`):** a tolerância da Etapa 109 deixava passar ruído (o registro mostrava "Rejected, 0 ms" aceito). Agora o rejeitado nunca conta, e o incerto só vale repetido em 8 s e com duração de chamado.
- ✅ **Ensinar a voz (`CallPrint`, `CallEar`, "Sua voz" em Integrações):** seis chamados e três outras frases, na própria ilha. O app compara o timbre ao longo do tempo (DTW) com limites tirados da própria pessoa, sem rede nem modelo externo. O Windows vira o segundo ouvido: confirma o que ficou por pouco.
- ✅ **Medição sem som (`--voice chamado`), com duas vozes do Windows:** 100% dos chamados em sala quieta, 83% e 96% com ruído, nenhuma ativação em 36 falas de outras frases por voz, nem com a outra voz dizendo o chamado.
- ✅ **Listas e tom (`OrbText.Listed`, `OrbBrain`):** a limpeza da resposta juntava as linhas; agora uma lista fica em linhas na ilha e na mensagem. Pedido de lista ou de tom formal vai para a IA mesmo com o texto ditado depois, sem o nome da pessoa; sem IA, a lista é montada no PC. O jeito informal dos ajustes não vale no texto formal. Limite de 1200 letras.
- ✅ **WhatsApp embaralhava "- " (`OrbText.Listed`):** ele converte em lista própria e o campo devolve o texto fora de ordem, então o envio parava na conferência. O marcador passa a ser "•". Conferido com envios reais ao número do usuário: lista, passos numerados e parágrafos.
- ✅ **Olhos (`OrbActs`, `OrbGlow`):** não seguem mais o mouse. Doze gestos em curvas puras: comemorar com papel picado, sorrir, estranhar com interrogações, negar, acenar, piscar, espreguiçar. Respeitam as animações desligadas.
- ⚠️ **Não verificado:** o chamado com a voz e o microfone do usuário, porque precisa da lição; a qualidade das listas e do tom com a IA de verdade.

## Etapa 111 — Espelho desligado na coluna inteira e conexão com o Claude Code

- ✅ **Espelho desligado:** sem imagem, o painel usa a coluna inteira (456×176, contra 313×176); com a câmera ligada volta à proporção do quadro.
- ✅ **Conectar o Claude Code:** botão em Integrações (`Ai/ClaudeHooks.cs`) que grava os hooks de permissão e de conclusão sem mexer no resto do arquivo. Os dois avisos foram conferidos na ilha aberta, com o mesmo comando do hook.
- ⚠️ **Não verificado:** um pedido de permissão de verdade disparando o hook.

## Etapa 112 — Widgets do Início revistos

- ✅ **Novos:** Arquivos (a bandeja no Início: abrir, arrastar para fora; com ele à vista, soltar na ilha não troca de tela) e Agentes de IA (quem espera por você e quem trabalha).
- ✅ **Refeitos:** Prateleira mostra os três últimos itens e copia com um clique; Calendário ganha "Entrar" de 15 min antes até o fim da reunião. O link vem do convite e só vale https de serviços conhecidos (`Core/MeetingLink.cs`).
- ✅ **Timer rápido** virou a outra face do Pomodoro; quem o tinha no quadro recebe o Pomodoro. **Saíram** Relógio mundial (com `Core/WorldClock.cs`) e o widget Ambientação; a seção Ambientação continua. Com os widgets da Etapa 99, a galeria tem 18.
- ℹ️ **Privacidade:** a Prateleira, que está no padrão da aba Trabalho, passa a mostrar no Início o começo dos três últimos textos copiados; antes era só a contagem.
- ⚠️ **Não verificado:** arrastar com o mouse de verdade e um calendário externo real com videochamada.

## Etapa 113 — Bolinha e aviso de novidades

- ✅ **Bolinha (`News`, `NewsDot`):** depois de uma atualização, aparece na engrenagem da ilha e em Novidades, nas Configurações, até a página ser aberta. Quem instala do zero já começa em dia; voltar de versão não acende nada.
- ✅ **Aviso na ilha (`IslandWindow.News.cs`):** "Conferir novidades" sai uma vez por versão e fica 10 s; o clique abre a página. Espera a vez se a ilha estiver aberta, escondida, em silêncio ou com o Orb em cena. Sem balões nas Notificações, fica só a bolinha.
- ✅ **Quem vem da 4.5.0** também vê: a referência é a última versão que abriu.
- ✅ **Harness:** `--news` finge a atualização nas fotos; `--news --live` confere aviso, clique e bolinhas na tela.

## Etapa 114 — Versão 4.6.0

- ✅ **Versão 4.6.0 no `TzOrbity.csproj`** e em `Core/Changelog.cs`, com as Etapas 97 a 113.
- ⚠️ **Não verificado:** a atualização de uma 4.5.0 instalada para a 4.6.0.

## Etapa 115 — Novidades, página "E aí, Orb" e desempenho da escuta

- ✅ **Novidades (`SettingsPages.News.cs`, `SettingsCards.cs`):** abertura com uma frase, destaques em cartões que levam ao lugar certo, o resto em linhas curtas e versões antigas fechadas. `Release` ganhou título, abertura e destaques; o aviso da ilha usa o título.
- ✅ **Página "E aí, Orb" (`SettingsPages.Orb.cs`):** três jeitos de chamar, o que dá para pedir, com exemplos que abrem na ilha, e os ajustes do Orb que estavam em Integrações.
- ✅ **"Escutar sempre" mais leve:** o vigia tomava silêncio puro por surdez e recriava o reconhecedor a cada 5 s. Agora pergunta ao Windows se o fluxo do microfone anda (`MicLevel.Flowing`): só silêncio não troca nada, e sessão surda é trocada em cerca de 2 s (antes, até 45 s).
- ✅ **Vazamento na troca de sessão:** os avisos da sessão e as frases compiladas ficavam presos, cerca de 8 MB por troca. São soltos ao descartar.
- ✅ **Harness:** `--bench --listen [trocas]`; `--voice troca` conta sessões surdas e prova a recuperação. Números em `docs/PERF.md`.
- ℹ️ **Descartado:** reabrir a mesma sessão (barato, mas não cura a surdez) e gramática compacta em SRGS (7 vezes mais barata, sem como provar o reconhecimento aqui sem alguém falando).
- ⚠️ **Não verificado:** a escuta por horas e com fala de verdade depois da mudança; uma sessão surda espontânea (a cura foi provada com surdez simulada).

## Etapa 116 — O Orb em pessoa e a barra que não pula

- ✅ **Página "E aí, Orb" redesenhada (`OrbPage`, `OrbSphere`):** uma esfera de luz com os olhos da ilha é o botão do microfone; a coroa cresce com a voz e luzes correm enquanto ele pensa. Os olhos seguem o mouse, e os do alto da ilha se fecham nessa página. Com os olhos desligados, a esfera mostra um microfone. Substitui `VoiceWave`.
- ✅ **Sugestões com um clique:** "Para agora" muda com a hora, a música e os timers; cada assunto cabe em três linhas. O clique faz na hora, menos em mensagens, IA e nomes de programa (lápis), que vão para a caixa. Depois da resposta, mais pedidos aparecem embaixo da conversa, agora em balões.
- ✅ **Rolagem da barra lateral (`SmoothScroll`):** um clique da roda anda um ícone (antes, 228 px, uns seis), girar rápido soma até três. As páginas rolam como antes.
- ✅ **Parado não gasta:** 12 s sem mouse e a esfera deixa de pedir quadros. `--orb-page` confere isso, a roda e o ritmo na tela.
- ✅ **A esfera também no balão da voz (`OrbBody`, `OrbGlow`):** o mesmo desenho da página, com chegada, gestos, interrogações, sono e papel picado, sem seguir o mouse. O balão tem 166 px. O olhar para antes da borda da esfera.
- ✅ **Luzes do envio sem trancos:** pular quadros fazia o WPF largar o ritmo da tela (16 e 31 ms alternados), e as luzes balançavam junto com o olhar. Agora a esfera é redesenhada em todo quadro e as luzes cruzam por trás em linha reta. Na contagem do envio, a 144 Hz: p95 de 31 para 14 ms. Custa mais processador enquanto o Orb está em cena (enviando, de uns 25% para 70% de um núcleo); parado segue zero. `--orb --live` confere.
- ✅ **Vídeo não é música:** "Vídeo pausado", "Próximo vídeo"; entende "pausar o vídeo" e parecidos, também pela IA; "Para agora" sugere o pedido certo. Sem próximo ou anterior no player, ele diz que não dá.
- ✅ **Vários pedidos numa frase (`OrbGrammar.ResolveAll`, `OrbAi.AskAsync`):** "pause o vídeo e abra o Spotify" fazia só o primeiro, porque o modelo do Groq chama uma ferramenta por resposta. Frases da lista ligadas por "e", "depois" ou vírgula são feitas na ordem, sem IA; nas outras, a IA é perguntada de novo até não faltar nada (até cinco ações). Um pedido simples não paga essa espera. Se um falha, os outros seguem e o Orb diz qual. A lista também aceita "pause", "abra", "silencie".
- ✅ **Dispensar o Orb (`OrbVerb.Dismiss`):** "dispensar", "só isso", "mais nada", "pode ir" e parecidos fecham na hora, sem esperar o silêncio nem a IA. Com um pedido ou mensagem em andamento, ele termina, responde e sai sem perguntar se quer mais; quem desiste é "cancelar".
- ✅ **Fala maior que a frase reconhecida:** o Windows podia dar por entendido só "pausar o vídeo"; agora conta o tempo das palavras, e o resto vai para a IA.
- ✅ **Orb mais leve com a mesma imagem (`OrbGlow`, `OrbBody`, `Dim`):** a névoa é desenhada com metade da resolução e as luzes nítidas por cima, em resolução cheia; a transparência foi para a tinta, porque cada `PushOpacity` abria uma imagem intermediária. Sem placa de vídeo, o balão inteiro caiu de 97 para 17 ms (ouvindo) e de 150 para 22 ms (enviando).
- ✅ **Máquina que não acompanha:** a névoa e o contorno do Orb seguem `MotionHost.Quality` e diminuem o ritmo sozinhos; a esfera continua em todo quadro. Uma tela de 60 Hz no ritmo certo agora recupera a qualidade.
- ✅ **Mixer sem travar (`MixerService.ReadAside`):** a lista de saídas e os ícones são lidos fora da interface. Primeira abertura de 365 para 22 ms; aberto, ele também parava a interface a cada 6 s.
- ✅ **Réguas novas:** `--paint` (custo de desenho sem placa de vídeo), `--orb --cost` e `--software`.
- ✅ **Medido na tela, versões alternadas:** sem placa de vídeo, o Orb foi de 34–39 para 89–92 quadros/s; com placa, os mesmos quadros e uns 10% menos processador ao ouvir e enviar. `--orb-page`, `--orb --live` e o `--gate` de repouso passaram.
- ⚠️ **Não verificado:** um PC fraco de verdade; `--software` só imita a falta de placa de vídeo, com o mesmo processador.
- ⚠️ **Não verificado:** touchpad de verdade na barra, a esfera com voz real no microfone, um envio real pelo WhatsApp, um vídeo real pausado pela voz, "dispensar" dito no microfone e vários pedidos com a IA de verdade.

## Etapa 117 — Versão 4.7.0

- ✅ **Versão 4.7.0 no `TzOrbity.csproj`** e em `Core/Changelog.cs`, com as Etapas 115 e 116.
- ⚠️ **Não verificado:** a atualização de uma 4.6.0 instalada para a 4.7.0.

## Etapa 118 — Revisão geral do código

- ✅ **Volume na saída certa (`AudioService.FollowOutput`):** o serviço guardava a saída padrão da abertura; ao trocar para o fone, a barra, o mudo, o Orb e a paleta mexiam na antiga. Agora segue o aviso do Windows. `SetLevel` tira do mudo em todos os controles, como já era na página Sistema.
- ✅ **"Atualizar agora" (`UpdateService`):** o app podia fechar com o download pela metade e reabrir na mesma versão. A atualização só fica pronta depois de baixada; o clique espera o download em curso, e a falha aparece na tela.
- ✅ **Agenda ICS (`CalendarService`):** `BYDAY` com posição, `BYMONTHDAY`, `BYMONTH`, `BYSETPOS`, `WKST`, quinzenal por semana do calendário, dia 31 sem virar 28, `UNTIL` só com data, `STATUS:CANCELLED`, `DURATION`, lembrete dentro do evento, fuso entre aspas e recorrência na hora de parede do fuso de origem.
- ✅ **Timer (`TimerBegin`):** começar outro pela ilha, pela paleta ou por `--timer` herdava o tempo já corrido. `--timer … --pause` e `--stop` não mudam mais a duração.
- ✅ **Imagem fixada:** a cópia saía da prévia de 1024 px, menor ou ampliada; agora vem do disco. O aviso da própria cópia é reconhecido pelo número de sequência do Windows, não por um contador que podia ficar preso.
- ✅ **Ambiente:** se a saída de som cai, ele reabre sozinho em vez de ficar "tocando" mudo.
- ✅ **Arquivos detectados:** espera até 3 h quem está gravando (antes, 30 s e um erro no registro); quem só lê não segura o aviso, e pasta nova não vira erro.
- ✅ **Interface:** as barras de brilho da página Sistema não são trocadas no meio do arrasto; um deslize que termina fora da ilha não engole o clique seguinte; as notas criadas pelo Orb entram na lista; o balão "Voltando para a versão…" faz o que diz.
- ✅ **Robustez:** letra com número absurdo, sondagem de agentes e da página Sistema com falha isolada, objetos de som e de processo soltos a cada leitura, microfone do chamado fechado mesmo se o desligarem enquanto abre, comparações de texto sem depender do idioma do Windows.
- ℹ️ **Teste instável:** "todos os widgets abrem e fecham sem erro" falhou uma vez no CI; a causa não apareceu, e agora ele diz qual foi o erro.
- ⚠️ **Não verificado:** troca real de fone ou caixa com o app aberto, queda real da saída no Ambiente, uma atualização real interrompida, cópia de imagem fixada colada em outro programa e agendas reais do Google ou Outlook. A gramática e o cérebro do Orb (`OrbGrammar`, `OrbBrain`, `OrbText`), `CallPrint` e `Cards` foram conferidos só pelos testes, sem leitura linha a linha.

## Etapa 119 — Versão 4.7.1

- ✅ **Versão 4.7.1 no `TzOrbity.csproj`** e em `Core/Changelog.cs`, com a Etapa 118.
- ⚠️ **Não verificado:** a atualização de uma 4.7.0 instalada para a 4.7.1.

## Etapa 120 — O app se chama TzOrbity

- ✅ **Um nome só, em tudo que se vê e no código:** namespace, projetos, `TzOrbity.exe`, ícone, textos, scripts, CI, documentos e novidades. O instalador e o portátil também saem com o nome novo (`release.ps1`).
- ✅ **Compatibilidade num lugar só (`Core/Rebrand.cs`):** a lista de nomes anteriores e o id da instalação. Serve para trazer dados, backups, início com o Windows e hooks do Claude Code de quem vem de qualquer versão anterior.
- ✅ **Quem passou por duas trocas de nome** tem duas pastas antigas: vale a que estava em uso. "Voltar para a versão X" pausa as atualizações na pasta que aquela versão lê.
- ✅ **Versão 4.8.0 no `TzOrbity.csproj`** e em `Core/Changelog.cs`. Na Store o nome já está reservado, e o pacote usa a identidade nova.
- ✅ **Verificado:** release montado sem envio, pacote MSIX montado e troca da 4.7.1 portátil pela 4.8.0 com o `Update.exe`.
- ⚠️ **Não verificado:** a primeira abertura numa instalação real (cópia dos dados e início com o Windows, cobertos só pelos testes), o download pelo GitHub e o envio dos arquivos renomeados pelo `vpk upload`.

## Etapa 121 — Marca nova e ajustes para a Store (4.8.1)

- ✅ **Ícone e logo novos, com as artes do dono do projeto** (`Assets/marca/`). Até 48 px o Tz ocupa mais do quadro (`Assets/icon-mini.png`).
- ✅ **Aviso sobre a IA (regra 11.16 da Store):** bandeira ao lado de cada resposta escrita por IA e botão em Configurações, "E aí, Orb". Abre uma issue; o texto da resposta não vai no endereço.
- ✅ **Sem "Dynamic Island"** na descrição do pacote e do executável.
- ✅ **Verificado:** 1666 testes, `--smoke` e o MSIX 4.8.1 montado.
- ⚠️ **Não verificado:** o pacote instalado (a assinatura é da Store).

## Etapa 122 — Primeira abertura, jogo de verdade e nomes em português (4.9.0)

- ✅ **Apresentação (`Ui/Pages/Welcome.cs`):** depois do cometa, a ilha convida ("Sua ilha está pronta"). São quatro passos no Início: como abrir, quais seções ficam na barra (vale na hora), como falar com o Orb e a pergunta sobre a internet, que continua obrigatória. "Pular" leva a ela. Para rever: Configurações, Geral, "Apresentação da ilha".
- ✅ **Modo jogo só em jogo (`Services/GameSense.cs`):** vale a lista da Barra de Jogos do Windows, as pastas das lojas e o Direct3D exclusivo. Vídeo e trabalho em tela cheia não cortam animações nem pausam consultas; com a ilha escondida, os avisos esperam. Quem não for reconhecido entra pelas Exceções.
- ✅ **Um nome por seção:** Inbox virou Notificações e Mirror virou Espelho, na barra, nos widgets, nas Configurações e no README.
- ✅ **Verificado:** testes, `--smoke` e `--welcome --live` (convite, passos, seções e resposta) no segundo monitor.
- ⚠️ **Não verificado:** instalação nova num PC limpo; um jogo real entrando no modo jogo por esta versão.

## Etapa 123 — Atalhos sem caminho digitado e Calendário novo (4.9.0)

- ✅ **Atalhos (`Ui/Pages/ShortcutsView.cs`, `Services/ShortcutBook.cs`):** "Adicionar" abre uma busca nos programas instalados; um clique cria. Aceita também site, pasta colada (oferece os programas de dentro dela), caminho sem o `.exe`, "Escolher arquivo" e arrastar para a aba. O `.lnk` arrastado vira o programa para onde aponta. Editar e remover ficam no clique direito.
- ✅ **Ícones (`Services/ShellIcons.cs`):** o ícone real de cada programa, lido fora da interface, na página e no widget do Início.
- ✅ **Calendário (`Ui/Pages/AgendaView.cs`):** o mês foi para a linha das abas e os dias ganharam a altura. O destaque é sempre um círculo (de 19 a 36) e desliza até o dia escolhido. Ao lado, o dia em número grande, os eventos em faixas de cor e o campo de evento sempre à vista; sem hora, vale o dia todo.
- ⚠️ **Não verificado:** arrastar um arquivo do Explorador com o mouse; abrir um jogo por um atalho criado na busca.

## Etapa 124 — Responder ao WhatsApp pela ilha (4.9.0)

- ✅ **Resposta no balão, modelo "Conversa" (`Ui/ChatCard.cs`, `Ui/IslandWindow.Reply.cs`):** a mensagem num balão cinza ao lado do retrato, com o símbolo do WhatsApp, e a resposta num balão verde à direita, que cresce com o texto. Enter envia, Shift+Enter quebra a linha, Esc sai. O teclado volta para o programa que o tinha.
- ✅ **Botões que descolam (`Core/Motion/Goo.cs`):** pescoço que estica, rompe e recolhe, como a ilha ao sair do topo. "Não" sai do "Sim"; o "Sim" engole o "Não", vira o balão e solta o enviar; ao enviar, o balão engole o botão e uma luz o atravessa até "Enviada". Na falha, balança e devolve o botão. O desenho sai inteiro de `ChatCard.Pose`, por tempo.
- ✅ **Orb curioso (`Ui/OrbSpy.cs`):** mini Orb que sai de trás do balão verde, segue o cursor do texto com os olhos, é empurrado quando o balão cresce e corre atrás quando encolhe. Gestos novos em `OrbActs`: Read, Giggle e Innocent; `OrbActs.Reading` escolhe a reação (risada, carinho, "Orb", "?", "!"). Com o mouse em cima, disfarça. O texto não é guardado nem sai do cartão. Dorme depois de 8 s sem novidade. Opção "Orb curioso" em Notificações; some também com os olhos desligados.
- ✅ **O que pode dar errado:** nome repetido pergunta qual; falha guarda o texto e deixa tentar de novo; na dúvida se foi, não oferece reenviar. O rascunho fica por pessoa, só na memória. Outro aviso não toma o lugar da resposta.
- ✅ **Avisos do Windows sem MSIX (`Services/WindowsNotificationService.cs`):** a exigência de pacote era do código, não do Windows. A leitura é por consulta (1,5 s; ~1,3 ms de processador cada). Com os avisos do Windows desligados, o estado diz isso e a consulta cai para uma a cada 30 s.
- ✅ **Onde mais:** botão "Responder" na página Notificações; opção, exemplo e atalho para o Windows em Configurações, Notificações.
- ✅ **Agenda do Início centralizada** nas duas abas.
- ✅ **Verificado:** testes, `--smoke` e `--banner --reply --live` (todo o fluxo na tela, com um WhatsApp de mentira).
- ✅ **Aviso real do Windows até o balão:** conferido em 25/12/2026 (`Tests -- --windows-notice`), depois de religar os avisos que o SapphireOS desliga: `WpnService` em automático, `ToastEnabled` = 1 em HKLM, sem `DisableNotificationCenter`, e `WpnUserService` reiniciado.
- ⚠️ **Não verificado:** uma mensagem real do WhatsApp chegando e sendo respondida, nem o formato do título em grupos.

## Etapa 125 — Atualização que não volta por engano (4.9.1)

- ✅ **Causa:** logo depois de publicar, a lista de Releases do GitHub alterna entre a nova e a antiga. Com `AllowVersionDowngrade`, a 4.9.0 recém-instalada viu só a 4.8.1 e a baixou como se a 4.9.0 tivesse sido retirada.
- ✅ **Correção (`UpdatePlan.WithdrawnAsync`):** versão menor só vale se o Release da versão instalada responder 404. Publicado, sem resposta ou limitado: fica como está. Para retirar uma versão ruim, agora é preciso apagar o Release dela (`docs/VELOPACK.md`, seção 6).
- ✅ **Verificado:** testes, e o endereço real do GitHub (200 para a 4.9.0, 404 para uma versão que não existe).
- ⚠️ **Não verificado:** o caso numa instalação de verdade. Quem está na 4.9.0 ainda não tem a correção.

## Etapa 126 — Conectar Codex e Cursor (4.10.0)

- ✅ **Lista única:** Integrações → Agentes de IA tem "Conectar um agente", com a escolha (Claude Code, Codex, Cursor) e um só botão Conectar/Desconectar.
- ✅ **Codex:** quatro hooks em `~/.codex/hooks.json`. Se falta a aprovação dentro do Codex, a ilha explica onde fazer. Lido sem erro pelo Codex 0.179 em pasta isolada.
- ✅ **Cursor:** começo e fim. Não há hook de permissão nele.
- ✅ **Corrigido:** o Cursor também roda os hooks do Claude Code, e a ilha anunciava o agente errado. Um aviso de trabalho vencido também não vira mais "Agente concluiu a atividade".
- ⚠️ **Não verificado:** um pedido de verdade no Codex conectado; nada foi testado no Cursor, que não está instalado aqui (só a documentação e as linhas de comando).

## Etapa 127 — A foto de quem escreveu no WhatsApp (4.11.0)

- ✅ **Foto no balão:** entra no lugar das iniciais, com o símbolo do WhatsApp. O leitor de avisos do Windows só dá os textos; o endereço da foto vem do banco local de avisos (`wpndatabase.db`), pelo número do aviso (`Services/ToastPhoto.cs`).
- ✅ **Sem atrasar o aviso:** o balão abre na hora e a foto aparece quando chega. Sem foto, com o conteúdo oculto, ou se o Windows mudar o formato do banco, ficam as iniciais.
- ✅ **Verificado:** testes, `balao-foto.png`, um aviso próprio (mesmo número no leitor e no banco) e dois endereços reais de foto do WhatsApp, que responderam.
- ⚠️ **Não verificado:** uma mensagem real chegando com a ilha nova aberta, nem a foto em grupos.

## Etapa 128 — Ícone de cada aplicativo e rolagem mais suave (4.12.0)

- ✅ **Ícones (`Services/AppLogo.cs`):** pelo identificador do aviso, procura no menu Iniciar, no registro (`AppUserModelId`), na cópia que o Windows faz do ícone da bandeja e no logotipo do pacote. Sem nenhum, fica o sino. Marcas de IA seguem com o desenho da ilha.
- ✅ **Balão:** nasce com o ícone (espera até 0,3 s por ele) e com a luz na cor dele.
- ✅ **Rolagem (`SmoothScroll`):** um clique andava 228 px, mais que a altura da lista (~190). Agora anda 42% do que está à vista, até 110, com mola sem balanço. Vale para todas as páginas, a janela de Configurações, os seletores e as fileiras que rolam para os lados.
- ✅ **Bordas (`SoftScroll`):** a faixa caiu de 32 para 18 px, com menos desfoque.
- ✅ **Verificado:** testes, `balao-apps.png`, a página Notificações com `--demo --apps` e `--sections` na tela (ritmo dos quadros).

## Etapa 129 — Mini ilha do download (4.12.0)

- ✅ **Mini ilha (`Ui/DownloadMini.cs`, `Ui/IslandWindow.Download.cs`):** uma bolinha ao lado da pílula, com a porcentagem no meio e o progresso na borda. Descola da ilha esticando, termina verde e volta para dentro. A barra e os textos de download saíram da pílula: música e timer ficam como estão.
- ✅ **Porcentagem de verdade (`Services/DownloadSize.cs`):** o total vem da anotação do próprio navegador. Sem ele, a mini ilha mostra uma seta e uma luz girando.
- ✅ **Aviso "Novo download":** espera a mini ilha mostrar que terminou.
- ✅ **Mouse:** tamanho e velocidade ao passar; o clique abre a pasta.
- ✅ **Verificado:** testes, `--download` (folhas) e `--download --live` (arquivo simulado na tela, 10 ms por quadro); o total foi lido de downloads reais no Chrome e no Zen, em perfis de teste.
- ⚠️ **Não verificado:** Edge, Brave, Vivaldi, Opera e Firefox, que usam os mesmos formatos; dois monitores com escalas diferentes.

## Etapa 130 — Mini ilha com o tamanho (4.12.1)

- ✅ **Cápsula no lugar da bolinha:** porcentagem à esquerda e, em duas linhas, quanto já baixou e o total. O progresso anda pela borda a partir do meio do topo. Sem o total: seta e quanto já baixou.
- ✅ **Movimento:** sai da ilha como gota, rompe e se abre; no fim fecha e volta. A largura fica parada enquanto os números sobem.
- ✅ **Ilha baixa (menos de 30):** tudo em uma linha.
## Etapa 131 — Segurança (4.13.0)

- ✅ **.NET 10** no lugar do 8, pacotes travados (`packages.lock.json`), ações do CI presas ao commit, CodeQL e `SECURITY.md`.
- ✅ **Textos de fora:** avisos limpos e sem botão de ação, no máximo 5 balões a cada 10 s; programas baixados aparecem na pasta em vez de abrir; um texto que rodaria sozinho não é colado num terminal; notas só abrem com o XAML que o editor grava.
- ✅ **Orb:** uma mensagem que a IA tirou de texto longo ou colado espera o Enviar.
- ✅ **Backup de outra pessoa:** o app lista o que age sozinho e pergunta.
- ✅ **Selo das atualizações** (`Core/UpdateSeal.cs`, `tools/selo`): a partir da versão seguinte a esta, só entra um pacote assinado com a chave do dono. Ela nunca é trocada (`docs/VELOPACK.md`, seção 7).
- ✅ **Esconder a ilha em gravações**, links de calendário cifrados, microfone e câmera fechados com o PC bloqueado, travas contra DLL de rede ou de baixa confiança.
- ✅ **Verificado:** testes, harness e um ensaio de atualização com o selo (delta, pacote cheio, volta de versão e cinco ataques) numa cópia isolada, com servidor local.
- ⚠️ **Não verificado:** a atualização pelo GitHub e pelo Setup, o `release.ps1` novo do começo ao fim, o CI com pacotes travados, e bloquear o PC com o microfone ou a câmera em uso.
## Etapa 132 — Novidades com seletor (4.13.1)

- ✅ **Um seletor no lugar da lista:** todas as versões num `Dropdown`. Escolher uma mostra o Ver ao lado; ele abre embaixo o que mudou e vira Fechar. Com uma aberta, escolher outra troca o conteúdo.
- ✅ **`Dropdown.Hint`:** o que aparece enquanto nada foi escolhido.
- ✅ **Verificado:** testes e `--shot shots --settings --tab novidades --pick-version 4.12.0`.
- ✅ **Da etapa 131:** o `release.ps1` novo publicou a 4.13.0 do começo ao fim, o CI passou com os pacotes travados e os arquivos públicos bateram com o selo.
- ✅ **Atualização real 4.13.0 → 4.13.1** no app instalado, por delta e com o selo conferido.

## Etapa 133 — Dados cifrados no disco e backup com senha (4.14.0)

- ✅ **Cifra no disco:** notas, tarefas, agenda, contatos, bandeja, água e foco ficam cifrados com a conta do Windows (DPAPI). Os nomes dos arquivos não mudam; um arquivo legível de versão anterior é cifrado na próxima abertura.
- ✅ **Ajustes:** continuam legíveis; só os links de calendário são cifrados.
- ✅ **Arquivo que não abre:** o app pergunta ao iniciar. "Sim" guarda os arquivos como `.locked-<data>` e segue sem eles; "Não" fecha sem mexer em nada.
- ✅ **Voltar para uma versão anterior à 4.14.0:** o app tenta abrir os dados antes de aplicar a troca ao fechar; se algum não abrir, a troca não acontece. Uma importação à espera entra antes, e os backups automáticos voltam ao formato antigo.
- ✅ **Backup com senha** (`.tzbackup`): PBKDF2-SHA256 com 600 mil iterações e AES-256-GCM; abre em qualquer PC, só com a senha, sem recuperação; mínimo de 10 caracteres; sem os itens fixados.
- ✅ **Backup local e automático:** cifrados com a conta do Windows; os automáticos de versões anteriores são regravados cifrados na abertura.
- ✅ **Testes novos:** `Tests/SecurityVaultTests.cs`, `Tests/SecurityBackupTests.cs` e `Tests/PasswordDialogTests.cs`.
- ✅ **Conferido com o código real da 4.13.1**, em pastas temporárias: atualizar, voltar, restaurar o automático antigo e voltar com uma importação à espera, sem diferença nos dados.
- ✅ **Bateria:** 2097 testes, mais fault, smoke, matriz, fixture, soak e stress, sem falha.
- ⚠️ **Não verificado:** a senha do Windows redefinida à força num PC real; a volta real da 4.14.0 para a 4.13.1 no app instalado; o pacote da Store com uma versão antiga na mesma conta.

## Etapa 134 — O Orb por voz sem IA (4.14.0)

Relato de um usuário em 25/12/2026: "enviar mensagem", "enviar mensagem no whatsapp" e "enviar mensagem para yuri" davam "Não entendi", com a voz ensinada duas vezes.

- ✅ **Causa:** sem IA o Orb só ouve uma lista fechada. "Enviar" não estava nela, e um nome só entrava depois de virar contato. A lição de voz ensina só o chamado, e a página não dizia isso.
- ✅ **Verbos e nomes (`OrbGrammar.Messages`, `Person`, `Names`):** mandar, enviar e escrever em várias formas, nomes comuns no Brasil e quem mandou mensagem há pouco.
- ✅ **"Para quem?" por voz (`OrbGrammar.Answers`):** uma lista só de nomes, trocada enquanto a pergunta está no ar. O texto da mensagem, sem IA, continua sendo escrito na ilha.
- ✅ **Palpite (`OrbService.GuessAsync`):** mensagem mal ouvida pergunta para quem; outro pedido incerto pergunta "Foi isto?" e só vale com "sim" ou repetido. Nada incerto é executado sozinho.
- ✅ **Sobreposição:** chamado no meio de uma resposta do WhatsApp, o Orb aparecia por cima da caixa. Ela agora sai, o rascunho fica guardado e o teclado volta.
- ⚠️ **Não verificado:** o acerto com voz de verdade. O reconhecedor do Windows só aceita microfone; use `--voice leitura`, que agora inclui as frases do relato.

## Etapa 135 — Sistema e Mixer redesenhados (4.15.0)

Pedido de 25/12/2026: as duas seções estavam "muito quadradas e com uma rolagem feia". A 660×240 a seção Sistema não cabia e rolava.

- ✅ **Sistema sem cartões e sem rolar:** conexões em pílulas, aparelhos em anéis e controles em cápsulas com nome e valor dentro (`LevelPill`).
- ✅ **Sem volume em Sistema:** ele já está no Mixer; ali ficam só brilho e contraste das telas que aceitam.
- ✅ **Vários monitores:** até quatro cápsulas aparecem juntas, com o nome da tela; acima disso, um seletor fixo mostra uma tela por vez. Sem aparelhos conectados, as conexões ocupam a coluna inteira.
- ✅ **Mixer:** faders em cápsula de ponta redonda com a % dentro; clicar no ícone do app silencia; o app parado fica mais apagado que o que está tocando.
- ✅ **Volume geral num dial (`LevelDial`):** só o anel se arrasta, e cruzar a abertura não salta de 100% para 0%.
- ✅ **Saídas em botões redondos** com o desenho do tipo que o driver declara (fone, caixa, monitor); o nome aparece sob o dial.
- ✅ **Um controle só (`Ui/LevelControls.cs`):** arraste, roda, teclado e leitor de tela valem para a cápsula e o dial. Substitui o `VFader`.
- ✅ **Testes novos (`--levels`):** contas da cápsula e do dial, e a altura mínima de Sistema com 0 a 4 monitores e 0 a 8 aparelhos.
- ⚠️ **Não verificado:** arrastar com o mouse e trocar de saída com a ilha aberta de verdade; na largura mínima (460) os nomes das conexões saem cortados.
- ✅ **Troca de saída (Mixer):** ordem fixa dos botões, seleção na hora do clique, leitura antiga descartada, nome com o modelo ("BBH621") e ícone de fone também quando o Bluetooth se declara caixa.

## Etapa 136 — O Enviar do WhatsApp (4.14.1)

Relato de 25/12/2026: na 4.14.0 o Orb entende a voz, mas o texto fica escrito no WhatsApp sem ser enviado. No PC do dono do app o mesmo caminho funciona; o registro do outro PC não foi visto, então a causa exata lá não está confirmada. Corrigido tudo o que levava a esse resultado:

- ✅ **Uma tentativa só (`WhatsAppSearch.DeliverAsync`):** se o texto chegava antes de o microfone virar Enviar, a ilha desistia ou apertava o microfone. Agora espera, nunca aperta o microfone e repete o toque perdido.
- ✅ **Pouco tempo:** a conversa tinha 10 s para abrir; agora 25 s.
- ✅ **Campo sem nome (`Whose`):** "Digite uma mensagem", sem o nome, nunca era aceito. Vale se o texto surgiu depois de marcada uma única pessoa; com o nome de outra, nunca.
- ✅ **Pelo número (`ToNumberAsync`):** só abria a conversa com o texto. Agora também envia.
- ✅ **Coberto por outras janelas:** sem resposta em 5 s, o WhatsApp aparece, sem tomar o teclado, e volta para trás depois de enviar.
- ✅ **Registro:** diz em que ponto parou, sem nomes nem texto.
- ✅ **Verificado:** 12 conversas de mentira lidas pela mesma via (`Tests/WhatsAppSendTests.cs`) e um envio real ao número do próprio usuário, em 4,5 s. Não verificado: o PC de quem relatou.
- ✅ **"+ Nova nota" e "+ Adicionar tarefa" (Início):** só abriam a página. Agora criam a nota ou abrem o campo da tarefa. O + da página Tarefas não pedia o teclado, e o que se digitava ia para o programa que estava na frente (`TasksView.StartTask`).
- ✅ **Avisos segurados sem dizer nada (`Hub.Callers`, `HoldReason`):** "Não perturbar com o microfone em uso" vem ligado e contava programas que nunca soltam o microfone. Os conhecidos saem da conta, e os ajustes e o relatório dizem o motivo. É a hipótese para "os avisos não chegam" de um usuário, ainda não confirmada no PC dele.
- ⛔ **Avisos só na ilha pelo registro (`ShowBanner` = 0 por aplicativo):** medido em 25/12/2026, não funciona. O balão apareceu em 25 de 25 leituras, contra 0 do aviso nascido quieto. A central recebeu os dois.

## Etapa 137 — A pessoa certa (4.14.2)

Relato de 25/12/2026: uma mensagem pedida por voz para o Thiago foi para outro contato, "tiago". O envio passou a funcionar na 4.14.1 e deixou a falha à mostra; ela existia desde a primeira versão do Orb.

- ✅ **Causa (`WhatsAppSearch.Run`):** a busca parava no primeiro contato de nome igual ao dito, sem procurar outras grafias. Por voz a grafia é sempre a mesma, então Tiago e Thiago eram um só.
- ✅ **Som (`OrbGrammar.Sound`, `WhatsApp.Spellings`, `WhatsAppSearch.Decide`):** todas as grafias são buscadas antes de decidir. Mais de uma pessoa possível, contando "Daniel" e "Daniel Souza": o Orb mostra os nomes e espera a escolha.
- ✅ **Número guardado:** com nomes de grafias diferentes na tela, não decide mais sozinho.
- ✅ **Toque duplo (`DeliverAsync`):** com o WhatsApp travado, a espera de 3 s entre toques vencia sem ele ter respondido, e o Enviar era apertado de novo. Agora só conta o tempo com a página respondendo, e o campo é relido antes de repetir. Reproduzido com uma página que congela; `--whatsapp` roda só estes testes.
- ⚠️ **Sem explicação:** em 2 de 4 rodadas avulsas, antes e depois da correção, um teste contou 4 toques em vez de 3. Não voltou em mais de 30 repetições.
- ⚠️ **Custo:** cada grafia a mais leva cerca de 1 s.
- ✅ **Verificado:** testes de 18 pares de nomes e um ensaio no WhatsApp de verdade, sem enviar: "tiago" achou duas pessoas e perguntou.

## Etapa 138 — Esc volta ao Início (4.15.0)

Pedido de usuários em 26/12/2026: faltava uma saída rápida de volta ao Início.

- ✅ **Quem abre com o mouse (`Ui/IslandWindow.Escape.cs`):** a ilha não tem o teclado, e o Esc ia para o programa de baixo. Com o ponteiro sobre ela, fora do Início, a ilha registra a tecla no Windows; ao sair o ponteiro, solta em até 0,2 s.
- ✅ **Quem já tem o teclado na ilha:** campo de tarefa, listas e menus abertos usam o Esc primeiro; o que sobra volta ao Início. O texto em andamento fica guardado.
- ✅ **No Início:** o Esc só recolhe se o teclado estiver na ilha, como antes. Com o Início desligado, nada muda.
- ✅ **Não disputa a tecla:** arrastando, com menu ou com a paleta abertos, a ilha não a pede.
- ✅ **Verificado:** `--escape`, com mouse e teclado do Windows, em 7 seções. Não verificado: Espelho, Tarefas com arrasto e outro programa que já tenha registrado o Esc.

## Etapa 139 — Player ainda sem faixa (4.15.1)

Relato de 26/12/2026: ao abrir o Mystify, a ilha avisou de "COMException: O dispositivo não está pronto". O mesmo erro já estava no relatório de outro usuário.

- ✅ **Causa (`MediaService.RefreshAsync`):** o programa se anuncia como player antes de dizer o que toca, e o Windows responde 0x80070015. A ilha contava como defeito, avisava e reiniciava a mídia.
- ✅ **Correção (`NotReady`, `AwaitTrack`):** é uma espera. Pergunta de novo em 1, 2, 4, 8 e 16 s, e depois só quando o player avisar. Os outros erros continuam registrados.
- ✅ **Título do player anterior:** não fica mais na tela enquanto o novo não tem faixa.
- ✅ **Verificado:** `--media-live`, com um player de mentira no Windows: 1 erro sem a correção, nenhum com ela. Não verificado: o próprio Mystify com a versão nova.
