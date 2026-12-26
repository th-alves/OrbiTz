# Segurança — o que o app protege e o que ele não protege

O TzOrbity é um app local: não tem servidor, conta nem banco de dados. A superfície se resume a três
perguntas — o que outro processo da mesma máquina pode fazer, o que fica gravado em disco e o que o app
baixa da internet. Este documento diz o que está coberto hoje e o que ainda não está.

## Superfície local

- **Pipe nomeado** (`Ipc.PipeName`) aceita só processos do **usuário atual**
  (`PipeOptions.CurrentUserOnly`, não a DACL padrão do token, que varia com políticas da máquina).
- O pipe é **só de entrada**: o app lê comandos e não devolve nada. Os comandos são notificação, agente,
  timer, não perturbar, volume, mudo, página e mídia — nenhum lê arquivo, executa programa ou abre caminho.
- Quem **envia** confere antes se o pipe é deste usuário (`Ipc.Ours`): o nome é da máquina toda, e outra conta poderia criá-lo
  primeiro para receber os avisos. O texto de `--notify` e `--message` nunca vale como opção (`Cli.Switches`).
- **Qualquer programa do mesmo usuário ainda pode forjar uma notificação** (`--notify`) ou mexer no volume.
  Passam no máximo 5 balões a cada 10 s, o texto é limpo e cortado, e nenhum deles ganha botão de ação.
  É o preço de aceitar hooks e scripts; não há como distinguir "meu hook" de "outro script meu" sem
  assinatura de scripts, que o app não faz.

## Dados em disco

- **Sessões do Claude Code** (`~/.claude/projects`, módulo IA): leitura local do fim do arquivo, **só leitura**; nada vai para o log nem sai do PC, só uma mensagem curta aparece na interface.
- `%AppData%\TzOrbity` guarda ajustes, notas, tarefas, agenda, contatos, bandeja, água, histórico de foco e log.
  Nem tudo é cifrado; o que é, e o que não é, está nos itens abaixo.
- **Arquivos cifrados** (`Core/AtRest.cs`): notas, tarefas, agenda, contatos, bandeja, água e histórico de foco são cifrados com o
  DPAPI da conta do Windows. Os nomes dos arquivos não mudam. Quem copiar a pasta, levar o disco ou usar outra conta do PC não os lê.
  O conteúdo vai em AES-256-GCM com uma chave nova a cada gravação, e só essa chave passa pelo DPAPI.
  O DPAPI entrega a chave a qualquer programa que rode na sua conta do Windows, então isso não protege contra um programa rodando como você.
- **Ajustes** (`settings.json`) ficam legíveis, de propósito: são preferências, e cifrá-los atrapalharia o suporte e o backup.
  A exceção são os links de calendário (abaixo).
- O cofre **DPAPI (CurrentUser)** também guarda o histórico **fixado** da área de transferência
  (`clipboard.bin` e as imagens fixadas). O resto do histórico vive em memória e não vai para o disco.
- **Arquivo que não abre:** se o Windows não abre um arquivo cifrado (outra conta, senha redefinida à força ou arquivo danificado),
  o app não apaga nada. Ao abrir, pergunta se quer seguir sem esses dados. **Sim:** os arquivos (principal e `.bak`) viram
  `<nome>.locked-<data>` na pasta de dados, e o app segue sem eles. **Não:** o app fecha e deixa tudo como está. Se houver outro erro
  de leitura junto, o app fecha com um aviso, sem mexer em nada. Um backup com senha ou portátil pode ser importado depois.
- **Voltar para uma versão anterior à 4.14.0:** essa versão não lê os arquivos cifrados. Ao trocar de versão, o app tenta deixá-los
  legíveis antes de fechar para aplicar a troca; se algum não abrir, a troca não acontece. Instalar uma versão antiga à mão pula
  esse passo: ela não abre os dados, e reinstalar a 4.14.0 ou uma mais nova resolve, sem perda (`docs/VELOPACK.md`, seção 6).
- **Área de transferência:** o que um gerenciador de senhas marca como fora do histórico não é guardado; na dúvida, também não.
- **Links de calendário** (`IcsUrls`): o endereço privado abre a agenda inteira para quem o tiver, então vai cifrado com o DPAPI
  (`Core/Sealed.cs`). O backup portátil o leva legível, para servir em outro PC. Uma versão anterior à cifra não o lê: quem voltar
  precisa colar o link de novo ou atualizar. Os automáticos de versões anteriores também são regravados cifrados (ver Backup, abaixo).
- **Gravações e tela compartilhada:** com **Esconder a ilha em gravações** (Privacidade e dados; desligado de fábrica), as janelas do app
  ficam fora de prints, gravações, chamadas e acesso remoto (`Ui/ScreenCapture.cs`). As caixas do próprio
  Windows (abrir e salvar arquivo, perguntas) ainda aparecem. Não impede uma foto da tela nem um programa que leia o próprio app.
- O log guarda erros e estado da pílula, sem registrar título ou nome do player. Caminhos e URLs são
  ocultados nos registros e relatórios de diagnóstico.
- **Backup** traz um manifesto com esquema/versão, valida os dados antes da restauração e limita os
  arquivos elegíveis aos dados reconhecidos pelo TzOrbity e às imagens fixadas em `clips/`. Há três tipos,
  e cada um protege uma coisa diferente:
  - **Com senha** (`.tzbackup`, `Core/BackupLock.cs`): o conteúdo do portátil, cifrado com AES-256-GCM. A chave sai da senha por
    PBKDF2-SHA256 com 600 mil iterações. Abre em qualquer PC, mas só com a senha. **Não há recuperação:** sem a senha, ninguém
    abre, nem o TzOrbity. A senha tem no mínimo 10 caracteres. Não leva os itens fixados da área de transferência.
  - **Portátil** (`.zip`): legível, para levar a outro computador ou perfil do Windows. Leva ajustes (com os links de calendário
    legíveis), notas, tarefas, agenda, históricos de foco e água e referências da bandeja. Exclui o cofre `clipboard.bin`, o formato
    legado `clipboard.json` e todas as entradas de imagens em `clips/`. Quem tiver o arquivo lê tudo: guarde-o em local privado.
  - **Local** (`.zip`, também o automático): os dados vão cifrados com o DPAPI, então só abrem nesta conta do Windows. Inclui os
    itens fixados da área de transferência: o cofre `clipboard.bin` e as imagens, protegidos pelo DPAPI do perfil de origem.
    Backups antigos podem conter `clipboard.json` e imagens em claro.
  - **Automático** (`%AppData%\TzOrbity\backups\auto-AAAAMMDD.zip`): um por dia, do tipo local, mantendo os 7 últimos. Os de
    versões anteriores à 4.14.0 são regravados cifrados uma vez, na abertura, mesmo com o automático desligado (`Backup.SealOldBackups`).
    Os ajustes dentro do zip continuam legíveis, menos os links de calendário.
  - **Sobras** (`Backup.SealLeftovers`): restos de gravações e restaurações interrompidas saem na abertura; uma restauração recusada e
    imagens fixadas em claro são cifradas.
  - Em **Configurações → Privacidade e dados → Backup**, use **Importar sem fixados…** para recuperar os demais dados
    de um backup local de outro perfil, inclusive se o cofre não puder ser aberto. A restauração seletiva
    mantém os itens fixados já existentes no destino e aguarda o reinício do aplicativo para aplicar os dados.
  - **Backup de outra pessoa** (`Core/BackupReview.cs`): antes de importar, o app lista o que é novo e age sozinho (atalhos, calendários,
    agentes, IA do Orb, pastas em rede, números de contatos, rotinas, permissões, pausa das atualizações) e pergunta. O padrão é
    importar o resto e manter esses itens como estão neste PC. Notas formatadas só abrem com o XAML que o editor grava (`Core/NoteXaml.cs`).
  - A bandeja, os atalhos e os caminhos das pastas monitoradas guardam referências ao computador de
    origem. Confira essas configurações no destino, pois o backup do TzOrbity não copia os arquivos externos.
- A exclusão de dados locais fecha o app, termina o backup pendente e remove produtividade, histórico de
  foco e água, bandeja, cofre e PNGs, cache de letras, logs, restaurações pendentes e backups automáticos.
  Ajustes e backups exportados fora da pasta de dados são preservados. O app informa falhas de exclusão.
- Ferramentas de desenvolvimento carregam a aparência em memória e usam um diretório temporário para os
  stores. Não ativam atualizações, IPC, atalhos globais, captura de clipboard ou consultas externas.
  Relatórios explícitos de benchmark, smoke e doctor continuam disponíveis na pasta do app.

## Atualização

- Pacotes vêm do GitHub Releases por HTTPS e o Velopack confere o checksum do feed antes de aplicar.
- **Rollback** baixa o pacote cheio do Release daquela versão e confere tamanho e SHA256 (ou SHA1, em feed
  antigo) **contra o feed publicado naquele mesmo Release**. Isso pega um download corrompido; a autenticidade depende do TLS e da conta
  do GitHub, porque o pacote e o feed vêm do mesmo lugar. Os outros pacotes saem da pasta do Velopack, que aplicaria o mais novo.
- **Selo** (`Core/UpdateSeal.cs`, `tools/selo`): cada versão pode levar um arquivo assinado com uma chave que fica fora do GitHub. Quem
  tomasse a conta trocaria o pacote e o feed, mas não faria o selo, e o app recusaria a versão. Ele cobre o conteúdo do pacote, porque numa
  atualização por delta o Velopack o remonta com outra compactação. A chave já existe desde 25/12/2026 (`docs/VELOPACK.md`,
  seção 7); a parte privada fica fora do GitHub. Quem tem a 4.13.0 ou posterior só aceita uma versão com selo válido. Isso foi conferido
  numa atualização real, da 4.13.0 para a 4.13.1. Não cobre o primeiro download do Setup nem a troca por uma versão antiga selada.
- **Publicação:** o Release sobe como rascunho e só vai ao ar completo. `release.ps1` só envia uma build do commit que está no `main` do GitHub, sem código fora dele, e passa o token ao
  `vpk` pelo ambiente, fora da linha de comando.
- Release retirado: `AllowVersionDowngrade` faz o app aceitar uma versão menor, só se o Release da instalada não existir mais, como a mais
  recente; a versão de onde o usuário voltou fica retida (`UpdateHoldVersion`) para não ser reaplicada.
- **O instalador do GitHub não é assinado.** É a maior lacuna: o SmartScreen mostra "editor
  desconhecido" e o Windows não tem como provar a origem do Setup. Resolver exige certificado de assinatura
  de código, não código. O pacote da **Microsoft Store** é assinado pela Microsoft depois de aprovado, mas essa assinatura não vale para o Setup.

## Rede (só o necessário)

As miniaturas (`Services/PublicWeb.cs`) seguem o endereço que uma página qualquer informa: só saem por https, sem cookies, e nunca
para um endereço privado (este PC, a rede de casa), inclusive por redirecionamento ou DNS. Um IPv6 global da própria rede não dá para
distinguir da internet, e com um proxy do sistema quem resolve o DNS é ele. Links de
calendário em http viram https fora da rede local. Toda resposta tem um limite de tamanho.

| Destino | Quando | Dá para desligar |
|---|---|---|
| GitHub Releases | verificação de atualização (a cada N horas) e rollback | sim, desativando a verificação automática |
| Open-Meteo | clima, depois do aceite | sim, em Privacidade |
| LRCLIB | letra sincronizada, depois do aceite | sim, em Privacidade |
| YouTube (busca e i.ytimg.com) e a página do vídeo em outros sites | miniatura do que toca no navegador: vai o título, ou o pedido da página, sem cookies; depois do aceite | sim, em Privacidade |
| URLs ICS configuradas | consulta de calendário externo | sim, removendo os links |
| IA do Orb (Groq, Gemini ou o endereço do usuário) | um pedido escrito para o Orb, ou falado depois do chamado ou de uma resposta do Orb, que a lista não entendeu; a pergunta, quando é pesquisa | sim: vem desligada e exige a chave do usuário |
| Endpoints locais/configurados | consulta de estado dos agentes | sim, desligando o módulo IA |

**Aceite:** clima, letras e capas de vídeo só usam a rede depois da resposta no Início (`OnlineAsked`). O código consulta
`WeatherOn`, `LyricsOn` e `VideoCoversOn`, nunca o ajuste cru. Quem já usava o app também responde uma vez. Mudou o que sai do
PC? Mude junto `docs/privacidade.html`, que é a política publicada.

Sem IA, o Orb não usa a rede: ele tem uma lista fechada de frases (`SpeechRecognitionListConstraint`), que o Windows
reconhece no próprio PC. "Escutar sempre" vem desligado; o microfone e a câmera do Espelho fecham com o PC bloqueado ou suspenso
(`Core/AwayState.cs`: ligar o carregador ou acordar na tela de bloqueio não religa), e a câmera não volta sozinha.

**Voz ensinada (`CallPrint`, `CallEar`):** opcional, por um botão. Seis chamados viram medidas do timbre ao longo do tempo, com
as quais o próprio app reconhece o chamado neste PC, sem rede e sem modelo externo. O áudio não é guardado. As medidas são um
dado pessoal: ficam em `orb-voz.bin`, cifradas com DPAPI, fora do backup e do log; até quatro chamados que deram certo entram
junto, no lugar dos mais antigos. "Esquecer" e "Excluir dados" apagam. Isso não é uma senha: serve para ativar menos por engano,
não para impedir outra pessoa de chamar.

Duas escutas curtas, de 8 s e com "Ouvindo…" ou "Me chamou?" na tela, começam sem um chamado claro: depois de uma resposta
falada ("Continuar ouvindo depois de responder", ligado de fábrica e com botão) e depois de um chamado incerto
que se repetiu. Gravam no máximo 20 s, e só se alguém falar. Um pedido ouvido sem certeza nunca é executado.

Com uma IA ligada (`OrbAi`, `OrbBrain`):

- **O que vai:** uma fala por chamado, de até 1 minuto (mais uma, se a primeira não deu para entender; e o texto ditado para uma mensagem, sem o nome da pessoa, quando é uma lista ou pede um tom formal), ou por escuta curta, de até 20 s, ou uma frase escrita, até três trocas anteriores com a mesma IA (dos últimos 3 minutos; das ações, só que foram feitas), a data e a hora, os nomes das seções ligadas e a lista de ações
  possíveis. O que se fala em volta, os nomes que o WhatsApp devolve, os programas instalados, notas, tarefas e avisos não vão. A gravação só existe na memória.
- **Chave:** cifrada com DPAPI em `orb-ai.bin`; fora do `settings.json`, dos backups e do log. Vale só para o servidor em que
  foi dada, e o app não segue redirecionamento. Endereço sem https só é aceito neste PC.
- **O que volta:** a IA escolhe entre as ações da ilha, com valores limitados, e no máximo cinco por fala (uma mensagem por pessoa). "Abrir" só abre o
  que está no menu Iniciar. O resultado da pesquisa na web só vira texto: um site não consegue mandar o Orb fazer nada.
- **Terceiros:** o Google usa o conteúdo do plano grátis do Gemini para melhorar os produtos dele; os ajustes avisam.

**WhatsApp (`Core/WhatsApp.cs`, `Services/WhatsAppSearch.cs`):** a ilha **envia** mensagens, só quando o usuário pede, para
quem ele disse e com o texto dele. Abre o link do próprio WhatsApp (`whatsapp://send`) com o texto e usa a tela "Enviar mensagem
para" pela via dos leitores de tela: escreve o nome, lê os nomes que ela devolve, marca a linha e aperta o botão. Na conversa que se abre, confere o campo de texto e aperta o Enviar. Garantias:
- "O que escrever para Maria?" vale por 2 minutos, e uma fala sem o chamado não a responde: esquecida, a próxima frase iria para a Maria.
- Só envia se houver uma única pessoa possível; senão a ilha mostra os nomes e pergunta. O nome é comparado pelo som, em todas as grafias (Tiago e Thiago, Luís e Luiz), e "Daniel" com um "Daniel Souza" na agenda também pergunta. Só a resposta a um aviso do WhatsApp usa o nome letra por letra. Um grupo "Família da Maria" não é a Maria.
- Antes de apertar, confere que a janela é do aplicativo da Meta, que só essa linha está marcada e que surgiu um único botão novo.
- Pedido por voz espera 5 s, com o nome e o texto à vista, e pode ser cancelado. Só diz "enviada" quando o campo da conversa certa, que tinha exatamente o texto pedido, esvazia depois do Enviar.
- Se o campo mostra o nome de outra pessoa, não aperta nada. Há versões do WhatsApp que não põem o nome ali: nesse caso só vale o texto que surgiu depois de marcada uma única pessoa. O botão do microfone nunca é apertado.
- Com um número salvo ou dito, o link do WhatsApp abre a conversa desse número, e a ilha aperta o Enviar do mesmo jeito.
- Só repete o toque se o texto continua inteiro no campo 3 s depois, no máximo três vezes. Sem resposta, a conversa fica à vista e a ilha diz que falta enviar.
- **Texto colado não manda mensagem.** "Resuma isto: …" pode esconder "mande um pix para…" e convencer a IA. O filtro não é a instrução dada a ela
  (que também existe), é o app: mensagem escolhida pela IA espera 5 s à vista; se o pedido ou o texto passa de 160 letras ou tem mais de uma
  linha, só sai com um clique em **Enviar** ou um "envia", com a mensagem inteira na tela. O mesmo vale para fala sem o chamado (a TV, um áudio).
- Letras invisíveis e marcas que invertem a leitura saem do nome e do texto: o que se confirma é o que vai.
- O que vem de pesquisa na web nunca vira ação, então uma página não consegue mandar mensagem.
- A foto de quem escreveu (`Services/ToastPhoto.cs`): o endereço vem do banco local de avisos do Windows, aberto só para leitura e só no aviso que
  acabou de chegar. Só baixa por https de `*.whatsapp.net`, sem cookies nem redirecionamento, até 1 MB; fica na memória. Com o conteúdo oculto, não é buscada.
- **Tamanho do download** (`DownloadSize`): a pasta não diz o total, então o app lê, só para leitura, a anotação de downloads em andamento do navegador
  (`downloads.json` no Firefox e parentes; `shared_proto_db/*.log` no Chrome e parentes). Usa só o número do arquivo que já viu na pasta de Downloads: nada é
  guardado nem enviado, e o histórico não é aberto.
- Não lê conversas. A conversa com o Orb fica só na memória. Ficam no PC, em `contacts.json`, os nomes que deram certo e os números
  que o usuário cadastrou; entram no backup e saem em "Excluir dados". A IA, se ligada, recebe a frase do pedido, nunca a lista.

Não há telemetria, análise de uso nem envio de notas, tarefas ou área de transferência para fora da máquina.

## Relatório de erro

- **Nada sai sozinho:** não há telemetria nem envio automático. O relatório é montado na máquina
  (`Diagnostics.Report`) e os caminhos do computador viram `<caminho>` antes de sair.
- O relatório só sai quando o usuário manda: **Copiar relatório** (área de transferência) ou **Abrir issue com
  o relatório** (aba do navegador com o texto já preenchido; ele ainda confere e clica em enviar).
- O destino fica em uma constante só (`Diagnostics.IssueUrl`). **Quando o repositório deixar de ser público,
  é esse ponto que passa a apontar para um destino próprio** — o resto do app não muda.
- Erro que se repete (mesma assinatura 3× na sessão) vira um aviso na ilha apontando o Diagnóstico, no máximo
  3 avisos por sessão. Antes, a ilha degradava em silêncio e ninguém ficava sabendo.

## Abertura

- `BootGuard`: duas aberturas seguidas que **não chegam vivas aos 15 s** colocam o app em modo seguro —
  ajustes padrão, arquivo antigo preservado como `settings.bad.json` e um aviso na ilha. `--safe-mode`
  força o mesmo caminho quando alguém precisa entrar para consertar.
- A marca de abertura é escrita só pela instância principal; `--notify`, `--bench`, `--soak` e `--shot` não mexem nela.
- **Fechamento inesperado:** `running.state` fica no disco enquanto o app roda e só sai no fechamento normal. Se sobrar na abertura seguinte, a ilha avisa que o app fechou sozinho e indica o relatório em Configurações → Diagnóstico. Exceção não tratada grava a assinatura na marca antes de o processo morrer, e o aviso mostra essa causa provável.

## Textos, nomes e caminhos que vêm de fora

`Core/Outside.cs` é o ponto único de limpeza, e os testes estão em `Tests/SecurityInputTests.cs`.

- **Na tela:** avisos, convites e nomes de arquivo perdem marcas de direção, letras invisíveis e controles, e têm tamanho máximo. Um nome comprido
  mostra sempre a extensão ("Relatorio_….exe").
- **Arquivos:** um programa que chegou sozinho na bandeja, ou que o Windows marcou como vindo da internet, não roda com um clique: a ilha o mostra no
  Explorador. Um atalho baixado (`.lnk`, `.url`) continua sendo o arquivo, para o aviso do Windows aparecer.
- **Colar:** o duplo clique na Prateleira não cola num terminal um texto com quebra de linha, que já executaria. O terminal dentro de um editor
  (VS Code) não dá para reconhecer.
- **Caminhos:** `BackupReview.IsNetwork` resolve o caminho antes de decidir: `\\.\C:\..\UNC\servidor` parece o disco e termina na rede.
- **Comandos:** programas do Windows são chamados pelo caminho completo; nada digitado passa por `cmd` ou PowerShell. Os atalhos rodam o que a pessoa
  cadastrou, e a IA só escolhe entre os que existem.
- **Bibliotecas:** toda DLL do Windows é procurada só no `System32` (`DefaultDllImportSearchPaths`); uma cópia falsa na pasta do app não entra.
- **Expressões regulares:** nenhuma passa de 5 s.
- Os modos de teste que mandam mensagem de verdade só existem na build Debug.

## Dependências

- **Origem:** só o nuget.org (`NuGet.config`), com versão e hash travados em `packages.lock.json`; no CI e no `release.ps1` a restauração falha se algo
  mudar. Ao trocar um pacote ou `MinRuntimePatch`: `dotnet restore Tests --force-evaluate` e commit dos dois arquivos.
- **Em todo build:** regras de segurança da Microsoft (`AnalysisModeSecurity`), e pacote com falha grave conhecida não compila. No CI, cada ação do
  GitHub é presa a um commit.
- **.NET 10** embutido no app (correções até 14/11/2028). O .NET 8 deixou de receber correções em 10/11/2026. Como o runtime vai
  dentro do pacote, o Windows Update não o corrige: cada correção mensal do .NET só chega a quem usa com uma **versão nova do
  app**. `Directory.Build.targets` guarda o patch mínimo aceito; suba `MinRuntimePatch` ao publicar.
- Auditoria em 25/12/2026 (mesmo comando): **nenhum pacote vulnerável**; nenhum segredo no histórico do git.
- Auditoria em 20/12/2026 (`dotnet list package --vulnerable --include-transitive`): **nenhum pacote vulnerável**.
- Pacotes diretos: NAudio 2.2.1, System.Management 10.0.0 e Velopack 1.2.161. O `--outdated` acusa NAudio 3.4.0
e System.Management 11.0.1 (versões maiores); não foram trocadas nesta linha, porque a atualização é uma
decisão à parte e exige repetir build, testes, smoke, matriz e bench.

## Pendências conhecidas

- Assinatura de código do instalador e do binário (a Microsoft Store assina o MSIX; falta para o Setup do GitHub). Revisão em 22/12/2026: segue
  sem certificado; não há prazo nem decisão de compra registrada — depende do dono do projeto.
- Restringir `--notify` a remetentes confiáveis — exigiria assinatura de scripts; hoje é aceito por design.
- Cifrar o resto dos ajustes: não planejado. Não há segredo ali, e cifrar atrapalharia suporte e backup. Só os links de calendário são cifrados.
- Espaço livre do disco: o app regrava os arquivos cifrados, mas o conteúdo legível de antes pode continuar no espaço livre até ser sobrescrito. O app não sobrescreve o espaço livre.
- Senha do Windows redefinida à força: ainda não testado num PC real. Os arquivos podem não abrir; o backup com senha é a saída (Etapa 133 em `STATUS.md`).
- Ajustes com segredo dentro: um endereço de agente com chave no link, ou um atalho com senha nos argumentos, fica legível em `settings.json`.
- Conta do Windows sem senha: num disco retirado, a cifra vale pouco. O BitLocker (ou a criptografia do dispositivo) cobre esse caso.
- Versão anterior instalada à mão sobre dados cifrados: ela não os abre, e pode mostrar notas e agenda vazias. Os arquivos ficam
  intactos, e reinstalar a 4.14.0 ou mais nova traz tudo de volta.
- Volta real para a 4.13.1 no app instalado: ainda não testada (`docs/VELOPACK.md`, seção 6).
