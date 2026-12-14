<#
.SYNOPSIS
    Generates assets/synapsefree.ico (16-256 px, PNG-compressed) with the same design as the tray icon.
.EXAMPLE
    pwsh tools/make-icon.ps1
#>
param([string]$Output = (Join-Path $PSScriptRoot '..\assets\synapsefree.ico'))

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-IconPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([System.Drawing.Color]::Transparent)

    $green = [System.Drawing.Color]::FromArgb(68, 214, 44)
    $penWidth = [Math]::Max(1.5, $size / 12)
    $inset = $penWidth / 2 + [Math]::Max(0.5, $size / 64)  # keep the whole border stroke inside the image
    $rect = New-Object System.Drawing.RectangleF($inset, $inset, ($size - 2 * $inset), ($size - 2 * $inset))
    $d = $size / 2.5
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
    $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
    $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()

    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(24, 24, 24))), $path)
    $g.DrawPath((New-Object System.Drawing.Pen ($green, $penWidth)), $path)

    $font = New-Object System.Drawing.Font('Segoe UI', ($size * 0.52), [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $format = New-Object System.Drawing.StringFormat
    $format.Alignment = 'Center'
    $format.LineAlignment = 'Center'
    $g.DrawString('S', $font, (New-Object System.Drawing.SolidBrush $green), (New-Object System.Drawing.RectangleF(0, ($size * 0.03), $size, $size)), $format)
    $g.Dispose()

    $stream = New-Object System.IO.MemoryStream
    $bmp.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return , $stream.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = foreach ($s in $sizes) { , (New-IconPng $s) }

# ICO container: ICONDIR, one ICONDIRENTRY per image, then the PNG data.
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]$images[$i].Length); $w.Write([UInt32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write($img) }
$w.Flush()
[System.IO.File]::WriteAllBytes((Resolve-Path -LiteralPath (Split-Path $Output) | Join-Path -ChildPath (Split-Path $Output -Leaf)), $out.ToArray())
[System.IO.File]::WriteAllBytes((Join-Path (Split-Path $Output) 'synapsefree.png'), $images[-1])  # 256 px logo for the README
Write-Output "Wrote $Output ($($out.Length) bytes, sizes: $($sizes -join ', '))"
