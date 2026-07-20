$ErrorActionPreference = "Stop"
$project = $PSScriptRoot
$outputRoot = Split-Path -Parent $project
$version = (Get-Content -LiteralPath (Join-Path $project "VERSION") -Raw).Trim()
$numericVersion = $version.TrimStart("V")
$output = Join-Path $outputRoot "installers\$version"
$portableZip = Join-Path $output "PaperTradeLab-Windows-x64-$version.zip"
$setup = Join-Path $output "PaperTradeLab-Setup-$version.exe"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

New-Item -ItemType Directory -Path $output -Force | Out-Null

$env:DOTNET_CLI_HOME = Join-Path $project ".cli-home"
$env:NUGET_PACKAGES = Join-Path $project ".packages"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"

& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $project "package-windows.ps1") -OutputRoot $output
if ($LASTEXITCODE -ne 0) { throw "Portable package build failed." }
if (-not (Test-Path -LiteralPath $csc)) { throw "Windows C# compiler was not found." }

$source = Join-Path $project "installer\PaperTradeLabInstaller.cs"
$compression = [Reflection.Assembly]::LoadWithPartialName("System.IO.Compression").Location
$compressionFileSystem = [Reflection.Assembly]::LoadWithPartialName("System.IO.Compression.FileSystem").Location
$forms = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Windows.Forms.dll"
$drawing = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Drawing.dll"
$icon = Join-Path $project "assets\PaperTradeLab.ico"

& $csc /nologo /target:winexe /optimize+ "/win32icon:$icon" "/out:$setup" "/resource:$portableZip,PaperTradeLab.Payload" "/reference:$compression" "/reference:$compressionFileSystem" "/reference:$forms" "/reference:$drawing" $source
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $setup)) { throw "Installer compilation failed." }

$versionedFiles = @(
    $setup,
    (Join-Path $project ".release\stage\PaperTradeLab.exe"),
    (Join-Path $project ".release\stage\PaperTradeLab.Uninstaller.exe"),
    (Join-Path $project ".release\stage\app\PaperTradeLab.dll")
)
foreach ($file in $versionedFiles) {
    $fileVersion = (Get-Item -LiteralPath $file).VersionInfo.FileVersion
    if ($fileVersion -ne $numericVersion) { throw "Version mismatch: $file is $fileVersion, expected $numericVersion." }
}

$hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash
$portableHash = (Get-FileHash -LiteralPath $portableZip -Algorithm SHA256).Hash
Set-Content -LiteralPath (Join-Path $output "PaperTradeLab-Setup-$version.sha256.txt") -Value "$hash  PaperTradeLab-Setup-$version.exe" -Encoding ASCII
Set-Content -LiteralPath (Join-Path $output "PaperTradeLab-Windows-x64-$version.sha256.txt") -Value "$portableHash  PaperTradeLab-Windows-x64-$version.zip" -Encoding ASCII
Copy-Item -LiteralPath (Join-Path $project "CHANGELOG.md") -Destination (Join-Path $output "CHANGELOG.md") -Force
Write-Host "Created: $setup"
Write-Host "SHA256: $hash"
