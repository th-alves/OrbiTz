# Velopack — empacotar, instalar e atualizar o TzOrbity

O app usa o **Velopack** para instalar e se atualizar (substitui o Inno Setup). O `installer.iss` é legado e não é usado pelo release.

## O que já está no código
- `App.xaml.cs`: `VelopackApp.Build().SetAutoApplyOnStartup(true).Run()` é a **primeira** linha do `OnStartup`.
- `Services/UpdateService.cs`: usa `UpdateManager` + `GithubSource` (`https://github.com/th-alves/TzOrbity`).
  - verifica a cada N horas (Configurações > Geral), baixa o pacote em segundo plano e avisa na ilha;
  - "Atualizar agora" encerra o app e o `Update.exe` do Velopack aplica e reabre;
  - `SetAutoApplyOnStartup(true)` aplica automaticamente o pacote baixado na próxima abertura.
- Em `dotnet run` (sem instalação Velopack) as atualizações ficam desativadas com o motivo na tela.

## Id da instalação: não muda
O id do Velopack é `TzIsland`, o mesmo desde a primeira versão (`Rebrand.InstallId`). Não aparece na interface, no
instalador nem no site. **Não troque**: é por ele que quem já instalou é reconhecido.

| Chave | Por quê |
|---|---|
| `packId` `TzIsland` (`UpdateService.PackId`, `<VpkPackId>`, `-u` do `release.ps1`) | a instalação existente só aceita pacotes com esse id; com outro, ninguém recebe a atualização |
| `%LocalAppData%\TzIsland`, `TzIsland-X.Y.Z-full.nupkg` | derivam do `packId`; o instalador e o portátil são renomeados pelo `release.ps1` |
| mutex `TzIsland.SingleInstance` e pipe `TzIsland.ipc.v2` | impedem duas ilhas abertas e mantêm os comandos chegando à instância principal |

O que muda na atualização: o executável passa a `TzOrbity.exe`, e o título (`--packTitle TzOrbity`) faz o Velopack
renomear o atalho e o item em Aplicativos. O executável de nome antigo na raiz da instalação continua abrindo o app novo.
Na primeira abertura, `Core/Rebrand.cs` **copia** a pasta de dados do nome anterior para `%AppData%\TzOrbity` e o início com o
Windows passa para o nome novo. Builds de desenvolvimento e o portátil não migram enquanto a versão antiga estiver
instalada: usam a pasta antiga. A pasta antiga fica como estava: quem voltar para uma versão anterior à 4.8.0 encontra
os dados do dia da atualização, e o que mudar lá não volta (use Exportar/Importar backup para levar).

Hooks ou atalhos feitos à mão para dentro de `...\current\` param de funcionar; aponte para
`%LocalAppData%\TzIsland\TzOrbity.exe`.

**Repositório:** versões anteriores à 4.8.0 procuram atualizações em endereços antigos (os nomes estão em
`Rebrand.OldNames`) e chegam a `th-alves/TzOrbity` pelo redirecionamento do GitHub. **Nunca crie outro repositório com
um desses nomes na mesma conta:** isso desfaz o redirecionamento e deixa essas versões sem atualização.

## 1. Ferramenta
    dotnet tool install vpk --tool-path tools      # uma vez; fica em tools\vpk.exe

## 2. Gerar um release
A versão vem do `TzOrbity.csproj` (`<Version>`). Publique e empacote:

    dotnet publish -c Release -r win-x64 -o publish
    tools\vpk.exe pack -u TzIsland -v 2.4.0 -p publish -e TzOrbity.exe -c win -o releases

Saída em `releases\`: `TzIsland-win-Setup.exe` (instalador; o `release.ps1` troca para `TzOrbity-win-Setup.exe`), `TzIsland-2.4.0-full.nupkg`,
`RELEASES-win` e `releases.win.json` (o feed que o app lê).

### Atalho: `release.cmd` / `release.ps1`
Faz os passos 2, 3 e 4 de uma vez (publica, empacota e envia ao GitHub). Antes, aumente `<Version>` no `.csproj`, faça o commit e
envie ao `main`: o script só publica uma build limpa do commit que está no `main` do GitHub.
No cmd, dentro da pasta do projeto:

    release 2.4.1
    release 2.4.1 -Notes "corrige o áudio"

(o `release.cmd` só chama o `release.ps1`, que também pode ser executado direto)

    powershell -NoProfile -ExecutionPolicy Bypass -File release.ps1 2.4.1 -Notes "corrige o áudio"

Opções: `-NoUpload` (só empacota; aqui o script mesmo atualiza a versão) e, junto dela, `-NoPublish` (reaproveita `publish\`).
Precisa de `GH_TOKEN` (ou `GITHUB_TOKEN`) no ambiente, com permissão *Contents: read and write*.

## 3. Instalar
Rode `releases\TzOrbity-win-Setup.exe`. Ele instala em `%LocalAppData%\TzIsland` (sem pedir admin),
cria atalhos e registra a desinstalação. O `installer.iss` é legado e não é usado pelo release.

## 4. Publicar a atualização
Envie para o Release do GitHub (tag `vX.Y.Z`) **todos** os arquivos de `releases\`:

    gh release create v2.4.1 releases\* --title "TzOrbity 2.4.1" --notes "..."

Próxima versão = aumentar `<Version>` no `.csproj`, repetir o passo 2 e publicar o Release novo.
Repositório privado: defina `TZORBITY_GH_TOKEN` (token com leitura de Releases) antes de abrir o app.

## 5. Testar o fluxo de atualização
Instale a versão anterior pelo Setup, publique o Release novo e use Configurações > Geral > "Procurar agora"
(ou espere o intervalo). O app baixa, avisa na ilha e aplica em "Atualizar agora" ou ao reabrir.

O que precisa ser conferido, na ordem (é o caminho que todo usuário existente percorre):
> Status em 19/12/2026: fluxo **3.10.1 → 3.11.0 testado numa instalação Velopack real** (Setup 3.10.1 → verificação →
> delta de 33,5 MB baixado → aplicado ao reabrir → dados intactos → próxima verificação sem laço).
>
> Status em 22/12/2026: a linha **4.x (4.0.0 → 4.1.0, rollback real)** ainda **não** foi testada numa instalação
> Velopack limpa; o build de desenvolvimento não ativa atualizações. Este teste continua pendente e precisa de uma
> máquina/conta limpa com o Setup de uma versão 4.x anterior. O rollback (seção 6) também ainda não foi exercitado
> num ciclo real de instalação Velopack — só coberto por testes do UpdateService e pelo fluxo acima.

> Status em 25/12/2026: ensaio com o selo ligado, em pacotes do Velopack com outro id, na edição portátil e com um servidor local no lugar do
> GitHub, sem abrir a ilha: atualização por delta e pelo pacote cheio, aplicação na abertura e **rollback** funcionaram; versão sem selo, com selo de outra,
> com selo editado, delta trocado e pacote deixado na pasta foram recusados. Falta o mesmo caminho pelo GitHub e pelo Setup.

1. **Verificação**: "Nova versão X disponível" e o download chega a 100%.
2. **Aplicação**: "Atualizar agora" reinicia o app e a versão mostrada em Configurações muda.
3. **Delta**: a mesma atualização partindo de uma instalação da versão imediatamente anterior deve baixar
   o delta (poucos MB; 34 MB no 3.11.0), não o pacote cheio (180 MB no 3.11.0). A pasta
   `%LocalAppData%\TzIsland\packages` mostra qual pacote foi usado.
4. **Dados intactos**: notas, tarefas, layout e fixados continuam iguais depois do reinício.
5. **Sem laço**: a próxima verificação diz "Você está na versão mais recente" e não baixa nada de novo.

Uma máquina limpa (ou outra conta do Windows) é o jeito honesto de fazer esse teste: a instalação de
desenvolvimento não é Velopack e as atualizações ficam desativadas nela.

## 6. Voltar de versão (rollback)

São dois caminhos, para dois problemas diferentes:

**a) Uma pessoa voltou de uma versão ruim.** Configurações > Geral > **Voltar para a versão X**
(aparece quando o app sabe de onde veio). O app baixa o pacote cheio daquela versão direto do Release,
confere o pacote, apaga o pacote mais novo que estivesse baixado e aplica no fechamento. A versão de onde
se voltou fica **retida** (`UpdateHoldVersion` no `settings.json`), senão a próxima verificação a aplicaria
de novo em minutos. "Retomar atualizações" libera a pausa; uma versão mais nova que a retida passa sozinha.

**b) O release inteiro está ruim.** Apague o Release ruim no GitHub e publique a versão boa como o Release mais recente (uma tag nova, por
exemplo `v3.5.1`, com o código da versão anterior). O app tem `AllowVersionDowngrade`, mas só aceita a
versão menor se o Release da instalada não existir mais (a lista do GitHub atrasa logo depois de publicar). Aí ele avisa "A versão atual foi retirada: voltando para a X" e aplica pelo caminho normal de
atualização — o mesmo que já foi testado. É o caminho para todo mundo de uma vez; o (a) é para quem quer
sair antes.

O botão (a) não aparece em build de desenvolvimento nem quando não há versão anterior registrada.

**Dados cifrados (a partir da 4.14.0).** Uma versão anterior à 4.14.0 não lê os arquivos cifrados (`docs/SEGURANCA.md`). Por isso, ao
voltar para uma delas, pelo (a) ou por um release retirado (b), o app tenta deixar os dados legíveis antes de aplicar a troca, ao fechar.
Se algum arquivo não abrir, a troca não acontece e o app segue na versão atual. Uma importação à
espera do reinício entra antes, e os backups automáticos voltam ao formato que a versão antiga lê. Se o fechamento falhar, nada disso roda
e a troca também não: na abertura, o Velopack compara com a versão instalada e só deve aplicar um pacote mais novo (não testado com um mais antigo).
Instalar uma versão anterior à mão, pelo Setup, também pula esse passo: a versão antiga então não abre os dados. Reinstalar a 4.14.0 ou
uma mais nova resolve, sem perda, porque os arquivos continuam na pasta de dados.

## 7. Chave de assinatura das atualizações (selo)

Sem ela, quem tomasse a conta do GitHub entregaria um programa qualquer a todos os usuários. Criar uma vez só:

    dotnet run --project tools/selo -- nova-chave E:\

São duas chaves. A do dia a dia fica nesta conta do Windows, que só a usa para assinar e não a exporta. A **reserva** vai para a pasta
indicada (de preferência um pendrive), com a senha pedida na hora. O comando escreve as chaves públicas em `Core/UpdateKeys.cs`; faça o
commit desse arquivo. Daí em diante o `release.ps1` assina sozinho e se recusa a publicar sem selo.

- Logo depois, sele também a versão que já está no ar: `dotnet run --project tools/selo -- assinar X.Y.Z` e anexe `releases\selo.win.json` ao
  Release dela. Sem isso, retirar a primeira versão selada não traz ninguém de volta (seção 6b).
- **Guarde a reserva fora deste PC e a senha em outro lugar.** Formatou o PC? Publique com ela: `release.ps1 ... -Chave E:\tzorbity-chave-reserva.pem`.
  Sem as duas, quem já tem o app nunca mais atualiza sozinho.
- Vale a partir da versão **seguinte** à que levar as chaves: é a instalada que confere a nova.
- Não troque as chaves de `UpdateKeys.cs`: as instalações existentes só aceitam as que já têm dentro.
- O app recusa uma versão sem selo e diz isso em Configurações → Atualizações. Um Release publicado à mão precisa do `selo.win.json`.

## Pendências conhecidas
- As tags remotas acompanham o `<Version>` do `TzOrbity.csproj` (hoje `4.14.0`). Um clone local pode ficar para trás porque `release.ps1` cria a tag só no GitHub; rode `git fetch --tags` para alinhar (não criar tag à mão).
- Falta o teste real de instalação/atualização/rollback da linha 4.x numa máquina limpa (ver seção 5).
- O instalador e o executável não são assinados (ver `docs/SEGURANCA.md`); o SmartScreen mostra "editor desconhecido".

## Desinstalar
Configurações do Windows > Aplicativos > TzOrbity (o Velopack remove a instalação; `%AppData%\TzOrbity`
com suas configurações permanece — apague à mão se quiser). Quem usava o app com um nome anterior tem também a cópia
antiga em `%AppData%`: para não deixar nada, apague todas; se só a nova for apagada, a antiga é copiada de novo.
