# Desempenho — régua medida

Toda decisão de desempenho do TzIsland é comparada com estes números. A rodada anterior provou
por que: o teto de quadros era uma "otimização" sem medição que custou fluidez, e a Etapa 23 terminou
com um "não medido" explícito.

## Como medir

### Resistência da interface

Execute `bin/check/TzIsland.exe --soak 20 --defaults --burst --out soak.txt` após o build Release. A janela fica fora da área visível. A primeira passagem aquece os caches e fica fora das 20 rodadas. Cada passagem percorre os módulos cadastrados em dois estilos e três temas. A opção `--burst` acrescenta inversões de abertura, trocas rápidas de página, ocultação e retomada com um perfil de jogo simulado. Os serviços externos, a detecção real de jogos e a captura do fundo ficam fora do teste.

GDI, USER e heap são variações em relação ao aquecimento. A memória privada é absoluta, em MB, e serve para observar tendências. Erros no aquecimento, recursos gráficos sem leitura e crescimento superior a 8 objetos por categoria ou 8 MB no heap reprovam o teste. Use uma sessão prolongada separada para avaliar o consumo ao longo de horas.

Para medir só a interface, use `--bench 10 --ui-only --defaults --gate` e depois repita com `--expanded`. Espere o primeiro processo terminar antes de iniciar o segundo. Essa opção usa uma janela fora da tela, sem iniciar os serviços ou capturar o fundo. Compare os resultados apenas com medições do mesmo modo. O p95 da abertura depende do ambiente gráfico. Sem quadros em repouso, o p95 fica indisponível.

```bash
# recolhido (o estado em que o app passa a maior parte do tempo)
TzIsland.exe --bench 10

# expandido no Início
TzIsland.exe --bench 10 --expanded

# a régua longa (10 min POR RODADA, 3 rodadas), como no levantamento inicial
TzIsland.exe --bench 600

# no tamanho máximo do modo livre (aceita min, max ou 820x400)
TzIsland.exe --bench 10 --expanded --size max

# repouso recolhido sem SMTC (o player de quem mede não conta quadros)
TzIsland.exe --bench 10 --no-media

# mesma medição partindo dos ajustes padrão (não lê o settings.json do usuário)
TzIsland.exe --bench 10 --no-media --defaults

# portão de regressão: sai com código 1 se p95/RAM/CPU/trabalho passarem do teto
TzIsland.exe --bench 10 --expanded --gate

# grava a saída num arquivo escolhido, além do bench.txt
TzIsland.exe --bench 10 --out bench.txt
```

`--size` só mexe na cópia em memória dos ajustes: a medição nunca sobrescreve o layout do usuário.

O modo `--bench` sobe o app completo (serviços, ilha, tique), **não** passa pelo mutex — é uma medição,
não uma segunda instância — e ao final imprime:

```
bench 10s (recolhido · 3 rodadas · após 1,5 s) · CPU 0,0% · RAM 97 MB · pico 100 MB · aloca 0,01 MB/s · handles 43 GDI / 47 USER · áudio: espectro desligado · repouso: nenhum quadro (p95 n/d)
  r1 · CPU 0,0% · RAM 96 MB · pico 100 MB · aloca 0,01 MB/s · 43 GDI / 47 USER · p95 n/d · 0 quadros
  r2 · CPU 0,0% · RAM 97 MB · pico 100 MB · aloca 0,00 MB/s · 43 GDI / 47 USER · p95 n/d · 0 quadros
  r3 · CPU 0,4% · RAM 98 MB · pico 100 MB · aloca 0,01 MB/s · 43 GDI / 44 USER · p95 n/d · 0 quadros
bench 10s (expandido · 3 rodadas · após 1,6 s) · CPU 0,0% · RAM 118 MB · pico 189 MB · aloca 0,02 MB/s · handles 46 GDI / 49 USER · áudio: espectro desligado · repouso: nenhum quadro (p95 n/d) · abertura: p95 20,0 ms em 112 quadros
```

A medição roda **três vezes** e publica a **mediana** na linha principal, com uma linha por rodada abaixo — a variação entre execuções é ~10 ms, então valor isolado não compara versões. O N é **por rodada** (a medição toda leva ~3×N). Antes do relógio contar, ela leva **mais de 1,5 s** que o N pedido: esse primeiro trecho é a abertura, descartada do repouso.
A mesma linha é gravada em `%AppData%\TzIsland\bench.txt` (o app é `WinExe`, então o console nem
sempre está disponível). As três medidas também aparecem no cartão **Diagnóstico** das Configurações e
no relatório copiável (`Ctrl+Shift+M` continua mostrando o medidor de quadro da própria ilha).

- **CPU**: média do processo no intervalo (`TotalProcessorTime` / tempo / núcleos).
- **RAM**: memória privada residente (`PrivateMemorySize64`).
- **p95**: percentil 95 do tempo de quadro entregue pelo vsync (últimos 180 quadros). Depende do monitor
  (60/120/144 Hz) e da carga do DWM: serve para ver engasgo, não para comparar máquinas.
- **trabalho p95**: percentil 95 do tempo gasto **dentro** do passo de animação (molas, tracks, medidores).
  É o número que uma mudança de código muda, e o único comparável entre telas de taxas diferentes.
- **consumidor(es)**: quem está pedindo quadros no fim da janela (`MotionLoop`, `EqBars`, `WaveTrack`…).
  `nenhum` é o estado saudável de repouso; nomes ali explicam de onde vêm os quadros.
- **pico**: maior memória privada desde a abertura, incluindo a captura do vidro e a primeira composição —
  é o custo transitório que a RAM de repouso esconde (o expandido mediu 189 MB de pico contra 118 MB parado).
- **aloca**: memória gerenciada alocada por segundo no intervalo; no repouso fica em ~0,02 MB/s e valores
  altos apontam pressão de GC (lixo por quadro), não uso de memória.
- **handles**: objetos GDI e USER do processo. Região, pincel ou janela vazando aparece aqui antes de aparecer
  na CPU; no repouso o app fica em ~43 GDI / ~47 USER.
- **áudio**: estado do espectro (`desligado`, `ligado (N)` ou `pedido sem captura`). Sem isso, "recolhido" pode
  significar ocioso (0 quadros) ou com som saindo (~660 quadros por 10 s) — condições que não se comparam.

## Baseline — 06/12/2026 (Release, 10 s)

`--bench` **descarta a abertura** esperando a ilha assentar: piso de **1,5 s** e, na expandida, o laço de
animação **parar de pedir quadros** (teto de 3 s). Só então zera as estatísticas de quadro e reinicia a base
de CPU. O piso sozinho era curto — em uma das execuções a cascata ainda estava viva aos 1,5 s e o repouso
pegaria os últimos quadros dela. A espera é a mesma nos dois estados: o recolhido também assenta agora (Etapa 36).
A abertura não some: vira “abertura: p95 X ms em N quadros”, porque medir repouso e medir animação são
perguntas diferentes.

| Estado | CPU | RAM privada | p95 repouso | Quadros (10 s) | Abertura p95 |
|---|---|---|---|---|---|
| Recolhido, sem mídia (`--no-media`) | **0,4%** | **141 MB** | — (0 quadros) | **0** | — |
| Recolhido com mídia tocando (SMTC) | 0,9% | 207 MB | 41,9 ms | 304 (~30 fps, `EqBars`) | — |
| Expandido (Início) 760×356 | 0,8% | **236 MB** | — (nenhum) | **0** | 32,7 ms (91 quadros) |
| Expandido 460×240 (`--size min`) | 0,8% | 222 MB | — (nenhum) | **0** | 20,3 ms (95 quadros) |
| Expandido 900×520 (`--size max`) | 0,9% | 240 MB | — (nenhum) | **0** | 20,3 ms (101 quadros) |

O recolhido sem mídia é o repouso de verdade: **0 consumidores, 0 quadros**. Com uma sessão SMTC tocando, o
`EqBars` da pílula desenha a ~30 fps de propósito — p95 41,9 ms ali é o intervalo do compositor, não trabalho do app
(o **trabalho p95 foi 0,33 ms**). `--no-media` suprime o serviço SMTC só nesta execução, sem desligar o módulo persistido, para a linha ociosa ser
reprodutível sem fechar o player de quem está medindo.

A leitura de 30/11 **não se reproduz** nesta máquina: RAM 99 MB e abertura 16,7 ms foram medidas a 100% de DPI,
sem sessão de mídia viva e numa build anterior. Estes números substituem aqueles; comparar versões exige a **mesma
máquina, o mesmo DPI, o mesmo estado e a mesma duração**.

**Meça com a tela ligada.** Com o monitor dormindo (ou a janela ocluída) o DWM para de apresentar, o vsync para
de entregar quadros e todo p95 vira **250 ms** — o teto do clamp de `dt`. No recolhido o sintoma é o contrário:
**zero** quadros — mas isso só acusa defeito se ainda havia consumidor pedindo quadro; sem consumidor, zero
quadro é o repouso saudável. Nos dois casos de defeito o bench vê
qualquer um dos dois, imprime `AVISO: vsync interrompido … medição inválida`, e a rodada deve ser repetida.

Máquina: **Intel Core i5-12450H, 16 GB, NVIDIA RTX 3050 Laptop + Intel UHD, Windows x64, .NET 8, build Release,
tela 1920×1080 a 125% de DPI**. Os números absolutos variam com o hardware, com a tela e com a carga da máquina;
o que vale é a **comparação** antes/depois, na mesma máquina, no mesmo DPI e no mesmo estado.

Três leituras que importam:

- **Recolhido e expandido em repouso não desenham nada** quando não há o que animar (Etapas 19 e 36): o p95 do expandido
  parado **não existe** e o gate dele é outro — `0` quadros, CPU ~0% e RAM. Com widget ao vivo (mídia
  tocando, download) o laço continua e o p95 volta a valer; a contagem de quadros separa os dois casos.
  Quadros contínuos com a ilha aberta e **nada** acontecendo são regressão de energia.
- **A abertura é a métrica comparável de animação** (32,7 ms no padrão, 20,3 ms no mínimo e no máximo em 06/12;
  era 16,7/16,3 em 30/11, a 100% de DPI). Ela varia ~10 ms entre execuções: meça três vezes e compare a mediana,
  nunca um valor isolado.
- **Com o espectro rodando o intervalo de quadro sobe (15–28 ms) e o trabalho continua em 0,01 ms.** O app
  não está gastando tempo: quem não apresenta no ritmo é o compositor, e a medição roda ao lado da instância
  normal do app, com o mesmo áudio capturado duas vezes. Antes de tratar isso como regressão, meça com a outra
  instância fechada. O espectro já saiu do vsync: `EqBars` declara `IFrameSink.MinInterval` (1/30 s) e, quando
  só há consumidores lentos, o `MotionHost` troca `CompositionTarget.Rendering` por um timer de 33 ms no
  dispatcher. Com isso, o p95 com mídia tocando tende a refletir o timer de 30 fps, não a taxa do monitor;
  ainda não há medição com mídia tocando depois dessa troca — rode `--bench` antes de comparar valores antigos.
- **O baseline de 26/11/2026 (0,5% · 96 MB · 7,5 ms recolhido / 2,2% · 107 MB · 7,4 ms expandido) não serve
  mais**: foi medido em outra condição de tela e **sem descartar a abertura** — o “p95 7,4 ms” do expandido
  era mistura de abertura com repouso e não se reproduz em nenhuma das duas leituras de hoje.

## Tamanhos do modo livre

O modo livre deixa a expandida ir de **460×240** a **900×520**, e a RAM acompanha a área (bitmaps do vidro,
capas, halo, texto rasterizado): **222 MB** no mínimo, **236 MB** no padrão e **240 MB** no máximo (06/12, 125% de
DPI). O máximo custa **+4 MB** sobre o padrão; a guarda de +10 MB continua, mas **por tamanho**: compare 900×520
com 900×520.

A duração da medição também pesa (a subida dilui: 3 s no padrão deram 248–249 MB, 10 s deram 236 MB), então
compare sempre com a mesma janela de tempo.

## Guarda de regressão

Comparado ao baseline, uma mudança é aceitável se, na mesma máquina, **no mesmo estado e no mesmo tamanho**:

- CPU não subir mais de **0,5 ponto percentual**;
- RAM privada não subir mais de **10 MB**;
- **trabalho p95** por quadro não passar de **2 ms** (o baseline desta máquina é **0,33 ms**; é o número comparável
  entre máquinas);
- recolhido **em repouso** terminar com **0 consumidores** e no máximo ~50 quadros por 10 s (transições);
  ~1280 quadros era o estado antigo, com o LED da pílula (já removido) respirando escondido. Com mídia
  tocando o espectro conta quadros de propósito — ali o p95 só vale comparado com outra medição
  também tocando;
- p95 **de abertura** não piorar mais de **10 ms** na mediana de três medições (a variação entre execuções
  é de ~10 ms; valor isolado não serve);
- o expandido em repouso continua com **0 quadros** sem nada tocando — desenhar parado é regressão de
  energia, não de p95.

Acima disso, a mudança precisa de justificativa explícita (ou ser revertida). Meça recolhido **e**
expandido: a maior parte do tempo de vida do app é recolhido, e foi ali que o teto de quadros doeu.

## O gate (`--bench --gate`)

O `--bench` vira portão de regressão com `--gate`: ele compara a mediana com os tetos e **sai com código 1** quando
qualquer um estoura. Tetos sem flags (06/12): p95 de quadro **≤ 50 ms**, trabalho p95 **≤ 2 ms**, CPU **≤ 3%**,
RAM **≤ 230 MB recolhido / ≤ 260 MB expandido**. Sobrescreva por execução com `--max-p95`, `--max-work`,
`--max-cpu` e `--max-ram`. Medição inválida (vsync interrompido) também reprova — não dá para aprovar o que não foi
medido.

```bash
TzIsland.exe --bench 10 --no-media --gate
TzIsland.exe --bench 10 --expanded --gate --max-ram 250
```

`p95` e `trabalho` só entram no gate quando houve quadro: no expandido parado o repouso saudável é **0 quadros**, e
tratar isso como "p95 0" inventaria um ótimo que não existe. `--out caminho.txt` grava a mesma saída do bench num
arquivo escolhido.

## Memória em repouso — 18/12/2026 (10 s, 3 rodadas)

| Caso | CPU | RAM privada | Pico |
|---|---|---|---|
| Recolhido, sem mídia (`--no-media`), padrão (`--defaults`) | 0,0% | **128 MB** | 134 MB |
| Recolhido, sem mídia, ajustes do usuário | 0,0% | **132 MB** | 134 MB |
| Expandido, padrão (`--defaults`, 760×430) | 0,3% | **238 MB** | 239 MB |
| Expandido, ajustes do usuário | 0,2% | **234 MB** | 238 MB |
| Expandido `--defaults --size min` (460×240) | 0,2% | 218 MB | 223 MB |
| Expandido `--defaults --size max` (900×520) | 0,1% | 245 MB | 247 MB |
| Expandido `--defaults --size 760x356` | 0,2% | 232 MB | 234 MB |

`--defaults` faz as ferramentas começarem dos padrões (como uma primeira execução) em vez de ler o
`settings.json` do usuário; nada é gravado. A tabela de 15/12 (85 MB recolhido, 122 MB expandido, 106/121 no
mínimo/máximo) não se reproduz nesta máquina: com os mesmos 10 s e 3 rodadas, a release 3.10.1 mediu 138 MB
recolhido e 237 MB expandido, e a árvore atual mede 128/238 com padrões e 132/234 com os ajustes salvos.
Os valores de hoje batem com a tabela de 06/12 (141/236, min 222, max 240): a diferença de 15/12 vem da
condição de medição daquela rodada, não de uma regressão de código nem dos ajustes.
A RAM do expandido acompanha a área da janela (218 MB no mínimo, 238 no padrão, 245 no máximo) e não muda com
os ajustes do usuário. Parte do que o expandido segurava ficava para sempre: cada página visitada (Mídia com a
capa, Arquivos com as miniaturas, a área de transferência com as imagens) guardava a própria árvore visual mesmo
escondida. Desde a Etapa 64, ao recolher o `IslandWindow` solta as páginas escondidas sem cartões
(`Core/PageCache.cs`), e a captura crua do vidro deixa de ser guardada depois do desfoque.

## O que já foi medido nesta rodada

- **Vidro ao vivo** (06/12): expandido com `--look liquid` e recaptura a 2 Hz — **0 quadros** de repouso, CPU
  **1,0%**, RAM 231 MB, abertura p95 20,9 ms — passa no gate. A recaptura custa ~4 ms por foto e não pede quadro
  (o timer não alimenta o laço de animação), então o repouso continua sem desenhar.

- **Modo economia em bateria** (Etapa 24): em bateria < 20% ou com a economia do Windows, o tique passa
  de 1 s para 4 s, o espectro e o HUD param, e clima/calendário são suspensos. Não altera nenhuma
  animação visível. Medir com `--bench` **na bateria** para ver o ganho real; na tomada o modo fica inativo.
- O baseline acima já inclui as mudanças estruturais da Etapa 23 (captura de vidro em 50%, tique único,
  microfone sob demanda, previews de 1024 px).

## Auditoria e otimização — 20/12/2026

### Números medidos (build Release, `bin/check`, 10 s, 3 rodadas, mesma máquina, tela ligada)

| Caso | CPU | RAM privada | Pico | Alocação | Abertura p95 | Quadros |
|---|---|---|---|---|---|---|
| Recolhido sem mídia — antes | 0,0% | 134 MB | 139 MB | 0,00 MB/s | — | 0 |
| Recolhido sem mídia — depois | 0,0% | 134 MB | 140 MB | 0,00 MB/s | — | 0 |
| Expandido (Início) — antes | 0,3% | 215 MB | 238 MB | **1,88 MB/s** | 15,6 ms | 0 |
| Expandido (Início) — depois | 0,2–0,3% | 224–225 MB | 239 MB | **0,03–0,11 MB/s** | 15,4–16,2 ms | 0 |

Os dois estados passam no gate (`--no-media --gate` e `--expanded --no-media --gate`) e o `--smoke` passa nos quatro casos; `--cycle` fechou 10 voltas com `preto_fora=0`. A RAM do expandido oscilou 215→224–225 MB entre rodadas (pico 238→239 MB); a alocação em repouso, que era o defeito real, caiu de 1,88 MB/s para 0,03–0,11 MB/s (17–60× menos).

### O que a auditoria encontrou

- **Alocação em repouso no expandido (1,88 MB/s)**: a recaptura do vidro a 2 Hz (`_glassLive`, 500 ms) alocava vetores novos a cada foto — a cópia em meia resolução (`GrabHalf`), a cópia do `BoxBlur`, o encolhimento (`Shrink`), o `tmp` das três passadas e o acumulador vertical (`BoxV`) — tudo em arrays de 100 KB–500 KB, pressionando o GC a cada meio segundo mesmo com 0 quadros de animação. **Corrigido**: esses vetores agora vêm de `ArrayPool<byte>/ArrayPool<int>.Shared` e voltam no `finally`; o bitmap congelado continua sendo o único objeto novo por captura.
- **Closure por tique no relógio lento**: `MotionHost.PostTick` criava um `new Action(...)` a cada 33 ms quando só há consumidores lentos (espectro). **Corrigido**: ação estática `TickOnce` reutilizada.
- **Storyboard restante**: o fade do halo (`_shadowWin`, janela em camadas) ainda usava `DoubleAnimation` fora do motor. **Corrigido**: `MotionEngine.To(..., Tz.Springs.Fade)`, com posse e interrompível como o resto do app.
- **Física do recolhimento**: a forma fechava largura, altura e raio no mesmo instante e usava números soltos (420/34, 420/38, 900/60, 600/44). **Corrigido**: a largura fecha primeiro, a altura entra depois (`Tz.Delays.CollapseEdge = 0,02 s`) e o raio fecha por último (`Tz.Delays.CollapseRadius = 0,04 s`), com os tokens `Tz.Springs.Pill`, `Dismiss`, `Rapid` e `RapidScale` em `Core/Motion/Tz.cs`.
- **Microinterações**: só os construtores de `UiKit`, `FocusKit` e `AyaKit` aplicavam o encolhimento de pressão. **Corrigido**: `Interaction.Press` ficou idempotente (propriedade anexada) e passou a cobrir também botões e alvos de Configurações, Notas, Atalhos, Mídia (disco), Prateleira, paleta de comandos, Mixer, Foco, Ambiente, Arquivos e Sistema.
- **O que já estava certo e não foi mexido**: relógio único (`MotionHost`), renderização sob demanda (0 quadros em repouso nos dois estados), timers de serviço sob demanda, captura do vidro em meia resolução já desfocada fora da UI, páginas soltas no recolher (`PageCache`), `NotchPath` mutável, listas/estruturas reutilizadas no passo de quadro, ClearType sem `OpacityMask` em repouso.

### Leitura frente às metas propostas

- **CPU em repouso (0–0,3%)**: dentro da meta (0,0% recolhido, 0,3% expandido) e já coberto pelo gate.
- **0 quadros em repouso**: dentro da meta nos dois estados.
- **Alocação em repouso**: 0,00–0,03 MB/s; sem pressão de GC contínua.
- **RAM (meta < 100 MB recolhido / < 150 MB expandido)**: fora. O recolhido fica em 134 MB e o expandido em ~225 MB, mas os perfis anteriores mostraram heap gerenciado de ~9,5 MB e o restante em superfície nativa do WPF/DWM (runtime, D3D, fontes, bitmaps do vidro). Não é vazamento (handles estáveis, GC estável); atingir a meta exigiria cortar a superfície WPF ou partir para outra tecnologia de renderização.
- **Abertura < 1 s e 60 fps**: a abertura leva ~0,1 s de animação (p95 de quadro 16 ms) e o trabalho por quadro fica bem abaixo de 2 ms; 120 Hz (8,33 ms) depende do monitor e não foi medido aqui.
- **Crescimento de memória por horas**: não medido em horas; o `--soak` (3 rodadas × 13 páginas × 2 estilos × 3 temas, offscreen) confirma heap gerenciado estável (0,0 / +0,1 / −0,2 MB) e handles estáveis (GDI +0, USER +1) contra a amostra depois do aquecimento.

## Onde vão os MB e quem acorda a CPU (01/12/2026)

Perfil do processo com o app expandido e parado (`dotnet-counters collect --counters System.Runtime`):

| Medida | Valor | Leitura |
|---|---|---|
| Heap gerenciado (GC) | **9,5 MB** | ~8% dos 118 MB privados: a memória não está no GC |
| Alocação | 0,03–0,07 MB/s | sem pressão de GC em repouso; não há lixo por quadro |
| Working set | 232 MB | 118 MB privados + ~113 MB de páginas compartilhadas (runtime, D3D, fontes) |
| Handles | 42–47 GDI / 44–49 USER | estáveis entre rodadas; a região por quadro não vaza |
| Timers CLR ativos | 1 | só o tique de 1 s; os demais existem apenas enquanto o uso pede |
| JIT | 98 ms no 1º segundo | custo de abertura — argumento para o ReadyToRun do item de empacotamento |

O **pico** escala com a área da janela: 158 MB em 460×240, 196 MB em 760×356 e 247 MB em 900×520
(RAM parada 115/125/152 MB). O heap gerenciado fica em 9,5 MB nos três tamanhos, então os ~70–80 MB
transitórios do padrão são superfície **nativa** — captura do vidro e renderização —, não objetos
gerenciados. É exatamente o alvo de "captura em meia resolução" e "vidro pré-borrado".

**Energia:** duas capturas de 20 s com `powercfg -energy` (elevado), uma com o app fechado e outra com
o app aberto e parado, **não citam o TzIsland**: nenhum pedido de disponibilidade do sistema, wake timer
ou pedido de resolução de timer. Os pedidos de timer de 10 ms do relatório são do Freebuff.exe e do
Discord.exe. Limite: a janela de 20 s não exercita mídia tocando nem foco rodando.
