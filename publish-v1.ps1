$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

Write-Host "Publicando NexusDock V1.0.1..." -ForegroundColor Cyan

dotnet publish .\NexusDock.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None `
  -p:DebugSymbols=false `
  -o .\publish\NexusDock

Write-Host ""
Write-Host "Pronto!" -ForegroundColor Green
Write-Host "Executavel: $PSScriptRoot\publish\NexusDock\NexusDock.exe"
