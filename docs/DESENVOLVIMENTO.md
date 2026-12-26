# TzOrbity

Dynamic Island para Windows 10/11 (x64). C# · WPF · .NET 10.

## Como compilar e instalar
    dotnet run                                  # testar
    dotnet publish -c Release -r win-x64 -o publish   # gera publish\TzOrbity.exe (arquivo único)
    tools\vpk.exe pack -u TzIsland -v 2.7.0 -p publish -e TzOrbity.exe -i Assets\TzOrbity.ico -c win -o releases
Rode `releases\TzIsland-win-Setup.exe` para instalar. Detalhes de empacotamento, publicação no
GitHub Releases e atualização automática (Velopack): **docs/VELOPACK.md**. O `installer.iss` é legado e não é usado pelo release.

## Arquitetura
    Core/       configurações (JSON), barramento de eventos (Hub), motor de mola (Motion), P/Invoke, IPC
    Services/   integrações com o Windows: mídia (SMTC), bateria, volume/microfone (Core Audio),
                brilho (WMI + DDC/CI), Bluetooth, arquivos, notificações, câmera, voz (Orb), clima, agenda, foco
    Ai/         monitor de agentes: um adaptador independente por provedor (IAgentAdapter)
    Ui/         janela da ilha, kit de estilos, páginas (uma por módulo) e janela de configurações
Os módulos são configurados em Configurações > Módulos. O serviço de mídia também atende à pílula e ao Início, mesmo com a página desligada.

## Animação "estilo Apple"
Tamanho, raio dos cantos, entrada do conteúdo e o indicador da barra inferior usam **molas amortecidas**
(`Core/Motion.cs`), não curvas fixas: há overshoot sutil, a velocidade é preservada se você interromper
(entrar e sair rápido não "trava"), e o conteúdo entra em cascata com atraso. O loop de animação só roda
enquanto algo se move (consumo ocioso ≈ 0). Botões têm "squish" ao clicar e rolagem tem inércia.
Para desligar tudo: Configurações > Movimento > Animações. A ilha também obedece à preferência “Efeitos de animação” do Windows (*Configurações → Acessibilidade → Efeitos visuais*; com ela desligada, a página *Movimento* mostra um botão que abre essa tela); se ela estiver desligada, o app fica sem molas — religue nas duas telas para testar.

## Ambientação e fontes
- Fontes Inter estáticas embutidas (`Fonts/Inter-Regular.ttf`, `Inter-Medium.ttf`, `Inter-SemiBold.ttf`, `Inter-Bold.ttf`, licença OFL em `Fonts/LICENSE-Inter.txt`). A antiga `Manrope.ttf` (variável, com peso sintetizado pelo WPF) foi removida do projeto; não use uma fonte variável para pesos diferentes.
- Sons da Ambientação sintetizados em tempo real; para trocar por gravações, coloque `rain.mp3`, `forest.mp3`, `cafe.mp3`, `office.mp3`, `lofi.mp3`, `fire.mp3`, `stream.mp3` ou `waves.mp3` na pasta `Sounds\` ao lado do executável.

## Linha de comando (scripts e hooks)
    TzOrbity.exe --notify "Título" "Texto"
    TzOrbity.exe --agent claude --state working|needs_input|done|idle --message "..." [--progress 40]
                 [--usage-session 62 --usage-weekly 30]

Controle local (AutoHotkey, Stream Deck, atalhos do Windows, scripts):

    TzOrbity.exe --timer 25m [--pause|--stop]      # 90s, 1h30m, 45 (min)
    TzOrbity.exe --dnd on|off|toggle
    TzOrbity.exe --volume 40|+5|-5     ·   --mute on|off|toggle
    TzOrbity.exe --page media|focus|system|...
    TzOrbity.exe --media play|pause|next|prev|toggle

Tudo vai pelo mesmo pipe nomeado (`Ipc.PipeName`): a segunda instância repassa o comando à
principal e encerra. Nada de HTTP aberto nem porta na rede.

## Monitoramento de agentes de IA (sem dados inventados)
O app mostra apenas o que consegue **de fato** saber:
- **Processo aberto**: Claude Code, Codex, Cursor, Ollama, LM Studio.
- **Ollama / LM Studio / endpoints próprios**: consulta HTTP local (`/api/ps`, `/v1/models`) — mostra se está online e os modelos carregados.
- **Claude Code**: sem configurar nada, o app lê o **fim** do arquivo de sessão (`~/.claude/projects/<pasta>/<guid>.jsonl`)
  e mostra o que está em andamento (editando, lendo, executando comando), pergunta ou plano aguardando resposta, tarefa
  concluída e o nome do projeto (`Ai/ClaudeSession.cs`). O formato não é documentado e pode mudar. Arquivos de subagentes
  são ignorados. **Pedidos de permissão** não aparecem no arquivo (a ferramenta fica como "em andamento"): só com hooks.
- **Estado exato (trabalhando / precisa de você / concluído)**: via **hooks**, que chamam o `--agent` acima.
- **Limites de uso (anéis de sessão/semana)**: não existe API pública e oficial para isso nessas ferramentas, então os anéis
  ficam como "—" até que *você* alimente com `--usage-session/--usage-weekly` a partir de uma fonte que você tenha.
  Com valores recebidos o app alerta em 80% e 95% e avisa quando o limite de sessão renova.

### Exemplos de hooks (confira o formato atual na documentação de cada ferramenta)
**Configurações → Integrações → Conectar um agente** (ou `TzOrbity.exe --connect-claude|codex|cursor`; desfaz com
`--disconnect-...`). Tudo em `Ai/AgentHooks.cs`; o resto do arquivo de cada agente é preservado.

| Agente | Arquivo | Eventos | Permissão |
|---|---|---|---|
| Claude Code | `~/.claude/settings.json` | `Notification`, `Stop` | sim |
| Codex | `~/.codex/hooks.json` (ou `CODEX_HOME`) | `UserPromptSubmit`, `PermissionRequest`, `Stop`, `Interrupt` | sim |
| Cursor | `~/.cursor/hooks.json` | `beforeSubmitPrompt`, `stop` | não existe esse hook |

- **Codex:** só roda um hook depois que a pessoa o aprova (Configurações → Hooks, ou `/hooks`). A ilha lê a aprovação no
  `config.toml` para dizer que falta, e nunca a grava. O `notify` do `config.toml` fica livre: o próprio Codex o usa.
- **Cursor:** roda também os hooks do `~/.claude/settings.json`. Pela variável `CURSOR_VERSION`, `--agent claude` vindo dele vira
  `cursor`, e o segundo aviso do mesmo fim é descartado. O `stop` dele também dispara quando a pessoa interrompe.
- O Gemini CLI tem hooks, mas ficou de fora: a documentação não cobre o Windows, e parte dos usuários migrou para outra ferramenta.

Claude Code: grava em `~/.claude/settings.json` os eventos `Notification` (pedido de permissão) e `Stop`, preserva o
resto do arquivo e guarda a versão anterior em `settings.json.tzorbity.bak`. `UserPromptSubmit` fica de fora: o texto genérico
dele esconderia o andamento lido da sessão (`Ai/AgentHooks.cs`).

## Privacidade
Tudo local em `%AppData%\TzOrbity`. Internet para clima (Open-Meteo), links ICS que você configurar e, se você ligar uma, a IA do Orb (ver `docs/SEGURANCA.md`).
Câmera só enquanto o Mirror está ligado; microfone só enquanto você fala com o Orb, ou sempre, se
ligar "Escutar sempre"; a voz é reconhecida no próprio PC.
Depois de uma resposta falada, ele ouve mais uns 8 s sem o chamado (dá para desligar).
Com a IA ligada, vai para ela uma fala por chamado (e por essa escuta) ou o que foi escrito para o Orb, só quando a lista não entende; nada é gravado em disco.

## Verificação visual (`--shot`)

Renderiza a ilha em PNG no estado pedido, sem animar e sem passar pelo mutex/bandeja/serviços —
útil para conferir layout depois de mexer em UI, inclusive em escala (equivalente a DPI maior):

```bash
TzOrbity.exe --shot shots --state collapsed
TzOrbity.exe --shot shots --state expanded --page media --scale 1.5
TzOrbity.exe --shot shots --state expanded --page home --style classic
TzOrbity.exe --shot shots --state expanded --page home --look liquid   # tema sem mexer nas preferências
TzOrbity.exe --shot shots --state expanded --page home --welcome      # primeira execução: a pergunta sobre a internet
TzOrbity.exe --shot shots --settings --tab diagnostico --scale 1.5      # janela de Configurações, uma página
TzOrbity.exe --shot shots --settings --tab all --scale 1.25             # todas as páginas; repouso.txt diz se algo segue animando
TzOrbity.exe --shot shots --settings --tab aparencia --scroll 620       # página já rolada até a seção de baixo
TzOrbity.exe --shot shots --settings --tab geral --search som           # resultados da busca
TzOrbity.exe --shot shots --settings --tab integracoes --orb-ai groq --scroll 900   # ajustes da IA do Orb: groq, gemini ou custom (sem chave)
TzOrbity.exe --shot shots --settings --tab all --win 940x560            # janela no tamanho mínimo
TzOrbity.exe --shot shots --state collapsed --live-media --live-pomo    # ilha recolhida com faixa de mentira e timer
```

As páginas são `aparencia`, `movimento`, `comportamento`, `recolhida`, `modulos`, `foco`, `midia`, `notificacoes`,
`integracoes`, `orb`, `geral`, `novidades`, `atalhos`, `jogos`, `privacidade` e `diagnostico` (número a partir de 0 também vale).

Saída: `shots\<estado>[-página]@<escala>x.png` (a pasta `shots/` está no `.gitignore`).
Limitação: os serviços não sobem nesse modo, então widgets de sistema aparecem com valores padrão.

### Matriz de DPI (roda sem abrir janela)

```bash
TzOrbity.exe --shot shots --state expanded --page mixer --demo          # seção cheia, com dados de mentira (nada real é lido)
TzOrbity.exe --shot shots --orb [--live]      # olhos e aura do Orb quadro a quadro; --live mede e fotografa na tela, com voz de mentira e sem microfone
TzOrbity.exe --shot shots --orb --cost      # gasto do Orb na tela, em % de um núcleo, por thread; não funciona com um jogo em tela cheia
TzOrbity.exe --paint                       # custo de desenhar cada parte sem placa de vídeo, em ms; fora da tela
# --software em qualquer ferramenta: desenha na tela sem placa de vídeo, como num PC fraco
TzOrbity.exe --shot shots --news --live   # aviso de novidades na tela, clique e bolinhas; sem --live, vale para as fotos com --settings ou --page
TzOrbity.exe --shot shots --banner [--live]   # balão de notificação quadro a quadro; --live mede e fotografa na tela
TzOrbity.exe --shot shots --state expanded --page ai --live-agents      # agentes de IA reais deste PC
TzOrbity.exe --bench 10 --expanded --animate --gate                     # com animações, mesmo desligadas no Windows
TzOrbity.exe --shot shots --state expanded --page media --battery 15    # anel da bateria: 0 a 100, 80+ (carregando) ou none (PC sem bateria)
TzOrbity.exe --shot shots --cycle shots --offscreen --cover --anim elastic --motion expressive --collapse smooth   # abrir, trocar de página e recolher, quadro a quadro
TzOrbity.exe --shot shots --state expanded --page home --tiles diario:timer,sound   # widgets do Início escolhidos (ou trabalho:…), sem gravar
TzOrbity.exe --shot shots --state expanded --page home --edit [galeria]  # Início em edição com o painel de widgets; galeria = com uma vaga
TzOrbity.exe --shot shots --state expanded --page home --edit --kind focus   # o painel já filtrado: media, plan, focus, day ou system
TzOrbity.exe --shot shots --tray                                        # tela real: o painel muda de altura com o filtro (não usa mouse, teclado nem foco)
TzOrbity.exe --shot shots --state expanded --page orb --orb-error idioma    # avisos do Orb: idioma, fala, microfone, preparando ou outro
TzOrbity.exe --shot shots --voice    # carga do reconhecimento de voz sem segurar a ilha, programas instalados na lista de frases e leitura das telas (não abre o microfone)
TzOrbity.exe --shot shots --voice ouvir     # ABRE o microfone por cerca de um minuto: escuta constante, a lição da voz (abre e desiste), renovação (também no meio de um pedido) e fechamento. Não executa nem mostra o que ouvir
TzOrbity.exe --shot shots --voice chamado   # mede o chamado ensinado com as vozes do Windows, em silêncio e sem microfone: acertos, com ruído, e enganos com outras frases
TzOrbity.exe --shot shots --voice leitura   # VOCÊ lê 11 frases que aparecem na tela, com a sua voz e o seu microfone, e sai o placar. Não executa nada. No PowerShell, termine com | Out-Host
TzOrbity.exe --shot shots --voice whatsapp "Nome"   # no WhatsApp de verdade, faz tudo menos apertar Enviar e mostra quem ficou na frente. Numa build Debug, com "enviar" no fim, ENVIA "Teste do Orb às …"
TzOrbity.exe --shot shots --voice whatsapp-ilha "Nome"   # só na build Debug: ENVIA quatro mensagens de teste a essa pessoa pelo caminho da ilha (texto, listas, parágrafos) e confere as linhas no campo
TzOrbity.exe --shot shots --voice troca     # ABRE o microfone por uns 45 s, em silêncio: a sessão que substitui outra recebe som como a aberta do zero, e o vigia percebe quando não?
TzOrbity.exe --shot shots --state expanded --page orb --orb-topic 1         # cartão de comandos em outro assunto (0 a 6; com --demo, 7 é a pergunta "Qual Marina?")
TzOrbity.exe --shot shots --voice brilho    # MUDA o brilho das telas por uns 10 s (valor, contínuo e "mais"), lê de volta do aparelho e devolve o original
TzOrbity.exe --shot shots --state expanded --look liquid --behind claro --opacity 85   # vidro sobre fundo claro, escuro ou foto
TzOrbity.exe --shot shots --glass-live                                  # tela real: minimizar a janela de trás não a deixa no vidro
TzOrbity.exe --shot shots --camera                                      # webcam: confere a troca de cada resolução, sem iniciar o vídeo
TzOrbity.exe --shot shots --sections                                    # tela real: Espelho crescendo com quadro sintético (sem ligar a câmera) e ritmo da rolagem
TzOrbity.exe --shot shots --orb-page                                    # tela real: a roda na barra anda um ícone por clique; o Orb se mexe, atende uma sugestão de mentira e adormece (sem mouse, teclado nem microfone)
TzOrbity.Tests.exe --media-live                                         # um player de mentira aparece no Windows por uns 8 s, ainda sem faixa: a ilha espera, sem erro
TzOrbity.exe --shot shots --escape                                      # tela real, MEXE no mouse e aperta Esc por uns 20 s: a volta ao Início de cada seção e de quem é a tecla
TzOrbity.exe --shot shots --home-edit                                   # tela real: atalho de edição do Início, Esc e a marca que abre os ajustes
TzOrbity.exe --shot shots --hop [--open]                                # tela real: chiclete na troca Clássico/Flutuante
TzOrbity.exe --shot shots --matrix --state expanded     # 4 DPIs x Clássico/Flutuante = 8 PNGs + relatório
```

A matriz usa `IslandWindow.RenderOnly`: a janela é criada fora da tela, sem `Place()`, sem atalhos
globais, sem o halo e sem captura de tela. Nada aparece no desktop, então ela roda em CI
(`.github/workflows/windows.yml`) e pode ser executada enquanto o app está em uso. O relatório é
`dpi-report.txt`; cada linha mostra DIPs, pixels e a fração de pixels desenhados. Se um caso sair em
branco (arquivo criado, imagem vazia) ou com tamanho diferente do esperado, o processo sai com
código 1 — é o que o workflow lê. Por não copiar a tela, o vidro sai sem o fundo capturado: o
PNG serve para conferir geometria, silhueta e contraste, não o desfoque.

### Estabilidade (roda sem abrir janela)

```bash
TzOrbity.exe --soak        # 3 rodadas
TzOrbity.exe --soak 5      # N rodadas (2 a 20)
TzOrbity.exe --soak 2 --defaults --stress --out soak-stress.txt   # Fase 11.2: estresse ampliado
TzOrbity.exe --endurance 1 --defaults --out endurance-1h.txt      # Fase 11.1: corrida longa (horas)
TzOrbity.exe --fault --defaults                                   # Fase 11.3: exceção real (construtor, Shown, Hidden)
```

Repete a volta completa pela ilha - todas as páginas, os estados recolhido/expandido/banner, os dois estilos
e os três temas - em memória (`RenderOnly`) e compara handles GDI/USER, heap gerenciado depois do GC e
erros contra a amostra depois do aquecimento. Crescimento acima da folga (`Core/Soak.cs`: 8 handles, 8 MB)
ou erro novo faz o processo sair com código 1. Relatório em `%AppData%\TzOrbity\soak.txt` e no console.
Roda no CI (`--soak` é offscreen e não toca no `settings.json`). `--stress` acrescenta inversões, avisos,
trocas de aba, mudanças de aparência e suspensão simulada; `--endurance` mede horas com a régua de
`Core/Endurance.cs`; `--fault` injeta exceções no construtor, em `Shown` e em `Hidden` de uma página e confere
o isolamento, o aviso único, o Diagnóstico e que a página volta a abrir. `--stress` e `--fault` também rodam no CI (`--endurance` não roda no CI). Detalhes e
resultados em `docs/PERF.md`.

## Testes

```bash
dotnet run --project Tests
```

Runner próprio (sem pacote externo); o total de casos é o número que o `Tests/` imprime no rodapé
(`dotnet run --project Tests -c Release`, total no rodapé): tarefas recorrentes, molas, perfis de intensidade, geometria do notch, cascata
radial, backup (round-trip, zip malicioso, manifest e esquema mais novo), agenda (RRULE/COUNT/EXDATE/
RECURRENCE-ID/TZID), rotação do log, durações da CLI e agrupamento do diagnóstico. Sai com código 0
quando tudo passa. O workflow `.github/workflows/windows.yml` roda build + testes em `windows-latest`
em todo push e pull request.

## Desempenho

```bash
TzOrbity.exe --bench 10              # recolhido
TzOrbity.exe --bench 10 --expanded   # expandido
TzOrbity.exe --bench 18 --defaults --no-media --listen          # ABRE o microfone: custo de "Escutar sempre", com o reconhecimento do Windows à parte
TzOrbity.exe --bench 18 --defaults --no-media --listen trocas   # o mesmo trocando o reconhecedor a cada 5 s: a memória acumula?
```

Imprime CPU do processo, RAM privada e p95 de quadro, e grava em `%AppData%\TzOrbity\bench.txt`.
Baseline medido e guarda de regressão: **docs/PERF.md**. Os três números também aparecem em
Configurações → Diagnóstico.

## Configurações > Módulos (listas arrastáveis)

Duas listas em Configurações com o mesmo gesto — os módulos da barra da ilha e os cartões da página Início — e, desde
a Etapa 47, também os próprios ícones da barra, dentro da ilha. O que as diferencia está num lugar só, o `DragGroup`
(formato do arraste, ordem atual, gravação e palavras do menu); o resto vive em `Ui/DragList.cs`.

- `DragCard` desenha o cartão (alça, ícone, nome, interruptor), o menu do botão direito e as setas do teclado.
- `DragList.Attach` liga o **painel inteiro** ao arraste: aceita o item no vão entre dois e no espaço livre, calcula o
  índice de inserção pela posição do ponteiro (metade de cima/baixo em lista vertical, esquerda/direita nos cartões),
  acende o vizinho como destino e rola a lista perto das bordas. O `AllowDrop` mora aqui, não no item — sem ele o WPF
  entrega o arraste ao painel de trás (que só aceita arquivos) e o cursor vira o sinal de bloqueio.
- `DragList.DragSource` é o que faltava para um item que também é botão: o arraste só começa depois de 6 px, então
  clicar continua clicando. Na barra da ilha vale no modo "Editar cartões" (menu da ilha ou `Ctrl+K`), com ↑/↓ movendo o ícone em
  foco e um "Desfazer" na barra de edição; o índice do arraste conta só os ícones visíveis, e os módulos desligados
  não andam.
- A matemática do índice existe uma vez em `Core/Ordering` (`Resolve`/`Swap`/`MoveTo`); `Modules` e `HomeWidgets`
  são cascas finas sobre ela. Os casos estão em `Tests/Program.cs`, seção "ordem das listas arrastáveis".
- A ordem do Início tem duas representações — `HomeOrder` (a lista de Módulos) e `CardOrder["home"]` (a grade).
  `CardCatalog.ReconcileHome` é o único que escreve a grade a partir da lista: nativos na ordem da lista, visitantes
  (cartões trazidos de outras seções) onde o usuário os deixou. Um id repetido em duas listas (arquivo escrito por
  versão anterior) não muda o resultado: `HostOf` responde pela seção de origem antes de olhar as outras, então a
  leitura não depende da ordem do dicionário. `Settings.Load` chama a reconciliação ao abrir, então um arquivo com as
  duas metades diferentes não chega a virar tela; `HomeWidgets.Commit` chama a cada movimento e
  `CardCatalog.SyncHomeOrder` grava a lista a partir da grade depois de arrastar na ilha. Não escreva em nenhuma das
  duas por fora desses três caminhos.
- O sintoma que originou isso: a grade era reescrita preenchendo cada vão nativo com o próximo da lista **sem olhar
  onde o cartão mora**. Um cartão deixado em outra seção era copiado de volta e passava a estar nas duas listas; aí
  `HostOf` — então só "a primeira lista que contém o id" — respondia conforme a ordem de leitura do dicionário, e a
  mesma instalação mostrava o cartão na grade e fora dela em execuções seguidas, sem ninguém mexer. Os casos estão em
  `Tests/Program.cs`, seção "ordem do Início: lista e grade".

Conferência visual da aba (o harness não simula mouse, então o arraste em si só se confere à mão):

    TzOrbity.exe --shot shots --settings --tab modulos --scale 1       # cartões de módulo e prévia da barra

## Distribuição

Velopack (atual) vs MSIX (Microsoft Store): a análise e a
recomendação estão em **docs/DISTRIBUICAO.md**.

## Acessibilidade dos controles desenhados à mão

WPF não dá nome acessível, foco nem teclado de graça para o que é desenhado no `OnRender` ou montado com `Border`/`StackPanel`:

- Qualquer elemento desenhado à mão (botão com conteúdo composto, `Border` clicável, interruptor, opção de escolha): `FK.Focusable(elemento, nome)` — nome para o leitor de tela, `Focusable`, tab stop e o anel `K.Ring`. Para botões existe o atalho `FK.Accessible(botão, nome)`, que é a mesma chamada.
- Interruptor: `new SwitchToggle().Named("rótulo")`. Ele já traz foco, Espaço/Enter e o `TogglePattern`; o clique também passa pelo mesmo `Toggle()`.
- Opção de escolha (`ChipRow`): nome, foco e Enter/Espaço já ligados por opção.
- Barra deslizante (`PillSlider`): `new PillSlider { ... }.Named("rótulo")`. Já traz foco, setas (2%, Shift = 10%, PageUp/Down, Home/End) e `IRangeValueProvider`; `ReadOnly` a tira da tabulação.
- Qualquer elemento novo que responda ao mouse precisa dos três: `AutomationProperties.SetName`, `Focusable` + `KeyboardNavigation.SetIsTabStop`, e `FocusVisualStyle = K.Ring`; se o controle tiver estado, um `AutomationPeer` (sem ele o elemento nem existe para o leitor de tela).
