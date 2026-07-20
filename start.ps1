$ErrorActionPreference = "Stop"
$project = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $project
$localSdk = Join-Path (Split-Path -Parent (Split-Path -Parent $project)) "work\.dotnet\dotnet.exe"
$dotnet = if (Test-Path $localSdk) { $localSdk } else { "dotnet" }
$env:DOTNET_CLI_HOME = Join-Path $project ".cli-home"
$env:NUGET_PACKAGES = Join-Path $project ".packages"
Write-Host "PaperTrade Lab: http://localhost:5080"
& $dotnet run --urls http://localhost:5080
