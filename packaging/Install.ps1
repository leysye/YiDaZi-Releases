[CmdletBinding()]
param(
    [string]$InstallRoot = $(Join-Path ([Environment]::GetFolderPath("LocalApplicationData")) "Programs\YiDaZi"),
    [string]$StartMenuFolder = $(Join-Path ([Environment]::GetFolderPath("ApplicationData")) "Microsoft\Windows\Start Menu\Programs"),
    [string]$DesktopFolder = $(Join-Path ([Environment]::GetFolderPath("Desktop")) ""),
    [switch]$DesktopShortcut,
    [switch]$NoLaunch,
    [switch]$NoShortcuts,
    [switch]$NoRegistry
)

$ErrorActionPreference = "Stop"
$productName = [string]::Concat([char]0x8BD1, [char]0x642D, [char]0x5B50)
$packageDirectory = Split-Path -Parent $MyInvocation.MyCommand.Path
$sourceExecutable = Join-Path $packageDirectory "YiDaZi.exe"
$installRoot = [IO.Path]::GetFullPath($InstallRoot)
$installedExecutable = Join-Path $installRoot "YiDaZi.exe"
$uninstallScript = Join-Path $installRoot "Uninstall.ps1"
$dataRootConfigPath = "HKCU:\Software\YiDaZi"
$configuredDataRoot = (Get-ItemProperty `
    -LiteralPath $dataRootConfigPath `
    -Name "DataRoot" `
    -ErrorAction SilentlyContinue).DataRoot
$dataRoot = if ([string]::IsNullOrWhiteSpace($configuredDataRoot)) {
    Join-Path ([Environment]::GetFolderPath("LocalApplicationData")) "YiDaZi"
}
else {
    [IO.Path]::GetFullPath($configuredDataRoot)
}

if (-not (Test-Path -LiteralPath $sourceExecutable)) {
    throw "YiDaZi.exe was not found. Extract the complete ZIP before running Install.cmd."
}

$running = Get-Process -Name "YiDaZi" -ErrorAction SilentlyContinue | Where-Object {
    $_.Path -and [IO.Path]::GetFullPath($_.Path).StartsWith(
        $installRoot,
        [StringComparison]::OrdinalIgnoreCase)
}
if ($running) {
    throw "YiDaZi is running. Exit it from the tray before installing."
}

New-Item -ItemType Directory -Path $installRoot -Force | Out-Null
Copy-Item -LiteralPath $sourceExecutable -Destination $installedExecutable -Force
foreach ($file in @("README.md", "CHANGELOG.md")) {
    $source = Join-Path $packageDirectory $file
    if (Test-Path -LiteralPath $source) {
        Copy-Item -LiteralPath $source -Destination (Join-Path $installRoot $file) -Force
    }
}

$escapedInstallRoot = $installRoot.Replace("'", "''")
$escapedDataRoot = $dataRoot.Replace("'", "''")
$escapedStartMenuFolder = ([IO.Path]::GetFullPath($StartMenuFolder)).Replace("'", "''")
$escapedDesktopFolder = ([IO.Path]::GetFullPath($DesktopFolder)).Replace("'", "''")
$uninstallContent = @"
[CmdletBinding()]
param(
    [switch]`$PurgeUserData,
    [switch]`$Quiet
)
`$ErrorActionPreference = "Stop"
`$productName = [string]::Concat([char]0x8BD1, [char]0x642D, [char]0x5B50)
`$installRoot = '$escapedInstallRoot'
`$dataRoot = '$escapedDataRoot'
`$startMenuFolder = '$escapedStartMenuFolder'
`$desktopFolder = '$escapedDesktopFolder'
`$startMenuLink = Join-Path `$startMenuFolder (`$productName + ".lnk")
`$desktopLink = Join-Path `$desktopFolder (`$productName + ".lnk")
`$registryPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\YiDaZi"
`$dataRootConfigPath = "HKCU:\Software\YiDaZi"

if (-not `$Quiet -and -not `$PurgeUserData) {
    `$answer = Read-Host "Delete settings, credentials and translation history? Type Y to delete; press Enter to keep them"
    `$PurgeUserData = `$answer -match '^(?i:y|yes)$'
}

Get-Process -Name "YiDaZi" -ErrorAction SilentlyContinue | ForEach-Object {
    if (`$_.Path -and [IO.Path]::GetFullPath(`$_.Path).StartsWith(
        `$installRoot,
        [StringComparison]::OrdinalIgnoreCase)) {
        Stop-Process -Id `$_.Id -Force
    }
}

Remove-Item -LiteralPath `$startMenuLink -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath `$desktopLink -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath `$registryPath -Recurse -Force -ErrorAction SilentlyContinue
if (`$PurgeUserData -and (Test-Path -LiteralPath `$dataRoot)) {
    Remove-Item -LiteralPath `$dataRoot -Recurse -Force
}
if (`$PurgeUserData) {
    Remove-Item -LiteralPath `$dataRootConfigPath -Recurse -Force -ErrorAction SilentlyContinue
}

`$escapedInstallRoot = `$installRoot.Replace("'", "''")
Start-Process -FilePath "powershell.exe" -WindowStyle Hidden -ArgumentList @(
    "-NoProfile",
    "-Command",
    "Start-Sleep -Milliseconds 700; Remove-Item -LiteralPath '`$escapedInstallRoot' -Recurse -Force -ErrorAction SilentlyContinue"
) -WorkingDirectory `$env:TEMP

Write-Host "YiDaZi was uninstalled."
if (-not `$PurgeUserData) {
    Write-Host ("Settings and history were kept at: " + `$dataRoot)
}
"@
Set-Content -LiteralPath $uninstallScript -Value $uninstallContent -Encoding UTF8

if (-not $NoShortcuts) {
    New-Item -ItemType Directory -Path $StartMenuFolder -Force | Out-Null
    $shell = New-Object -ComObject WScript.Shell
    $startMenuShortcutPath = Join-Path $StartMenuFolder ($productName + ".lnk")
    $startMenuShortcut = $shell.CreateShortcut($startMenuShortcutPath)
    $startMenuShortcut.TargetPath = $installedExecutable
    $startMenuShortcut.WorkingDirectory = $installRoot
    $startMenuShortcut.Description = "YiDaZi translation tool"
    $startMenuShortcut.IconLocation = $installedExecutable + ",0"
    $startMenuShortcut.Save()

    if ($DesktopShortcut) {
        New-Item -ItemType Directory -Path $DesktopFolder -Force | Out-Null
        $desktopShortcutPath = Join-Path $DesktopFolder ($productName + ".lnk")
        $desktopShellShortcut = $shell.CreateShortcut($desktopShortcutPath)
        $desktopShellShortcut.TargetPath = $installedExecutable
        $desktopShellShortcut.WorkingDirectory = $installRoot
        $desktopShellShortcut.Description = "YiDaZi translation tool"
        $desktopShellShortcut.IconLocation = $installedExecutable + ",0"
        $desktopShellShortcut.Save()
    }
}

if (-not $NoRegistry) {
    $version = (Get-Item -LiteralPath $installedExecutable).VersionInfo.ProductVersion
    $uninstallCommand = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$uninstallScript`""
    $registryPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\YiDaZi"
    New-Item -Path $registryPath -Force | Out-Null
    Set-ItemProperty -Path $registryPath -Name "DisplayName" -Value $productName
    Set-ItemProperty -Path $registryPath -Name "DisplayVersion" -Value $version
    Set-ItemProperty -Path $registryPath -Name "Publisher" -Value "YiDaZi"
    Set-ItemProperty -Path $registryPath -Name "DisplayIcon" -Value $installedExecutable
    Set-ItemProperty -Path $registryPath -Name "InstallLocation" -Value $installRoot
    Set-ItemProperty -Path $registryPath -Name "UninstallString" -Value $uninstallCommand
    New-ItemProperty -Path $registryPath -Name "NoModify" -Value 1 -PropertyType DWord -Force | Out-Null
    New-ItemProperty -Path $registryPath -Name "NoRepair" -Value 1 -PropertyType DWord -Force | Out-Null
}

Write-Host ("Installation completed: " + $installedExecutable)
if (-not $NoLaunch) {
    Start-Process -FilePath $installedExecutable
}
