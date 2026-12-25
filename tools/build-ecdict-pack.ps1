param(
    [string]$OutputPath = (Join-Path $PSScriptRoot "..\artifacts\offline-packs\YiDaZi-offline-ecdict-en-zh.zip")
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$cacheDirectory = Join-Path $root ".cache\ecdict"
$csvPath = Join-Path $cacheDirectory "ecdict.csv"
$licensePath = Join-Path $root "packaging\ECDICT-LICENSE.txt"
$csvUrl = "https://raw.githubusercontent.com/skywind3000/ECDICT/master/ecdict.csv"

New-Item -ItemType Directory -Path $cacheDirectory -Force | Out-Null
if (-not (Test-Path -LiteralPath $csvPath) -or (Get-Item -LiteralPath $csvPath).Length -lt 60000000) {
    curl.exe --http1.1 -L --fail --retry 20 --retry-delay 2 --retry-all-errors -C - -o $csvPath $csvUrl
    if ($LASTEXITCODE -ne 0) {
        throw "ECDICT download failed."
    }
}

if ((Get-Item -LiteralPath $csvPath).Length -lt 60000000) {
    throw "ECDICT CSV size is unexpectedly small."
}

python (Join-Path $PSScriptRoot "build-ecdict-pack.py") `
    --csv $csvPath `
    --license $licensePath `
    --output $OutputPath `
    --version "2026.10.31"

if ($LASTEXITCODE -ne 0) {
    throw "ECDICT pack build failed."
}

$hash = (Get-FileHash -LiteralPath $OutputPath -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $(Split-Path -Leaf $OutputPath)" |
    Set-Content -LiteralPath "$OutputPath.sha256" -Encoding ascii
Write-Host "Offline pack SHA256: $hash"

