param(
    [string]$RepoUrl = "https://github.com/SEU_USUARIO/NexusDock",
    [string]$Version = "1.1.3"
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$VpkVersion = "1.2.0"
$PublishDir = Join-Path $PSScriptRoot "publish\velopack"
$ReleasesDir = Join-Path $PSScriptRoot "Releases"

if (Test-Path $PublishDir) {
    Remove-Item $PublishDir -Recurse -Force
}

New-Item -ItemType Directory -Force -Path $PublishDir | Out-Null
New-Item -ItemType Directory -Force -Path $ReleasesDir | Out-Null

dotnet publish .\NexusDock.csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $PublishDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish falhou. O instalador não será gerado."
}

Set-Content `
    -Path (Join-Path $PublishDir "update-source.txt") `
    -Value $RepoUrl `
    -Encoding UTF8

$hasVpk = Get-Command vpk -ErrorAction SilentlyContinue
if (-not $hasVpk) {
    dotnet tool install -g vpk --version $VpkVersion
} else {
    dotnet tool update -g vpk --version $VpkVersion | Out-Null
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
Write-Host "INSTALADOR PRONTO." -ForegroundColor Green
Write-Host "Abra a pasta: $ReleasesDir"
Write-Host "Use o Setup gerado pelo Velopack para instalar."
