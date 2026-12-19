# Resizes the Super Mac art for Super PC and builds the multi-size app icon.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-assets.ps1 -Source <folder with original PNGs>
param([Parameter(Mandatory)][string]$Source, [int]$Size = 512)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$dest = Join-Path $PSScriptRoot '..\src\Assets'
New-Item -ItemType Directory -Force $dest | Out-Null

function Resize([string]$in, [string]$out, [int]$px) {
    $img = [System.Drawing.Image]::FromFile($in)
    try {
        $bmp = New-Object System.Drawing.Bitmap $px, $px
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.InterpolationMode = 'HighQualityBicubic'; $g.SmoothingMode = 'HighQuality'; $g.PixelOffsetMode = 'HighQuality'; $g.CompositingQuality = 'HighQuality'
        $g.DrawImage($img, 0, 0, $px, $px)
        $g.Dispose(); $bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    } finally { $img.Dispose() }
}

Get-ChildItem $Source -Filter *.png | ForEach-Object { Resize $_.FullName (Join-Path $dest $_.Name) $Size }

# .ico with PNG-compressed entries (Vista+ format)
$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = foreach ($s in $sizes) { $t = [IO.Path]::GetTempFileName(); Resize (Join-Path $Source 'logo_a.png') $t $s; ,[IO.File]::ReadAllBytes($t); Remove-Item $t }
$ms = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $ms
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $b = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([byte]$b); $bw.Write([byte]$b); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32); $bw.Write([UInt32]$pngs[$i].Length); $bw.Write([UInt32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
[IO.File]::WriteAllBytes((Join-Path $dest 'app.ico'), $ms.ToArray())
Write-Host "Assets written to $dest"
