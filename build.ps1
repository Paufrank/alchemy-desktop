$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$dll = Join-Path $root 'extracted\aimp_alchemy\x64\aimp_alchemy.dll'
$manifest = Join-Path $root 'AlchemyWallpaper.manifest'
$ico = Join-Path $root 'AlchemyWallpaper.ico'
$srcDir = Join-Path $root 'src'
$out = Join-Path $root 'AlchemyWallpaper.exe'

if (!(Test-Path $dll)) {
    throw "Missing $dll"
}
if (!(Test-Path $manifest)) {
    throw "Missing $manifest"
}

# Generate crisp multi-resolution (16, 32, 48, 256 px) nostalgic WMP-Alchemy glossy orb .ico
Add-Type -AssemblyName System.Drawing
function New-AlchemyOrbPngBytes([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)

        $pad = [float]([Math]::Max(1.0, $size * 0.04))
        $d = [float]($size - $pad * 2.0)
        $rect = New-Object System.Drawing.RectangleF($pad, $pad, $d, $d)

        # Deep sapphire-obsidian liquid glass sphere
        $spherePath = New-Object System.Drawing.Drawing2D.GraphicsPath
        $spherePath.AddEllipse($rect)
        $sphereBrush = New-Object System.Drawing.Drawing2D.PathGradientBrush($spherePath)
        $sphereBrush.CenterPoint = New-Object System.Drawing.PointF(([float]($size * 0.44)), ([float]($size * 0.36)))
        $sphereBrush.CenterColor = [System.Drawing.Color]::FromArgb(255, 28, 92, 178)
        $sphereBrush.SurroundColors = @([System.Drawing.Color]::FromArgb(255, 6, 12, 28))
        $g.FillEllipse($sphereBrush, $rect)
        $sphereBrush.Dispose()

        # Subtle lower cyan-aqua bounce glow (classic Frutiger Aero orb rim)
        $bouncePath = New-Object System.Drawing.Drawing2D.GraphicsPath
        $bounceRect = New-Object System.Drawing.RectangleF(([float]($pad + $d * 0.14)), ([float]($pad + $d * 0.48)), ([float]($d * 0.72)), ([float]($d * 0.46)))
        $bouncePath.AddEllipse($bounceRect)
        $bounceBrush = New-Object System.Drawing.Drawing2D.PathGradientBrush($bouncePath)
        $bounceBrush.CenterColor = [System.Drawing.Color]::FromArgb(145, 56, 214, 255)
        $bounceBrush.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 20, 120, 220))
        $g.FillEllipse($bounceBrush, $bounceRect)
        $bounceBrush.Dispose()
        $bouncePath.Dispose()

        # Intersecting luminous Alchemy cyan & gold orbital trails
        $g.SetClip($spherePath)
        $strokeW = [float]([Math]::Max(1.3, $size * 0.068))
        $cyanPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(240, 82, 228, 255), $strokeW)
        $goldPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(235, 255, 186, 86), ([float]($strokeW * 0.90)))
        $state = $g.Save()
        $g.TranslateTransform(([float]($size * 0.5)), ([float]($size * 0.52)))
        $g.RotateTransform(-26.0)
        $g.DrawEllipse($cyanPen, ([float](-$d * 0.36)), ([float](-$d * 0.17)), ([float]($d * 0.72)), ([float]($d * 0.34)))
        $g.RotateTransform(56.0)
        $g.DrawEllipse($goldPen, ([float](-$d * 0.35)), ([float](-$d * 0.16)), ([float]($d * 0.70)), ([float]($d * 0.32)))
        $g.Restore($state)
        $cyanPen.Dispose()
        $goldPen.Dispose()

        # Radiant warm-white Alchemy core
        $coreR = [float]([Math]::Max(1.5, $d * 0.16))
        $coreRect = New-Object System.Drawing.RectangleF(([float]($size * 0.5 - $coreR)), ([float]($size * 0.52 - $coreR)), ([float]($coreR * 2.0)), ([float]($coreR * 2.0)))
        $corePath = New-Object System.Drawing.Drawing2D.GraphicsPath
        $corePath.AddEllipse($coreRect)
        $coreBrush = New-Object System.Drawing.Drawing2D.PathGradientBrush($corePath)
        $coreBrush.CenterColor = [System.Drawing.Color]::FromArgb(255, 255, 252, 232)
        $coreBrush.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 110, 220, 255))
        $g.FillEllipse($coreBrush, $coreRect)
        $coreBrush.Dispose()
        $corePath.Dispose()

        # Top Aero glass specular dome reflection
        $specRect = New-Object System.Drawing.RectangleF(([float]($pad + $d * 0.13)), ([float]($pad + $d * 0.05)), ([float]($d * 0.74)), ([float]($d * 0.42)))
        $specBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            $specRect,
            [System.Drawing.Color]::FromArgb(195, 235, 248, 255),
            [System.Drawing.Color]::FromArgb(8, 120, 200, 255),
            [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
        $g.FillEllipse($specBrush, $specRect)
        $specBrush.Dispose()
        $g.ResetClip()

        # Crisp metallic-cyan glass rim
        $rimW = [float]([Math]::Max(1.0, $size * 0.035))
        $rimPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(215, 132, 224, 255), $rimW)
        $g.DrawEllipse($rimPen, $rect)
        $rimPen.Dispose()
        $spherePath.Dispose()

        $ms = New-Object System.IO.MemoryStream
        try {
            $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
            return $ms.ToArray()
        }
        finally {
            $ms.Dispose()
        }
    }
    finally {
        $g.Dispose()
        $bmp.Dispose()
    }
}

$iconSizes = @(16, 32, 48, 256)
$pngList = New-Object 'System.Collections.Generic.List[byte[]]'
foreach ($sz in $iconSizes) {
    $pngList.Add((New-AlchemyOrbPngBytes $sz))
}

$fs = [System.IO.File]::Open($ico, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
$bw = New-Object System.IO.BinaryWriter($fs)
try {
    $bw.Write([uint16]0)                    # Reserved
    $bw.Write([uint16]1)                    # Type: ICO
    $bw.Write([uint16]$iconSizes.Count)     # Image count
    $offset = [uint32](6 + 16 * $iconSizes.Count)
    for ($i = 0; $i -lt $iconSizes.Count; $i++) {
        $sz = $iconSizes[$i]
        $bytes = $pngList[$i]
        $dim = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
        $bw.Write($dim)                     # Width
        $bw.Write($dim)                     # Height
        $bw.Write([byte]0)                  # Color count
        $bw.Write([byte]0)                  # Reserved
        $bw.Write([uint16]1)                # Planes
        $bw.Write([uint16]32)               # BitCount
        $bw.Write([uint32]$bytes.Length)    # BytesInRes
        $bw.Write($offset)                  # ImageOffset
        $offset += [uint32]$bytes.Length
    }
    for ($i = 0; $i -lt $pngList.Count; $i++) {
        $bw.Write($pngList[$i])
    }
}
finally {
    $bw.Dispose()
    $fs.Dispose()
}

$sources = Get-ChildItem -Path $srcDir -Filter '*.cs' -Recurse | Sort-Object FullName | ForEach-Object { $_.FullName }
if (-not $sources -or $sources.Count -eq 0) {
    throw "No C# source files found under $srcDir"
}

& $csc `
    /nologo `
    /target:winexe `
    /platform:x64 `
    /optimize+ `
    /warn:4 `
    /codepage:65001 `
    "/win32manifest:$manifest" `
    "/win32icon:$ico" `
    "/out:$out" `
    "/resource:$dll,aimp_alchemy.dll" `
    /r:System.dll `
    /r:System.Drawing.dll `
    /r:System.Windows.Forms.dll `
    $sources

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Get-Item $ico, $out | Select-Object FullName, Length, LastWriteTime
