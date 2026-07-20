$ErrorActionPreference = "Stop"
$source = Split-Path -Parent $MyInvocation.MyCommand.Path
$payload = Join-Path $source "payload.zip"
$installDir = Join-Path $env:LOCALAPPDATA "PaperTradeLab"
$backup = Join-Path $env:TEMP ("papertrade-data-" + [Guid]::NewGuid().ToString("N") + ".json")

if (-not (Test-Path -LiteralPath $payload)) { throw "Installer payload is missing." }

$oldPid = Join-Path $installDir "papertrade.pid"
if (Test-Path -LiteralPath $oldPid) {
    $savedPid = Get-Content -LiteralPath $oldPid -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($savedPid) { Stop-Process -Id $savedPid -Force -ErrorAction SilentlyContinue }
}

$existingData = Join-Path $installDir "app\data\papertrade.json"
if (Test-Path -LiteralPath $existingData) { Copy-Item -LiteralPath $existingData -Destination $backup -Force }

if (Test-Path -LiteralPath $installDir) { Remove-Item -LiteralPath $installDir -Recurse -Force }
New-Item -ItemType Directory -Path $installDir -Force | Out-Null
Expand-Archive -LiteralPath $payload -DestinationPath $installDir -Force

if (Test-Path -LiteralPath $backup) {
    $dataDir = Join-Path $installDir "app\data"
    New-Item -ItemType Directory -Path $dataDir -Force | Out-Null
    Copy-Item -LiteralPath $backup -Destination (Join-Path $dataDir "papertrade.json") -Force
    Remove-Item -LiteralPath $backup -Force -ErrorAction SilentlyContinue
}

$launcher = Join-Path $installDir "PaperTradeLab.exe"
$shell = New-Object -ComObject WScript.Shell
$desktopShortcut = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath("Desktop")) "PaperTrade Lab.lnk"))
$desktopShortcut.TargetPath = $launcher
$desktopShortcut.WorkingDirectory = $installDir
$desktopShortcut.Description = "PaperTrade Lab 虚拟炒股学习系统"
$desktopShortcut.Save()

$startMenu = Join-Path ([Environment]::GetFolderPath("Programs")) "PaperTrade Lab"
New-Item -ItemType Directory -Path $startMenu -Force | Out-Null
$menuShortcut = $shell.CreateShortcut((Join-Path $startMenu "PaperTrade Lab.lnk"))
$menuShortcut.TargetPath = $launcher
$menuShortcut.WorkingDirectory = $installDir
$menuShortcut.Description = "PaperTrade Lab 虚拟炒股学习系统"
$menuShortcut.Save()

$uninstallKey = "HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\PaperTradeLab"
$uninstallCommand = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + (Join-Path $installDir "Uninstall-PaperTradeLab.ps1") + '"'
& reg.exe add $uninstallKey /v DisplayName /t REG_SZ /d "PaperTrade Lab" /f | Out-Null
& reg.exe add $uninstallKey /v DisplayVersion /t REG_SZ /d "10.0.1" /f | Out-Null
& reg.exe add $uninstallKey /v Publisher /t REG_SZ /d "PaperTrade Lab Local Build" /f | Out-Null
& reg.exe add $uninstallKey /v DisplayIcon /t REG_SZ /d $launcher /f | Out-Null
& reg.exe add $uninstallKey /v InstallLocation /t REG_SZ /d $installDir /f | Out-Null
& reg.exe add $uninstallKey /v UninstallString /t REG_SZ /d $uninstallCommand /f | Out-Null
& reg.exe add $uninstallKey /v NoModify /t REG_DWORD /d 1 /f | Out-Null
& reg.exe add $uninstallKey /v NoRepair /t REG_DWORD /d 1 /f | Out-Null

Start-Process -FilePath $launcher -WorkingDirectory $installDir
