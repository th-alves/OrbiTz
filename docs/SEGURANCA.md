# Segurança — o que o app protege e o que ele não protege

O TzIsland é um app local: não tem servidor, conta nem banco de dados. A superfície se resume a três
perguntas — o que outro processo da mesma máquina pode fazer, o que fica gravado em disco e o que o app
baixa da internet. Este documento diz o que está coberto hoje e o que ainda não está.

## Superfície local

- **Pipe nomeado** (`TzIsland.ipc.v2`) aceita só processos do **usuário atual**
  (`PipeOptions.CurrentUserOnly`, não a DACL padrão do token, que varia com políticas da máquina).
- O pipe é **só de entrada**: o app lê comandos e não devolve nada. Os comandos são notificação, agente,
  timer, não perturbar, volume, mudo, página e mídia — nenhum lê arquivo, executa programa ou abre caminho.
- **Qualquer programa do mesmo usuário ainda pode forjar uma notificação** (`--notify`) ou mexer no volume.
  É o preço de aceitar hooks e scripts; não há como distinguir "meu hook" de "outro script meu" sem
  assinatura de scripts, que o app não faz.

## Dados em disco

- `%AppData%\TzIsland`: ajustes, notas, tarefas, água, agenda fixada e log. **Não são cifrados** — são do
  próprio usuário, na pasta do perfil dele, e ficam legíveis para backup e suporte.
- O cofre **DPAPI (CurrentUser)** cobre só o histórico **fixado** da área de transferência
  (`clipboard.bin` e as imagens fixadas). O resto do histórico vive em memória e não vai para o disco.
- O log guarda erro e estado (título de mídia, nome do app, transições da pílula); não guarda conteúdo de
  notas nem da área de transferência.
- **Backup** (`.zip`) recusa entradas com `..` ou subpasta, leva manifest com esquema/versão e recusa um
  backup de esquema mais novo em vez de importar pela metade.
- "Apagar dados" remove o cofre DPAPI e os PNGs fixados, não só o índice.

## Atualização

- Pacotes vêm do GitHub Releases por HTTPS e o Velopack confere o checksum do feed antes de aplicar.
- **Rollback** baixa o pacote cheio do Release daquela versão e confere tamanho e SHA256 (ou SHA1, em feed
  antigo) **contra o feed publicado naquele mesmo Release** — não confia só no TLS do download.
- Release retirado: `AllowVersionDowngrade` faz o app aceitar uma versão menor publicada como a mais
  recente; a versão de onde o usuário voltou fica retida (`UpdateHoldVersion`) para não ser reaplicada.
- **O instalador e o executável não são assinados.** É a maior lacuna: o SmartScreen mostra "editor
  desconhecido" e o Windows não tem como provar a origem do Setup. Resolver exige certificado de assinatura
  de código (OV/EV ou assinatura gerenciada), não código.

## Rede (só o necessário)

| Destino | Quando | Dá para desligar |
|---|---|---|
| GitHub Releases | verificação de atualização (a cada N horas) e rollback | não (é o canal de atualização) |
| Open-Meteo | clima nos widgets | sim, desligando o widget |
| LRCLIB | letra sincronizada | sim, em Privacidade |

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
- A marca de abertura é escrita só pela instância principal; `--notify`, `--bench` e `--shot` não mexem nela.
- **Fechamento inesperado:** `running.state` fica no disco enquanto o app roda e só sai no fechamento normal. Se sobrar na abertura seguinte, a ilha avisa que o app fechou sozinho e indica o relatório em Configurações → Diagnóstico. Exceção não tratada grava a assinatura na marca antes de o processo morrer, e o aviso mostra essa causa provável.

## Pendências conhecidas

- Assinatura de código do instalador e do binário (bloqueia confiança e o MSIX).
- Restringir `--notify` a remetentes confiáveis — exigiria assinatura de scripts; hoje é aceito por design.
- Cifrar os ajustes: não planejado. Não há segredo ali, e cifrar atrapalharia suporte e backup.
