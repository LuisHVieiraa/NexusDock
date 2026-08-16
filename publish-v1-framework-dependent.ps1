$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

dotnet publish .\NexusDock.csproj `
  -c Release `
  -r win-x64 `
  --self-contained false `
  -p:PublishSingleFile=true `
  -p:DebugType=None `
  -p:DebugSymbols=false `
  -o .\publish\NexusDock

Write-Host "Pronto: $PSScriptRoot\publish\NexusDock\NexusDock.exe" -ForegroundColor Green
