param(
    [string]$OutputPath = (Join-Path $PSScriptRoot "..\src\YiDaZi\Assets\app.ico")
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$outputPath = [IO.Path]::GetFullPath($OutputPath)
$previewPath = [IO.Path]::ChangeExtension($outputPath, ".png")
New-Item -ItemType Directory -Path (Split-Path -Parent $outputPath) -Force | Out-Null

$bitmap = New-Object System.Drawing.Bitmap 256, 256, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
try {
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $graphics.Clear([System.Drawing.Color]::Transparent)

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(12, 12, 72, 72, 180, 90)
    $path.AddArc(172, 12, 72, 72, 270, 90)
    $path.AddArc(172, 172, 72, 72, 0, 90)
    $path.AddArc(12, 172, 72, 72, 90, 90)
    $path.CloseFigure()

    $gradient = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.Point 16, 16),
        (New-Object System.Drawing.Point 240, 240),
        ([System.Drawing.Color]::FromArgb(255, 43, 108, 255)),
        ([System.Drawing.Color]::FromArgb(255, 22, 66, 180)))
    $graphics.FillPath($gradient, $path)

    $font = New-Object System.Drawing.Font "Microsoft YaHei UI", 118, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
    $format = New-Object System.Drawing.StringFormat
    $format.Alignment = [System.Drawing.StringAlignment]::Center
    $format.LineAlignment = [System.Drawing.StringAlignment]::Center
    $textBounds = New-Object System.Drawing.RectangleF 0, -3, 256, 256
    $graphics.DrawString("译", $font, [System.Drawing.Brushes]::White, $textBounds, $format)
} finally {
    $format.Dispose()
    $font.Dispose()
    $gradient.Dispose()
    $path.Dispose()
    $graphics.Dispose()
}

try {
    $bitmap.Save($previewPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngStream = New-Object System.IO.MemoryStream
    $bitmap.Save($pngStream, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBytes = $pngStream.ToArray()
    $pngStream.Dispose()

    $fileStream = [IO.File]::Create($outputPath)
    $writer = New-Object System.IO.BinaryWriter($fileStream)
    try {
        $writer.Write([UInt16]0)
        $writer.Write([UInt16]1)
        $writer.Write([UInt16]1)
        $writer.Write([Byte]0)
        $writer.Write([Byte]0)
        $writer.Write([Byte]0)
        $writer.Write([Byte]0)
        $writer.Write([UInt16]1)
        $writer.Write([UInt16]32)
        $writer.Write([UInt32]$pngBytes.Length)
        $writer.Write([UInt32]22)
        $writer.Write($pngBytes)
    } finally {
        $writer.Dispose()
        $fileStream.Dispose()
    }
} finally {
    $bitmap.Dispose()
}

Write-Host "Icon generated: $outputPath"
