$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$installer = Join-Path $root ".dotnet-install.ps1"

Invoke-WebRequest -UseBasicParsing "https://dot.net/v1/dotnet-install.ps1" -OutFile $installer
& $installer -Channel "8.0" -Quality "GA" -InstallDir (Join-Path $root ".dotnet") -NoPath

