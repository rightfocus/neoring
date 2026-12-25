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

# The program carries its own source, so the "Change NeoRing" window works on exactly this version.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$pack = Join-Path ([IO.Path]::GetTempPath()) ("NeoRing-src-" + [Guid]::NewGuid().ToString('N') + '.zip')
$base = ''
try { $ErrorActionPreference = 'SilentlyContinue'; $base = [string](& git -C $src merge-base HEAD origin/main 2>$null) } catch { } finally { $ErrorActionPreference = 'Stop' }
$zip = [IO.Compression.ZipFile]::Open($pack, 'Create')
Get-ChildItem $src -Recurse -File | ForEach-Object { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, $_.FullName.Substring($src.Length + 1).Replace('\', '/')) }
$note = New-Object IO.StreamWriter $zip.CreateEntry('.base').Open(); $note.Write($base); $note.Close()
$zip.Dispose()

& "$fw\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 "/out:$out" "/win32icon:$ico" "/win32manifest:$src\app.manifest" `
    "/r:$fw\WPF\PresentationFramework.dll" "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\WPF\WindowsBase.dll" "/r:$fw\System.Xaml.dll" `
    "/r:$fw\WPF\UIAutomationClient.dll" "/r:$fw\WPF\UIAutomationTypes.dll" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Security.dll /r:System.Windows.Forms.dll /r:System.Xml.dll /r:System.Xml.Linq.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "/r:$src\lib\Microsoft.Web.WebView2.Core.dll" "/resource:$src\lib\Microsoft.Web.WebView2.Core.dll,WebView2.Core" "/resource:$src\lib\WebView2Loader.dll,WebView2.Loader" "$src\NeoRing.cs" "$src\Life.cs" "$src\Neo.cs" "$src\Browser.cs" "$src\Guide.cs" "$src\Memory.cs" "$src\Server.cs" "$src\Grok.cs" "$src\Voice.cs" "$src\Chat.cs" "$src\Code.cs" "$src\Web.cs" "$src\Camera.cs" "$src\Templates.cs" "$src\Remind.cs" "$src\GrokBuild.cs" "$src\ClaudeCode.cs" "$src\Cursor.cs" "$src\Cloud.cs" "$src\Tuner.cs" "$src\Volume.cs" "$src\Areas.cs" "$src\Machines.cs" "$src\Money.cs" "$src\Do.cs" "$src\Hue.cs" "$src\Files.cs" "/resource:$pack,NeoRing.Source"
Remove-Item $pack
if ($LASTEXITCODE) { throw 'Build failed' }
Write-Output "OK: $out"
