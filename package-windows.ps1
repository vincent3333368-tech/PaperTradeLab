param(
    [string]$OutputRoot = (Join-Path $PSScriptRoot "..")
)

$ErrorActionPreference = "Stop"
$project = $PSScriptRoot
$workspace = Split-Path -Parent (Split-Path -Parent $project)
$bundledDotnet = Join-Path $workspace "work\.dotnet\dotnet.exe"
$dotnetCandidates = @($env:PAPERTRADE_DOTNET, $bundledDotnet, (Join-Path $project ".dotnet\dotnet.exe"), "C:\Program Files\dotnet\dotnet.exe", "dotnet") | Where-Object { $_ }
$dotnet = $null
foreach ($candidate in $dotnetCandidates) {
    try {
        $sdks = & $candidate --list-sdks 2>$null
        if ($LASTEXITCODE -eq 0 -and $sdks) { $dotnet = $candidate; break }
    } catch { }
}
if (-not $dotnet) { throw "A .NET 8 SDK was not found. Set PAPERTRADE_DOTNET to a dotnet.exe that has an SDK." }
$dotnetRoot = Split-Path -Parent $dotnet
$version = (Get-Content -LiteralPath (Join-Path $project "VERSION") -Raw).Trim()
$stage = Join-Path $project ".release\stage"
$zip = Join-Path $OutputRoot "PaperTradeLab-Windows-x64-$version.zip"
$publish = Join-Path $project ".release\publish"

$env:DOTNET_CLI_HOME = Join-Path $project ".cli-home"
$env:NUGET_PACKAGES = Join-Path $project ".packages"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:APPDATA = Join-Path $project ".build-appdata"
New-Item -ItemType Directory -Path (Join-Path $env:APPDATA "NuGet") -Force | Out-Null

Remove-Item -LiteralPath $publish -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $zip -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $publish, (Join-Path $stage "app"), (Join-Path $stage "runtime") -Force | Out-Null

& $dotnet restore (Join-Path $project "PaperTradeLab.csproj") --configfile (Join-Path $project "NuGet.Config")
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed with exit code $LASTEXITCODE" }
& $dotnet publish (Join-Path $project "PaperTradeLab.csproj") -c Release --no-restore --self-contained false -o $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

Copy-Item -Path (Join-Path $publish "*") -Destination (Join-Path $stage "app") -Recurse -Force
Remove-Item -LiteralPath (Join-Path $stage "app\data") -Recurse -Force -ErrorAction SilentlyContinue
Copy-Item -Path (Join-Path $project "packaging\windows\data") -Destination (Join-Path $stage "app") -Recurse -Force

Copy-Item -LiteralPath (Join-Path $dotnetRoot "dotnet.exe") -Destination (Join-Path $stage "runtime\dotnet.exe") -Force
Copy-Item -LiteralPath (Join-Path $dotnetRoot "LICENSE.txt") -Destination (Join-Path $stage "runtime\LICENSE.txt") -Force
Copy-Item -LiteralPath (Join-Path $dotnetRoot "ThirdPartyNotices.txt") -Destination (Join-Path $stage "runtime\ThirdPartyNotices.txt") -Force
Copy-Item -Path (Join-Path $dotnetRoot "host") -Destination (Join-Path $stage "runtime") -Recurse -Force
New-Item -ItemType Directory -Path (Join-Path $stage "runtime\shared") -Force | Out-Null
Copy-Item -Path (Join-Path $dotnetRoot "shared\Microsoft.NETCore.App") -Destination (Join-Path $stage "runtime\shared") -Recurse -Force
Copy-Item -Path (Join-Path $dotnetRoot "shared\Microsoft.AspNetCore.App") -Destination (Join-Path $stage "runtime\shared") -Recurse -Force

Get-ChildItem -LiteralPath (Join-Path $project "packaging\windows") -File | Where-Object { $_.Extension -ne ".cs" } | Copy-Item -Destination $stage -Force
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) { throw "Windows C# compiler was not found." }
$launcherOutput = Join-Path $stage "PaperTradeLab.exe"
$launcherSource = Join-Path $project "packaging\windows\PaperTradeLabLauncher.cs"
$icon = Join-Path $project "assets\PaperTradeLab.ico"
& $csc /nologo /target:winexe /optimize+ "/win32icon:$icon" "/out:$launcherOutput" $launcherSource
if ($LASTEXITCODE -ne 0) { throw "Launcher compilation failed with exit code $LASTEXITCODE" }
$uninstallerOutput = Join-Path $stage "PaperTradeLab.Uninstaller.exe"
$uninstallerSource = Join-Path $project "packaging\windows\PaperTradeLabUninstaller.cs"
$forms = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Windows.Forms.dll"
$drawing = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Drawing.dll"
& $csc /nologo /target:winexe /optimize+ "/win32icon:$icon" "/out:$uninstallerOutput" "/reference:$forms" "/reference:$drawing" $uninstallerSource
if ($LASTEXITCODE -ne 0) { throw "Uninstaller compilation failed with exit code $LASTEXITCODE" }
Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $zip -CompressionLevel Optimal

$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
Write-Host "Created: $zip"
Write-Host "SHA256: $hash"
