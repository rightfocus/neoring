# Builds NeoRing.exe with the C# compiler that ships with Windows.
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$out = Join-Path (Split-Path $src) 'NeoRing.exe'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$ico = Join-Path $src 'NeoRing.ico'

if (-not (Test-Path $ico)) {
    Add-Type -AssemblyName System.Drawing
    $bmp = New-Object Drawing.Bitmap 256, 256
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $dark = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 9, 13, 24))
    $g.FillEllipse($dark, 4, 4, 248, 248)
    for ($i = 0; $i -lt 8; $i++) {
        $c = if ($i -eq 0) { [Drawing.Color]::FromArgb(255, 61, 168) } else { [Drawing.Color]::FromArgb(34, 230, 255) }
        $p = New-Object Drawing.Pen $c, 40
        $g.DrawArc($p, 34, 34, 188, 188, (-108 + $i * 45), 35)
    }
    $g.FillEllipse([Drawing.Brushes]::White, 108, 108, 40, 40)
    $g.Dispose()
    $ms = New-Object IO.MemoryStream
    $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    $png = $ms.ToArray()
    $w = New-Object IO.BinaryWriter ([IO.File]::Create($ico))
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]1)
    $w.Write([byte[]](0, 0, 0, 0)); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$png.Length); $w.Write([uint32]22); $w.Write($png)
    $w.Close()
}

& "$fw\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 "/out:$out" "/win32icon:$ico" "/win32manifest:$src\app.manifest" `
    "/r:$fw\WPF\PresentationFramework.dll" "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\WPF\WindowsBase.dll" "/r:$fw\System.Xaml.dll" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll "$src\NeoRing.cs" "$src\Life.cs" "$src\Neo.cs" "$src\Browser.cs"
if ($LASTEXITCODE) { throw 'Build failed' }
Write-Output "OK: $out"
