# Segurança — o que o app protege e o que ele não protege

O TzOrbity é um app local: não tem servidor, conta nem banco de dados. A superfície se resume a três
perguntas — o que outro processo da mesma máquina pode fazer, o que fica gravado em disco e o que o app
baixa da internet. Este documento diz o que está coberto hoje e o que ainda não está.

## Superfície local

- **Pipe nomeado** (`Ipc.PipeName`) aceita só processos do **usuário atual**
  (`PipeOptions.CurrentUserOnly`, não a DACL padrão do token, que varia com políticas da máquina).
- O pipe é **só de entrada**: o app lê comandos e não devolve nada. Os comandos são notificação, agente,
  timer, não perturbar, volume, mudo, página e mídia — nenhum lê arquivo, executa programa ou abre caminho.
- **Qualquer programa do mesmo usuário ainda pode forjar uma notificação** (`--notify`) ou mexer no volume.
  É o preço de aceitar hooks e scripts; não há como distinguir "meu hook" de "outro script meu" sem
  assinatura de scripts, que o app não faz.

## Dados em disco

- **Sessões do Claude Code** (`~/.claude/projects`, módulo IA): leitura local do fim do arquivo, **só leitura**; nada vai para o log nem sai do PC, só uma mensagem curta aparece na interface.
- `%AppData%\TzOrbity`: ajustes, notas, tarefas, água, agenda fixada e log. **Não são cifrados** — são do
  próprio usuário, na pasta do perfil dele, e ficam legíveis para backup e suporte.
- O cofre **DPAPI (CurrentUser)** cobre só o histórico **fixado** da área de transferência
  (`clipboard.bin` e as imagens fixadas). O resto do histórico vive em memória e não vai para o disco.
- O log guarda erros e estado da pílula, sem registrar título ou nome do player. Caminhos e URLs são
  ocultados nos registros e relatórios de diagnóstico.
- **Backup** (`.zip`) usa um manifesto com esquema/versão, valida os dados antes da restauração e limita os
  arquivos elegíveis aos dados reconhecidos pelo TzOrbity e às imagens fixadas em `clips/`. Os dados gerais
  dentro do ZIP ficam legíveis, portanto guarde os backups em um local privado.
  - **Local** (também usado pelo backup automático) inclui os itens fixados da área de transferência.
    O cofre `clipboard.bin` e as imagens atuais são protegidos pelo DPAPI do perfil de origem. Backups
    antigos podem conter `clipboard.json` e imagens em claro.
  - **Portátil** funciona entre computadores e perfis do Windows. Leva ajustes, notas, tarefas, agenda,
    históricos de foco e água e referências da bandeja. Exclui o cofre `clipboard.bin`, o formato legado
    `clipboard.json` e todas as entradas de imagens em `clips/`. Usa o mesmo esquema 2 do backup local.
  - Em **Configurações → Privacidade e dados → Backup**, use **Importar sem fixados…** para recuperar os demais dados
    de um backup local de outro perfil, inclusive se o cofre não puder ser aberto. A restauração seletiva
    mantém os itens fixados já existentes no destino e aguarda o reinício do aplicativo para aplicar os dados.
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
  antigo) **contra o feed publicado naquele mesmo Release** — não confia só no TLS do download.
- Release retirado: `AllowVersionDowngrade` faz o app aceitar uma versão menor, só se o Release da instalada não existir mais, como a mais
  recente; a versão de onde o usuário voltou fica retida (`UpdateHoldVersion`) para não ser reaplicada.
- **O instalador e o executável não são assinados.** É a maior lacuna: o SmartScreen mostra "editor
  desconhecido" e o Windows não tem como provar a origem do Setup. Resolver exige certificado de assinatura
  de código (OV/EV ou assinatura gerenciada), não código.

## Rede (só o necessário)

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
reconhece no próprio PC. "Escutar sempre" vem desligado; o microfone fecha com o PC bloqueado ou suspenso.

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
- **Chave:** cifrada com DPAPI em `orb-ai.bin`; fora do `settings.json`, dos backups e do log. Vale só para o endereço em que
  foi dada, e o app não segue redirecionamento. Endereço sem https só é aceito neste PC.
- **O que volta:** a IA escolhe entre as ações da ilha, com valores limitados, e no máximo três por fala. "Abrir" só abre o
  que está no menu Iniciar. O resultado da pesquisa na web só vira texto: um site não consegue mandar o Orb fazer nada.
- **Terceiros:** o Google usa o conteúdo do plano grátis do Gemini para melhorar os produtos dele; os ajustes avisam.

**WhatsApp (`Core/WhatsApp.cs`, `Services/WhatsAppSearch.cs`):** a ilha **envia** mensagens, só quando o usuário pede, para
quem ele disse e com o texto dele. Abre o link do próprio WhatsApp (`whatsapp://send`) com o texto e usa a tela "Enviar mensagem
para" pela via dos leitores de tela: escreve o nome, lê os nomes que ela devolve, marca a linha e aperta o botão. Na conversa que se abre, confere o campo de texto e aperta o Enviar. Garantias:
- Só envia se houver uma única pessoa possível; senão a ilha mostra os nomes e pergunta. Um grupo "Família da Maria" não é a Maria.
- Antes de apertar, confere que a janela é do aplicativo da Meta, que só essa linha está marcada e que surgiu um único botão novo.
- Pedido por voz espera 5 s, com o nome e o texto à vista, e pode ser cancelado. Só diz "enviada" quando o campo da conversa certa, que tinha exatamente o texto pedido, esvazia depois do Enviar.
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

## Dependências

- Auditoria em 20/12/2026 (`dotnet list package --vulnerable --include-transitive`): **nenhum pacote vulnerável**.
- Pacotes diretos: NAudio 2.2.1, System.Management 8.0.0 e Velopack 1.2.161. O `--outdated` acusa NAudio 3.4.0
e System.Management 11.0.1 (versões maiores); não foram trocadas nesta linha, porque a atualização é uma
decisão à parte e exige repetir build, testes, smoke, matriz e bench.

## Pendências conhecidas

- Assinatura de código do instalador e do binário (a Microsoft Store assina o MSIX; falta para o Setup do GitHub). Revisão em 22/12/2026: segue
  sem certificado; não há prazo nem decisão de compra registrada — depende do dono do projeto.
- Restringir `--notify` a remetentes confiáveis — exigiria assinatura de scripts; hoje é aceito por design.
- Cifrar os ajustes: não planejado. Não há segredo ali, e cifrar atrapalharia suporte e backup.
