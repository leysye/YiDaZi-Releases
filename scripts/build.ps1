param(
    [string]$DownloadBaseUrl = ""
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$dotnet = Join-Path $root ".dotnet\dotnet.exe"
if (-not (Test-Path -LiteralPath $dotnet)) {
    $dotnet = (Get-Command dotnet -ErrorAction Stop).Source
}

[xml]$projectFile = Get-Content -LiteralPath (Join-Path $root "src\YiDaZi\YiDaZi.csproj") -Raw
$version = [string]($projectFile.Project.PropertyGroup |
    ForEach-Object { $_.Version } |
    Where-Object { -not [string]::IsNullOrWhiteSpace($_) } |
    Select-Object -First 1)
if ([string]::IsNullOrWhiteSpace($version)) {
    throw "YiDaZi.csproj does not define a product Version."
}
$artifacts = Join-Path $root "artifacts"
$publishDirectory = Join-Path $artifacts "publish\win-x64-v$version"
$archive = Join-Path $artifacts "YiDaZi-win-x64-v$version.zip"
$hashFile = "$archive.sha256"
$manifestFile = Join-Path $artifacts "update-manifest.json"

New-Item -ItemType Directory -Path $publishDirectory -Force | Out-Null

$env:DOTNET_CLI_HOME = Join-Path $root ".build\dotnet-home"
$env:NUGET_PACKAGES = Join-Path $root ".build\nuget-packages"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"

& $dotnet publish (Join-Path $root "src\YiDaZi\YiDaZi.csproj") `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $publishDirectory

if ($LASTEXITCODE -ne 0) {
    throw "Publish failed with exit code $LASTEXITCODE."
}

Copy-Item -LiteralPath (Join-Path $root "README.md") -Destination $publishDirectory -Force
Copy-Item -LiteralPath (Join-Path $root "CHANGELOG.md") -Destination $publishDirectory -Force
Copy-Item -LiteralPath (Join-Path $root "scripts\install-hy-mt2.ps1") -Destination $publishDirectory -Force
Copy-Item -Path (Join-Path $root "packaging\*") -Destination $publishDirectory -Force
Compress-Archive -Path (Join-Path $publishDirectory "*") -DestinationPath $archive -Force

$hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $(Split-Path -Leaf $archive)" | Set-Content -LiteralPath $hashFile -Encoding ascii

$downloadUrl = if ([string]::IsNullOrWhiteSpace($DownloadBaseUrl)) {
    Split-Path -Leaf $archive
} else {
    "$($DownloadBaseUrl.TrimEnd('/'))/$(Split-Path -Leaf $archive)"
}
@{
    version = $version
    downloadUrl = $downloadUrl
    sha256 = $hash
    releaseNotes = "请查看 ZIP 内的 CHANGELOG.md。"
} | ConvertTo-Json | Set-Content -LiteralPath $manifestFile -Encoding utf8

Write-Host "Archive : $archive"
Write-Host "SHA256  : $hash"
Write-Host "Manifest: $manifestFile"

