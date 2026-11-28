$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assetDirectory = Join-Path $PSScriptRoot '..\Assets'
[System.IO.Directory]::CreateDirectory($assetDirectory) | Out-Null
$pngs = @()
foreach ($size in @(16, 32, 48, 256)) {
    $bitmap = [System.Drawing.Bitmap]::new($size, $size)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.ScaleTransform($size / 64.0, $size / 64.0)
    $background = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(40, 94, 214))
    $white = [System.Drawing.Pen]::new([System.Drawing.Color]::White, 3.5)
    $white.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $pale = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(154, 192, 255), 3)
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc(2, 2, 20, 20, 180, 90); $path.AddArc(42, 2, 20, 20, 270, 90)
    $path.AddArc(42, 42, 20, 20, 0, 90); $path.AddArc(2, 42, 20, 20, 90, 90); $path.CloseFigure()
    $graphics.FillPath($background, $path)
    $graphics.DrawLine($pale, 15, 23, 15, 49); $graphics.DrawLine($pale, 15, 49, 39, 49)
    $graphics.DrawRectangle($white, 23, 15, 25, 27)
    $graphics.DrawLine($white, 29, 24, 41, 24); $graphics.DrawLine($white, 29, 32, 38, 32)
    $memory = [System.IO.MemoryStream]::new()
    $bitmap.Save($memory, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += ,@($size, $memory.ToArray())
    $memory.Dispose(); $path.Dispose(); $pale.Dispose(); $white.Dispose(); $background.Dispose(); $graphics.Dispose(); $bitmap.Dispose()
}
$file = [System.IO.File]::Create((Join-Path $assetDirectory 'RYClipboard.ico'))
$writer = [System.IO.BinaryWriter]::new($file)
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$pngs.Count)
$offset = 6 + 16 * $pngs.Count
foreach ($entry in $pngs) {
    $dimension = if ($entry[0] -eq 256) { 0 } else { $entry[0] }
    $writer.Write([byte]$dimension); $writer.Write([byte]$dimension); $writer.Write([uint16]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32); $writer.Write([uint32]$entry[1].Length); $writer.Write([uint32]$offset)
    $offset += $entry[1].Length
}
foreach ($entry in $pngs) { $writer.Write([byte[]]$entry[1]) }
$writer.Dispose(); $file.Dispose()
