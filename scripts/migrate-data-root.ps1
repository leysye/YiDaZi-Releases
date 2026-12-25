[CmdletBinding()]
param(
    [string]$SourceRoot = (Join-Path $env:LOCALAPPDATA "YiDaZi"),
    [string]$TargetRoot = (Join-Path $env:LOCALAPPDATA "YiDaZiData"),
    [string]$RegistryKey = "HKCU:\Software\YiDaZi",
    [switch]$SkipRegistry,
    [switch]$SkipProcessCheck
)

$ErrorActionPreference = "Stop"

function Normalize-Directory {
    param([string]$Path)

    if ([string]::IsNullOrWhiteSpace($Path)) {
        throw "目录不能为空。"
    }

    return [System.IO.Path]::GetFullPath($Path).TrimEnd(
        [System.IO.Path]::DirectorySeparatorChar,
        [System.IO.Path]::AltDirectorySeparatorChar)
}

function Get-FileSha256 {
    param([string]$Path)
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-PathRelativeTo {
    param(
        [string]$Root,
        [string]$Path
    )

    $normalizedRoot = Normalize-Directory $Root
    $normalizedPath = [System.IO.Path]::GetFullPath($Path)
    $prefix = $normalizedRoot + [System.IO.Path]::DirectorySeparatorChar
    if (-not $normalizedPath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "路径不在预期目录中：$normalizedPath"
    }

    return $normalizedPath.Substring($prefix.Length)
}

$source = Normalize-Directory $SourceRoot
$target = Normalize-Directory $TargetRoot
if ([string]::Equals($source, $target, [StringComparison]::OrdinalIgnoreCase)) {
    throw "源目录和目标目录相同，不需要迁移。"
}

if (-not (Test-Path -LiteralPath $source -PathType Container)) {
    throw "源数据目录不存在：$source"
}

if (-not $SkipProcessCheck) {
    $running = @(Get-Process -Name "YiDaZi" -ErrorAction SilentlyContinue)
    if ($running.Count -gt 0) {
        throw "译搭子仍在运行，请先从托盘退出后再迁移。"
    }
}

New-Item -ItemType Directory -Path $target -Force | Out-Null

if (-not $SkipRegistry) {
    if (Test-Path -LiteralPath $RegistryKey) {
        $existingRegistryRoot = (Get-ItemProperty `
            -LiteralPath $RegistryKey `
            -Name "DataRoot" `
            -ErrorAction SilentlyContinue).DataRoot
    }

    if (-not [string]::IsNullOrWhiteSpace($existingRegistryRoot) -and
        -not [string]::Equals(
            (Normalize-Directory $existingRegistryRoot),
            $target,
            [StringComparison]::OrdinalIgnoreCase)) {
        throw "现有注册表数据目录指向其他位置：$existingRegistryRoot"
    }
}

$sourceItems = @(Get-ChildItem -LiteralPath $source -Force)

$sourceInventory = @()
foreach ($item in $sourceItems) {
    if ($item.PSIsContainer) {
        $files = @(Get-ChildItem -LiteralPath $item.FullName -Recurse -File -Force)
    }
    else {
        $files = @($item)
    }

    foreach ($file in $files) {
        $sourceInventory += [pscustomobject]@{
            RelativePath = Get-PathRelativeTo $source $file.FullName
            Length = $file.Length
            Sha256 = Get-FileSha256 $file.FullName
        }
    }
}

if ($sourceItems.Count -gt 0) {
    $requiredBytes = ($sourceInventory | Measure-Object -Property Length -Sum).Sum
    $targetDrive = (Get-Item -LiteralPath $target).PSDrive
    if ($null -ne $targetDrive -and
        $targetDrive.Free -lt ($requiredBytes + 100MB)) {
        throw "目标磁盘空间不足，至少还需要 $([math]::Round(($requiredBytes + 100MB) / 1GB, 2)) GB。"
    }
}

$duplicateItems = @()
foreach ($item in $sourceItems) {
    $destination = Join-Path $target $item.Name
    if (-not (Test-Path -LiteralPath $destination)) {
        continue
    }

    if ($item.PSIsContainer -or (Test-Path -LiteralPath $destination -PathType Container)) {
        throw "目标目录已存在同名内容，无法自动合并：$destination"
    }

    if ((Get-Item -LiteralPath $destination).Length -ne $item.Length -or
        (Get-FileSha256 $destination) -ne (Get-FileSha256 $item.FullName)) {
        throw "目标目录存在内容不同的同名文件：$destination"
    }

    $duplicateItems += $item
}

$copiedItems = @()
foreach ($item in $sourceItems) {
    if ($duplicateItems.FullName -contains $item.FullName) {
        continue
    }

    $destination = Join-Path $target $item.Name
    if ($item.PSIsContainer) {
        Copy-Item -LiteralPath $item.FullName -Destination $destination -Recurse
    }
    else {
        Copy-Item -LiteralPath $item.FullName -Destination $destination
    }

    $copiedItems += $item
}

foreach ($record in $sourceInventory) {
    $destinationFile = Join-Path $target $record.RelativePath
    if (-not (Test-Path -LiteralPath $destinationFile -PathType Leaf)) {
        throw "迁移后目标文件缺失：$destinationFile"
    }

    $destinationInfo = Get-Item -LiteralPath $destinationFile
    if ($destinationInfo.Length -ne $record.Length -or
        (Get-FileSha256 $destinationFile) -ne $record.Sha256) {
        throw "迁移后文件校验失败：$destinationFile"
    }
}

foreach ($item in $copiedItems) {
    if ($item.PSIsContainer) {
        Remove-Item -LiteralPath $item.FullName -Recurse -Force
    }
    else {
        Remove-Item -LiteralPath $item.FullName -Force
    }

    if (Test-Path -LiteralPath $item.FullName) {
        throw "校验完成后源路径仍然存在：$($item.FullName)"
    }
}

foreach ($item in $duplicateItems) {
    Remove-Item -LiteralPath $item.FullName -Force
    if (Test-Path -LiteralPath $item.FullName) {
        throw "去重后源路径仍然存在：$($item.FullName)"
    }
}

if (-not $SkipRegistry) {
    New-Item -Path $RegistryKey -Force | Out-Null
    New-ItemProperty `
        -LiteralPath $RegistryKey `
        -Name "DataRoot" `
        -Value $target `
        -PropertyType String `
        -Force | Out-Null

    $persistedRegistryRoot = (Get-ItemProperty `
        -LiteralPath $RegistryKey `
        -Name "DataRoot").DataRoot
    if (-not [string]::Equals(
            (Normalize-Directory $persistedRegistryRoot),
            $target,
            [StringComparison]::OrdinalIgnoreCase)) {
        throw "注册表写入后的目标目录不一致。"
    }
}

$remaining = @(Get-ChildItem -LiteralPath $source -Force)
if ($remaining.Count -gt 0) {
    throw "源目录仍包含未迁移内容：$($remaining.FullName -join ", ")"
}

Write-Host "Source  : $source"
Write-Host "Target  : $target"
if ($SkipRegistry) {
    Write-Host "Registry: skipped"
}
else {
    Write-Host "Registry: $RegistryKey\DataRoot"
}
Write-Host "Migrated: $($copiedItems.Count + $duplicateItems.Count) top-level item(s)"
Write-Host "Verified: $($sourceInventory.Count) file(s)"
Write-Host "Source business data remaining: 0"
