[CmdletBinding()]
param(
    [string]$ExecutablePath,
    [switch]$DisableStartup
)

$ErrorActionPreference = "Stop"

$repositoryRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($ExecutablePath)) {
    $publishRoot = Join-Path $repositoryRoot "artifacts\publish"
    $latestPublish = Get-ChildItem -LiteralPath $publishRoot -Directory -ErrorAction SilentlyContinue |
        Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName "YiDaZi.exe") } |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1
    $ExecutablePath = if ($latestPublish) {
        Join-Path $latestPublish.FullName "YiDaZi.exe"
    }
    else {
        Join-Path $publishRoot "win-x64\YiDaZi.exe"
    }
}

$executable = [System.IO.Path]::GetFullPath($ExecutablePath)
$desktopDirectory = [Environment]::GetFolderPath("Desktop")
$startupDirectory = [Environment]::GetFolderPath("Startup")
$desktopShortcut = Join-Path $desktopDirectory "译搭子.lnk"
$startupShortcut = Join-Path $startupDirectory "译搭子.lnk"

if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) {
    throw "找不到译搭子可执行文件：$executable"
}

$executableDirectory = Split-Path -Parent $executable
$shell = New-Object -ComObject WScript.Shell

function New-YiDaZiShortcut {
    param(
        [string]$Path,
        [string]$Arguments
    )

    $shortcut = $shell.CreateShortcut($Path)
    $shortcut.TargetPath = $executable
    $shortcut.Arguments = $Arguments
    $shortcut.WorkingDirectory = $executableDirectory
    $shortcut.IconLocation = "$executable,0"
    $shortcut.Description = if ($Arguments) {
        "译搭子便携版 - 开机后台启动"
    }
    else {
        "译搭子便携版"
    }

    $shortcut.Save()
}

New-YiDaZiShortcut -Path $desktopShortcut -Arguments ""

if ($DisableStartup) {
    Remove-Item -LiteralPath $startupShortcut -Force -ErrorAction SilentlyContinue
}
else {
    New-YiDaZiShortcut -Path $startupShortcut -Arguments "--background"
}

[pscustomobject]@{
    Executable = $executable
    DesktopShortcut = $desktopShortcut
    StartupShortcut = if ($DisableStartup) { "<removed>" } else { $startupShortcut }
    StartupMode = if ($DisableStartup) { "disabled" } else { "background" }
} | Format-List
