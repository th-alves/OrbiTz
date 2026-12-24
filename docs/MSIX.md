# Pacote da Microsoft Store (MSIX)

O TzOrbity tem dois canais com o mesmo código: o instalador do GitHub (Velopack) e o pacote da Store (MSIX). O app descobre
em qual está por `Core/Packaged.cs`. Só o pacote tem a identidade que o Windows exige para ler notificações de outros apps
(`UserNotificationListener`), como as do WhatsApp.

| | GitHub (Velopack) | Store (MSIX) |
|---|---|---|
| Quem atualiza | o app, pelos Releases | a Store |
| Iniciar com o Windows | chave Run do registro | `windows.startupTask` do manifesto |
| Assinatura | nenhuma (o SmartScreen avisa) | da própria Store, sem custo |
| Notificações de outros apps | não | sim, depois que o usuário permitir |

## Montar

    powershell -NoProfile -ExecutionPolicy Bypass -File msix.ps1

Gera `msix\TzOrbity_<versão>.0_x64.msix` com a versão do `TzOrbity.csproj`. Precisa do Windows SDK. Não assina, não instala e
não envia nada. A identidade reservada no Partner Center está em `Package/AppxManifest.xml`; `DisplayName` tem de ser
igual ao nome reservado lá, "TzOrbity" (Store ID `9NR4X96F4CJ5`, família `ByTygaZ.TzOrbity_ttz47de132bcg`).

## Enviar

No Partner Center, em Pacotes, envie o `.msix` sem assinar. O formulário vai pedir:

- **Política de privacidade** (regra 10.5.1): `https://th-alves.github.io/TzOrbity/privacidade.html`. A fonte é `docs/privacidade.html`; copie para o ramo `gh-pages` a cada mudança.
- **Justificativa de `runFullTrust`:** app de área de trabalho WPF que controla brilho, volume e uma janela sempre visível.
- **Justificativa de `userNotificationListener`:** mostrar na ilha as notificações que o usuário já recebe, depois que ele permite.
- **Conteúdo gerado por IA** (regra 11.16): dizer na descrição que o Orb pode usar uma IA, marcar isso no envio e ter um canal para avisos. O contato da política cumpre esse papel.
- **Consentimento** (regra 10.5.2): enviar dados pessoais a terceiros exige que a pessoa aceite antes e possa desistir. O app pergunta no Início antes de buscar clima, letras e capas de vídeo, e cada um tem um botão em Privacidade e dados.

## Testar neste PC antes de enviar

O Windows não instala pacote sem assinatura confiável. Há dois jeitos, e os dois mudam a segurança do PC:

1. Ligar o **Modo de desenvolvedor** e registrar a pasta: `Add-AppxPackage -Register msix\layout\AppxManifest.xml`.
2. Assinar com um certificado de teste cujo Subject seja o `Publisher` do manifesto e confiar nele neste PC.

Desinstale a cópia do GitHub, ou não deixe as duas abertas: elas usam os mesmos dados. Dentro do pacote, o Windows guarda
os arquivos novos de `%AppData%\TzOrbity` numa pasta particular do app, apagada na desinstalação; os que já existiam
continuam no lugar.
