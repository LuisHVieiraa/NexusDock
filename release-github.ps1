param(
    [Parameter(Mandatory=$true)]
    [string]$RepoUrl,

    [string]$Version = "1.1.2",

    [string]$ReleaseName = ""
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$VpkVersion = "1.2.0"
$PublishDir = Join-Path $PSScriptRoot "publish\velopack"
$ReleasesDir = Join-Path $PSScriptRoot "Releases"

if ([string]::IsNullOrWhiteSpace($ReleaseName)) {
    $ReleaseName = "NexusDock $Version"
}

Write-Host ""
Write-Host "NexusDock $Version - Release GitHub + Velopack" -ForegroundColor Cyan
Write-Host "Repositorio: $RepoUrl"
Write-Host ""

if (Test-Path $PublishDir) {
    Remove-Item $PublishDir -Recurse -Force
}

New-Item -ItemType Directory -Force -Path $PublishDir | Out-Null
New-Item -ItemType Directory -Force -Path $ReleasesDir | Out-Null

dotnet restore .\NexusDock.csproj

dotnet publish .\NexusDock.csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $PublishDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish falhou. A release não será empacotada."
}

# This file is shipped inside the package. The app uses it to discover
# the public GitHub repository that hosts Velopack releases.
Set-Content `
    -Path (Join-Path $PublishDir "update-source.txt") `
    -Value $RepoUrl `
    -Encoding UTF8

Write-Host "Preparando vpk $VpkVersion..." -ForegroundColor DarkCyan

$hasVpk = Get-Command vpk -ErrorAction SilentlyContinue
if (-not $hasVpk) {
    dotnet tool install -g vpk --version $VpkVersion
} else {
    dotnet tool update -g vpk --version $VpkVersion | Out-Null
}

# Download previous release metadata/packages so Velopack can create deltas.
# It is normal for the first release to have nothing to download.
try {
    vpk download github --repoUrl $RepoUrl --outputDir $ReleasesDir
} catch {
    Write-Host "Nenhuma release Velopack anterior encontrada. Continuando como primeira release." -ForegroundColor Yellow
}

vpk pack `
    --packId "LuisVieira.NexusDock" `
    --packVersion $Version `
    --packDir $PublishDir `
    --mainExe "NexusDock.exe" `
    --packTitle "NexusDock" `
    --packAuthors "Luis Vieira" `
    --icon ".\Assets\nexus.ico" `
    --outputDir $ReleasesDir `
    --channel "win"

Write-Host ""
Write-Host "Pacotes criados em: $ReleasesDir" -ForegroundColor Green
Write-Host ""
Write-Host "Para PUBLICAR no GitHub agora, execute:" -ForegroundColor Cyan
Write-Host "vpk upload github --repoUrl `"$RepoUrl`" --outputDir `"$ReleasesDir`" --publish --releaseName `"$ReleaseName`" --tag `"v$Version`""
Write-Host ""
Write-Host "Se o repositorio for privado, sera necessario --token. Nao coloque token dentro do aplicativo." -ForegroundColor Yellow
