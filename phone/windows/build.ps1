# Собирает NeoRingLink.exe компилятором, встроенным в Windows.
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$out = Join-Path (Split-Path $PSScriptRoot) 'NeoRingLink.exe'
& "$fw\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 "/out:$out" "/win32icon:$PSScriptRoot\NeoRing.ico" "/win32manifest:$PSScriptRoot\app.manifest" `
    "/r:$fw\WPF\PresentationFramework.dll" "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\WPF\WindowsBase.dll" "/r:$fw\System.Xaml.dll" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Security.dll /r:System.Web.Extensions.dll "$PSScriptRoot\NeoRingLink.cs" "$PSScriptRoot\Remote.cs" "$PSScriptRoot\Memory.cs" "$PSScriptRoot\Vds.cs" "$PSScriptRoot\Tunnel.cs" "$PSScriptRoot\Qr.cs" "$PSScriptRoot\Spaces.cs" "$PSScriptRoot\Camera.cs" "$PSScriptRoot\Rooms.cs" "$PSScriptRoot\Grok.cs" "$PSScriptRoot\Money.cs" "$PSScriptRoot\Webcam.cs"
if ($LASTEXITCODE) { throw 'Build failed' }
"OK: $out"
