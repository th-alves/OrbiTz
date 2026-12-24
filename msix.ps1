<#
  msix.ps1 — monta o pacote MSIX do TzOrbity para a Microsoft Store.

  Uso (na pasta do projeto):
      powershell -NoProfile -ExecutionPolicy Bypass -File msix.ps1

  O que faz: publica o app em msix\layout, gera as imagens, põe a versão do TzOrbity.csproj no manifesto e empacota em
  msix\TzOrbity_<versão>.0_x64.msix. Não assina, não instala e não envia nada: a Store assina o pacote enviado no
  Partner Center. Ver docs/MSIX.md.

  Requisitos: .NET SDK e Windows SDK (makeappx.exe e makepri.exe).
#>
[CmdletBinding()]
param([switch]$NoPublish)

$ErrorActionPreference = "Stop"
Set-Location -LiteralPath $PSScriptRoot
function Fail($msg) { Write-Host "ERRO: $msg" -ForegroundColor Red; exit 1 }

$csproj = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot "TzOrbity.csproj"), [System.Text.Encoding]::UTF8)
if ($csproj -notmatch '<Version>(\d+\.\d+\.\d+)</Version>') { Fail "versão não encontrada no TzOrbity.csproj" }
$version = $Matches[1] + ".0"        # a Store exige 0 na quarta parte

$kits = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
$sdk = Get-ChildItem $kits -Directory -Filter "10.*" -ErrorAction SilentlyContinue |
    Where-Object { Test-Path (Join-Path $_.FullName "x64\makeappx.exe") } | Sort-Object { [version]$_.Name } | Select-Object -Last 1
if (-not $sdk) { Fail "Windows SDK não encontrado em $kits" }
$sdk = Join-Path $sdk.FullName "x64"

$out = Join-Path $PSScriptRoot "msix"
$layout = Join-Path $out "layout"
if (-not $NoPublish) {
    if (Test-Path $layout) { Remove-Item $layout -Recurse -Force }
    # Em arquivos soltos: dentro do pacote o executável único teria de se extrair numa pasta temporária.
    dotnet publish TzOrbity.csproj -c Release -r win-x64 -o $layout -p:PublishSingleFile=false -p:DebugType=none --nologo -v q
    if ($LASTEXITCODE -ne 0) { Fail "dotnet publish falhou" }
}
if (-not (Test-Path (Join-Path $layout "TzOrbity.exe"))) { Fail "msix\layout sem TzOrbity.exe" }

Add-Type -AssemblyName System.Drawing
$assets = Join-Path $layout "Assets"
New-Item -ItemType Directory -Force $assets | Out-Null
$art = [System.Drawing.Image]::FromFile((Join-Path $PSScriptRoot "Assets\TzOrbity.png"))
$mini = [System.Drawing.Image]::FromFile((Join-Path $PSScriptRoot "Assets\icon-mini.png"))     # o Tz maior no quadro: legível pequeno
function Save-Logo([string]$name, [int]$size, [double]$fill) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = "HighQualityBicubic"; $g.PixelOffsetMode = "HighQuality"
    $side = $size * $fill
    $from = if ($side -le 48) { $mini } else { $art }
    $g.DrawImage($from, [single](($size - $side) / 2), [single](($size - $side) / 2), [single]$side, [single]$side)
    $g.Dispose()
    $bmp.Save((Join-Path $assets $name), [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}
foreach ($scale in 100, 125, 150, 200, 400) {
    Save-Logo "StoreLogo.scale-$scale.png" ([math]::Round(50 * $scale / 100, [MidpointRounding]::AwayFromZero)) 1
    Save-Logo "Square44x44Logo.scale-$scale.png" (44 * $scale / 100) 1
    Save-Logo "Square150x150Logo.scale-$scale.png" ([math]::Round(150 * $scale / 100, [MidpointRounding]::AwayFromZero)) 0.62
}
# Barra de tarefas e menu Iniciar: sem o fundo colorido do Windows em volta.
foreach ($size in 16, 24, 32, 48, 256) {
    Save-Logo "Square44x44Logo.targetsize-$size.png" $size 1
    Save-Logo "Square44x44Logo.targetsize-${size}_altform-unplated.png" $size 1
}
$art.Dispose(); $mini.Dispose()

$manifest = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot "Package\AppxManifest.xml"), [System.Text.Encoding]::UTF8)
$manifest = $manifest.Replace('Version="0.0.0.0"', "Version=`"$version`"")
[System.IO.File]::WriteAllText((Join-Path $layout "AppxManifest.xml"), $manifest, (New-Object System.Text.UTF8Encoding $false))

$pri = Join-Path $out "priconfig.xml"
if (Test-Path (Join-Path $layout "resources.pri")) { Remove-Item (Join-Path $layout "resources.pri") }
& "$sdk\makepri.exe" createconfig /cf $pri /dq pt-BR /o | Out-Null
if ($LASTEXITCODE -ne 0) { Fail "makepri createconfig falhou" }
& "$sdk\makepri.exe" new /pr $layout /cf $pri /mn (Join-Path $layout "AppxManifest.xml") /of (Join-Path $layout "resources.pri") /o | Out-Null
if ($LASTEXITCODE -ne 0) { Fail "makepri new falhou" }

$package = Join-Path $out "TzOrbity_${version}_x64.msix"
& "$sdk\makeappx.exe" pack /d $layout /p $package /o | Select-Object -Last 3
if ($LASTEXITCODE -ne 0) { Fail "makeappx falhou" }
Write-Host ("Pronto: {0} ({1:0} MB)" -f $package, ((Get-Item $package).Length / 1MB)) -ForegroundColor Green
