$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$dotnet = Join-Path $root ".dotnet\dotnet.exe"
if (-not (Test-Path -LiteralPath $dotnet)) {
    $dotnet = (Get-Command dotnet -ErrorAction Stop).Source
}

$env:DOTNET_CLI_HOME = Join-Path $root ".build\dotnet-home"
$env:NUGET_PACKAGES = Join-Path $root ".build\nuget-packages"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"

& $dotnet run --project (Join-Path $root "tests\YiDaZi.SmokeTests\YiDaZi.SmokeTests.csproj") -c Release
if ($LASTEXITCODE -ne 0) {
    throw "Smoke tests failed with exit code $LASTEXITCODE."
}

