param(
    [Parameter(Mandatory = $true)]
    [string]$ModelPath,

    [Parameter(Mandatory = $true)]
    [string]$ModelName,

    [Parameter(Mandatory = $true)]
    [string]$ExpectedSha256,

    [string]$OllamaExe = (Join-Path $env:LOCALAPPDATA 'Programs\Ollama\ollama.exe')
)

$ErrorActionPreference = "Stop"

$resolvedModel = (Resolve-Path -LiteralPath $ModelPath).Path
if (-not (Test-Path -LiteralPath $resolvedModel -PathType Leaf)) {
    throw "Hy-MT2 model file was not found: $ModelPath"
}

if (-not (Test-Path -LiteralPath $OllamaExe -PathType Leaf)) {
    throw "Ollama executable was not found: $OllamaExe"
}

$actualHash = (Get-FileHash -LiteralPath $resolvedModel -Algorithm SHA256).Hash
if (-not [string]::Equals(
        $actualHash,
        $ExpectedSha256,
        [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Hy-MT2 SHA256 mismatch. Expected $ExpectedSha256, got $actualHash."
}

$modelFile = Split-Path -Leaf $resolvedModel
$digest = "sha256:$($actualHash.ToLowerInvariant())"
$template = '<｜hy_begin▁of▁sentence｜>{{ if .System }}{{ .System }}<｜hy_place▁holder▁no▁3｜>{{ end }}{{ if .Prompt }}<｜hy_User｜>{{ .Prompt }}{{ end }}<｜hy_Assistant｜>'
$createBody = @{
    model = $ModelName
    files = @{
        $modelFile = $digest
    }
    template = $template
    parameters = @{
        temperature = 0.7
        top_p = 0.6
        top_k = 20
        repeat_penalty = 1.05
        num_ctx = 4096
        num_predict = 4096
    }
    stream = $false
} | ConvertTo-Json -Depth 8

$baseUri = "http://127.0.0.1:11434"
$serverReady = $false
try {
    Invoke-RestMethod -Uri "$baseUri/api/version" -TimeoutSec 5 | Out-Null
    $serverReady = $true
}
catch {
    $server = Start-Process -FilePath $OllamaExe -ArgumentList "serve" `
        -PassThru -WindowStyle Hidden
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        Start-Sleep -Milliseconds 500
        try {
            Invoke-RestMethod -Uri "$baseUri/api/version" -TimeoutSec 2 | Out-Null
            $serverReady = $true
            break
        }
        catch {
            if ($server.HasExited) {
                throw "Ollama server exited before it became available."
            }
        }
    }
}

if (-not $serverReady) {
    throw "Ollama server did not become available."
}

try {
    Invoke-WebRequest -Uri "$baseUri/api/create" -Method Post `
        -ContentType "application/json; charset=utf-8" -Body $createBody | Out-Null
}
catch {
    Invoke-WebRequest -Uri "$baseUri/api/blobs/$digest" -Method Post `
        -ContentType "application/octet-stream" -InFile $resolvedModel | Out-Null
    Invoke-WebRequest -Uri "$baseUri/api/create" -Method Post `
        -ContentType "application/json; charset=utf-8" -Body $createBody | Out-Null
}

& $OllamaExe show $ModelName
if ($LASTEXITCODE -ne 0) {
    throw "ollama show failed with exit code $LASTEXITCODE."
}

Write-Host "Installed $ModelName from $resolvedModel"
Write-Host "SHA256 $actualHash"
