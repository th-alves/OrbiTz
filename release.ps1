<#
  release.ps1 — publica uma nova versão do TzOrbity com Velopack.

  Uso (na pasta do projeto):
      powershell -NoProfile -ExecutionPolicy Bypass -File release.ps1 2.4.1
      powershell -NoProfile -ExecutionPolicy Bypass -File release.ps1 2.4.1 -Notes "corrige o áudio"

    O que faz:
    1. confere a versão. Para publicar, ela já tem de estar no TzOrbity.csproj, com commit enviado ao main
       (com -NoUpload, o script mesmo atualiza <Version>)
    2. dotnet publish -c Release -r win-x64 -o publish
    3. tools\vpk.exe pack -> releases\ (instalador, pacotes e feed)
    4. vpk upload github -> publica os arquivos do último empacotamento

  Requisitos: .NET SDK, tools\vpk.exe (dotnet tool install vpk --tool-path tools)
  e autenticação no GitHub: variável de ambiente GH_TOKEN ou GITHUB_TOKEN
  (token com permissão "Contents: read and write" no repositório).
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$Version,

    [string]$Notes = "",

    [string]$Repo = "th-alves/TzOrbity",

    [string]$Channel = "win",

    # Pula o dotnet publish (reaproveita a pasta publish\ já gerada). Só com -NoUpload.
    [switch]$NoPublish,

    # Só empacota; não envia nada ao GitHub
    [switch]$NoUpload,

    # A chave reserva (.pem) do selo, quando a do dia a dia não está nesta conta do Windows (docs/VELOPACK.md, seção 7)
    [string]$Chave = ""
)

$ErrorActionPreference = "Stop"
Set-Location -LiteralPath $PSScriptRoot
# tools\vpk.exe é uma ferramenta .NET compilada para runtime mais antigo: sem o roll-forward ela
# recusa abrir quando só o .NET 8 está instalado.
$env:DOTNET_ROLL_FORWARD = "Major"

function Fail($msg) { Write-Host "ERRO: $msg" -ForegroundColor Red; exit 1 }
function Step($msg) { Write-Host "`n== $msg" -ForegroundColor Cyan }

# ---------------------------------------------------------------- validação
if ($Version -notmatch '^\d+\.\d+\.\d+$') { Fail "versão inválida '$Version' (use algo como 2.4.1)" }
$tag = "v$Version"


if (-not (Test-Path "TzOrbity.csproj")) {
    Fail "TzOrbity.csproj nao encontrado - rode o script na pasta do projeto."
}

if (-not (Test-Path "tools\vpk.exe")) {
    Fail "tools\vpk.exe não encontrado. Instale com: dotnet tool install vpk --tool-path tools"
}

# ---------------------------------------------------------------- versão: uma fonte, sem repetir número
# Republicar um número que já está no csproj não chega a quem já instalou: o Velopack não baixa uma versão
# igual à instalada, e o app fica na build antiga com o número novo na tela. Já aconteceu (v3.8.2), então
# o script recusa em vez de gerar mais um Release que ninguém recebe.
$csprojAtual = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot "TzOrbity.csproj"), [System.Text.Encoding]::UTF8)
$versaoAtual = if ($csprojAtual -match '<Version>([^<]+)</Version>') { $Matches[1] } else { "" }

if ($versaoAtual -and [version]$Version -lt [version]$versaoAtual) {
    Fail "$Version é menor que a versão atual do csproj ($versaoAtual). Use uma versão maior que $versaoAtual."
}

function Get-ReleaseResource($path) {
    try {
        return Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/$path" -Headers @{ "User-Agent" = "TzOrbity-release" } -Method Get
    } catch {
        if ($_.Exception.Response -and [int]$_.Exception.Response.StatusCode -eq 404) { return $null }
        throw
    }
}

function Confirm-ReleaseTarget {
    if (Get-ReleaseResource "releases/tags/$tag") { Fail "O Release $tag ja existe. Nao publique outra build com essa versao." }
    $ref = Get-ReleaseResource "git/ref/tags/$tag"
    if (!$ref) { return }
    $head = git rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0 -or !$head -or $ref.object.type -ne 'commit' -or $ref.object.sha -ne $head -or $versaoAtual -ne $Version) {
        Fail "A tag $tag precisa apontar diretamente para HEAD e corresponder a versao do projeto."
    }
    $changes = git status --porcelain --untracked-files=all -- . ':(exclude)release.ps1' ':(exclude)AGENTS.md'
    if ($LASTEXITCODE -ne 0 -or $changes) { Fail "Existem alteracoes fora da tag $tag. Confira git status." }
    if ($NoPublish) { Fail "A tag existente exige uma build nova para evitar reutilizar executaveis antigos." }
    Write-Host "Tag $tag confirmada em $head, sem Release publico."
}
Confirm-ReleaseTarget

# O Release aponta para um commit. Se a build levar algo que não está nele (um .cs solto, um som, uma alteração não commitada),
# ninguém consegue conferir depois de onde saiu o que foi distribuído.
function Confirm-ReleaseSource {
    # A pasta publish\ pode ter sido gerada com outro código: só uma build nova prova que veio deste commit.
    if ($NoPublish) { Fail "-NoPublish so vale com -NoUpload. Para publicar, o executavel e gerado de novo." }
    $script:head = git rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0 -or !$head) { Fail "nao foi possivel ler o commit atual." }
    $fontes = '*.cs', '*.csproj', '*.targets', '*.xaml', 'app.manifest', 'Assets', 'Fonts', 'Sounds'
    $sobra = git status --porcelain --untracked-files=all -- $fontes
    if ($LASTEXITCODE -ne 0 -or $sobra) { Fail "Ha codigo fora do commit. Faca o commit antes de publicar:`n$($sobra -join "`n")" }
    if ($versaoAtual -ne $Version) { Fail "O projeto esta em $versaoAtual. Faca o commit da versao $Version antes de publicar." }
    $main = Get-ReleaseResource "commits/main"
    if (!$main -or $main.sha -ne $head) { Fail "O commit atual nao e o main do GitHub. Envie o main antes de publicar." }
}
$head = ""
if (-not $NoUpload) { Confirm-ReleaseSource }
# ---------------------------------------------------------------- 1. versão no csproj
Step "Atualizando a versão para $Version em TzOrbity.csproj"

$csprojPath = Join-Path $PSScriptRoot "TzOrbity.csproj"
$utf8NoBom = [System.Text.UTF8Encoding]::new($false)
$csproj = [System.IO.File]::ReadAllText($csprojPath, [System.Text.Encoding]::UTF8)

if ($csproj -match '<Version>([^<]+)</Version>') {
    $atual = $Matches[1]

    if ($atual -eq $Version) {
        Write-Host "já estava em $Version"
    }
    else {
        $csproj = $csproj -replace '<Version>[^<]+</Version>', "<Version>$Version</Version>"
        [System.IO.File]::WriteAllText($csprojPath, $csproj, $utf8NoBom)
        Write-Host "versão anterior: $atual -> $Version"
    }
}
else {
    $csproj = $csproj -replace ('(<TargetFramework>[^<]*</TargetFramework>)'), ('$1' + "`n    " + '<Version>' + $Version + '</Version>')
    [System.IO.File]::WriteAllText($csprojPath, $csproj, $utf8NoBom)
    Write-Host 'tag Version criada'
}

# ---------------------------------------------------------------- 2. publish
if (-not $NoPublish) {
    Step "dotnet publish -c Release -r win-x64 -o publish"
    # O pacote leva tudo o que estiver em publish\ e o dotnet publish não apaga o que é de builds anteriores.
    # Foi assim que a 4.3.0 saiu com 253 arquivos a mais. A pasta é só saída de build: começa vazia.
    $publishDir = Join-Path $PSScriptRoot "publish"
    if (Test-Path -LiteralPath $publishDir) { Remove-Item -LiteralPath $publishDir -Recurse -Force }
    & dotnet publish -c Release -r win-x64 -o publish -p:RestoreLockedMode=true

    if ($LASTEXITCODE -ne 0) {
        Fail "falha no dotnet publish"
    }
}
else {
    Write-Host "publish pulado (-NoPublish)" -ForegroundColor Yellow
}

if (-not (Test-Path "publish\TzOrbity.exe")) {
    Fail "publish/TzOrbity.exe nao existe - rode sem -NoPublish."
}

# Com um executável de nome antigo no pacote, Core/Rebrand.cs acharia que a versão antiga segue instalada e não migraria os dados.
$sobras = @(Get-ChildItem "publish" -Filter "*.exe" | Where-Object { $_.Name -notin "TzOrbity.exe", "createdump.exe" })
if ($sobras.Count -gt 0) {
    Fail "publish\ tem executável de uma build antiga ($($sobras.Name -join ', ')). Rode sem -NoPublish."
}

$builtVersion = (Get-Item -LiteralPath "publish\TzOrbity.exe").VersionInfo.ProductVersion
if (($builtVersion -split '\+', 2)[0] -ne $Version) {
    Fail "Executavel em publish e '$builtVersion', esperado '$Version'. Empacotamento cancelado."
}

# ---------------------------------------------------------------- 2b. a build publicada passa no fixture
# Empacotar uma build que reprova o fixture repete o problema de outro jeito: o pacote sai, o app atualiza
# e a tela continua errada. O fixture do Início roda fora da tela e devolve código 1 quando algo muda.
Step "Conferindo a build com o fixture do Início"
$shotDir = Join-Path $env:TEMP ("tzorbity-shot-" + [guid]::NewGuid().ToString("N"))
# --defaults: confere a build, e não o Início que quem publica montou neste PC.
# WinExe não tem console: o PowerShell não espera nem preenche $LASTEXITCODE ao chamar direto.
$shotProc = Start-Process -FilePath (Join-Path $PSScriptRoot "publish\TzOrbity.exe") `
    -ArgumentList @("--shot", $shotDir, "--fixture", "--defaults") -Wait -PassThru -NoNewWindow
$shotCode = $shotProc.ExitCode
Remove-Item -LiteralPath $shotDir -Recurse -Force -ErrorAction SilentlyContinue
if ($shotCode -ne 0) { Fail "a build em publish\ reprovou o fixture do Início (código $shotCode). Nada foi empacotado." }
Write-Host "fixture OK" -ForegroundColor Green


# ---------------------------------------------------------------- 3. vpk pack
Step "Empacotando com Velopack ($Version, canal $Channel)"
if (-not (Test-Path "releases")) { New-Item -ItemType Directory -Path "releases" | Out-Null }

# Id da instalação (Rebrand.InstallId), igual desde a primeira versão: com outro, quem já tem o app não atualizaria.
$packId = "TzIsland"
& "tools\vpk.exe" pack `
    -u $packId -v $Version -p publish -e TzOrbity.exe `
    --runtime win-x64 `
    --packTitle TzOrbity --packAuthors Thigas -i Assets\TzOrbity.ico `
    -c $Channel -o releases -y
if ($LASTEXITCODE -ne 0) { Fail "falha no vpk pack" }

$manifest = "releases\assets.$Channel.json"

if (-not (Test-Path $manifest)) {
    Fail "manifesto $manifest não encontrado"
}

# O vpk batiza o instalador e o portátil com o id. Quem baixa vê o nome do app: os dois são renomeados aqui e no
# manifesto que o upload lê. Os .nupkg ficam como estão, porque o feed e as instalações existentes os procuram pelo id.
$manifestText = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot $manifest))
foreach ($sufixo in "$Channel-Setup.exe", "$Channel-Portable.zip") {
    $de = "$packId-$sufixo"; $para = "TzOrbity-$sufixo"
    if (-not (Test-Path "releases\$de") -or -not $manifestText.Contains("`"$de`"")) { Fail "o vpk não gerou $de" }
    Move-Item -LiteralPath "releases\$de" -Destination "releases\$para" -Force
    $manifestText = $manifestText.Replace("`"$de`"", "`"$para`"")
}
[System.IO.File]::WriteAllText((Join-Path $PSScriptRoot $manifest), $manifestText, $utf8NoBom)

$assetsPack = @(Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json)

if ($assetsPack.Count -eq 0) {
    Fail "nenhum arquivo encontrado no manifesto"
}

$arquivos = @($assetsPack | ForEach-Object { $_.RelativeFileName })

Write-Host ("gerados neste pack: " + ($arquivos -join ", "))

# O selo diz ao app instalado que este pacote saiu daqui, mesmo que a conta do GitHub caia em outras mãos (docs/VELOPACK.md).
$temSelo = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot "Core\UpdateKeys.cs")) -match 'All = \{ "'
if ($temSelo) {
    Step "Assinando o pacote"
    $assinar = @("assinar", $Version); if ($Chave) { $assinar += $Chave }
    & dotnet run --project tools\selo -c Release -- @assinar
    if ($LASTEXITCODE -ne 0) { Fail "o pacote nao foi assinado. Nada foi publicado." }
}
else { Write-Host "aviso: sem chave de assinatura; crie uma com tools\selo (docs/VELOPACK.md)" -ForegroundColor Yellow }

if ($NoUpload) { Write-Host "`nEmpacotado. Upload pulado (-NoUpload)." -ForegroundColor Yellow; exit 0 }

# ---------------------------------------------------------------- 4. GitHub Release
Step "Publicando o Release $tag em $Repo"
$semRascunho = "Nada foi ao ar. Apague o rascunho $tag no GitHub, se houver, antes de rodar de novo."

$token = if ($env:GH_TOKEN) {
    $env:GH_TOKEN
} elseif ($env:GITHUB_TOKEN) {
    $env:GITHUB_TOKEN
} else {
    ""
}

if (-not $token) {
    Fail "defina GH_TOKEN (ou GITHUB_TOKEN) com permissão de escrita em Contents."
}

# Pelo ambiente, e não na linha de comando, que qualquer programa do usuário e os registros de processos enxergam.
$env:VPK_TOKEN = $token
& "tools\vpk.exe" upload github `
    --outputDir "releases" `
    --channel $Channel `
    --repoUrl "https://github.com/$Repo" `
    --merge `
    --releaseName "TzOrbity $Version" `
    --tag $tag `
    --targetCommitish $head

$enviado = $LASTEXITCODE
Remove-Item Env:VPK_TOKEN -ErrorAction SilentlyContinue
if ($enviado -ne 0) {
    Fail "falha no envio pelo Velopack. $semRascunho"
}
# ---------------------------------------------------------------- 4b. selo, notas e publicação
# O vpk deixa um rascunho, que ninguém vê. Ele só vai ao ar completo: sem o selo os apps recusariam a versão, e um Release
# imutável não aceita mais nenhum arquivo depois de publicado.
Step "Conferindo o rascunho e publicando"
$headers = @{
    Authorization = "Bearer $token"
    "User-Agent"  = "TzOrbity-release"
    Accept        = "application/vnd.github+json"
}
try {
    $api = "https://api.github.com/repos/$Repo/releases"
    $lista = Invoke-RestMethod -Uri "${api}?per_page=30" -Headers $headers -Method Get
    $rascunho = @($lista | Where-Object { $_.draft -and $_.tag_name -eq $tag })
    if ($rascunho.Count -ne 1) { Fail "esperava um rascunho $tag no GitHub e achei $($rascunho.Count). $semRascunho" }
    $rascunho = $rascunho[0]

    # O que chegou lá é o que saiu daqui?
    $pacote = "$packId-$Version-full.nupkg"
    $hash = (Get-FileHash -LiteralPath "releases\$pacote" -Algorithm SHA256).Hash
    $enviado = @($rascunho.assets | Where-Object { $_.name -eq $pacote })
    if ($enviado.Count -ne 1) { Fail "o rascunho nao tem $pacote. $semRascunho" }
    if ($enviado[0].digest -and $enviado[0].digest -ne "sha256:$hash") { Fail "$pacote no GitHub e diferente do local. $semRascunho" }

    if ($temSelo) {
        foreach ($velho in @($rascunho.assets | Where-Object { $_.name -eq "selo.win.json" })) {
            Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/releases/assets/$($velho.id)" -Headers $headers -Method Delete | Out-Null
        }
        $selo = [System.IO.File]::ReadAllBytes((Join-Path $PSScriptRoot "releases\selo.win.json"))
        Invoke-RestMethod -Uri "https://uploads.github.com/repos/$Repo/releases/$($rascunho.id)/assets?name=selo.win.json" -Method Post `
            -Headers $headers -ContentType "application/json" -Body $selo | Out-Null
    }

    $publicar = @{ draft = $false }
    if ($Notes) { $publicar.body = $Notes }
    $bytes = [System.Text.Encoding]::UTF8.GetBytes(($publicar | ConvertTo-Json -Depth 3))
    Invoke-RestMethod -Uri "$api/$($rascunho.id)" -Method Patch -Headers $headers -ContentType "application/json; charset=utf-8" -Body $bytes | Out-Null
    Write-Host "publicado" -ForegroundColor Green
}
catch { Fail "o Release ficou em rascunho no GitHub ($($_.Exception.Message)). $semRascunho" }

# ---------------------------------------------------------------- 5. conferência
Step "Conferindo o feed publico"
$feed = "https://github.com/$Repo/releases/latest/download/releases.$Channel.json"
try {
    Invoke-WebRequest -Uri $feed -Method Head -MaximumRedirection 5 -UseBasicParsing | Out-Null
    Write-Host "feed OK" -ForegroundColor Green
}
catch { Write-Host "aviso: feed sem resposta por enquanto" -ForegroundColor Yellow }

# O feed já responde, mas com a versão certa? Um feed que serve outra versão é exatamente o que deixa
# usuários presos numa build antiga sem ninguém notar. A publicação já aconteceu, então o aviso é vermelho
# e o script termina com código 1: quem publicou precisa abrir o Release e conferir.
Step "Conferindo a versão servida pelo feed"
try {
    $feedData = Invoke-RestMethod -Uri ($feed + "?t=" + [DateTime]::UtcNow.Ticks) -Headers @{ "User-Agent" = "TzOrbity-release" } -Method Get
    $servida = @($feedData.Assets | ForEach-Object { $_.Version } | Sort-Object -Unique)
    if ($servida -contains $Version) {
        Write-Host "feed serve a versão $Version" -ForegroundColor Green
    }
    else {
        Write-Host "ERRO: o feed serve $($servida -join ', ') e deveria servir $Version. Confira o Release $tag." -ForegroundColor Red
        exit 1
    }
}
catch { Write-Host "aviso: feed não pôde ser lido ($($_.Exception.Message))" -ForegroundColor Yellow }

Write-Host ("Publicado: https://github.com/" + $Repo + "/releases/tag/" + $tag)
