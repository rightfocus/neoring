# Собирает NeoRing.apk инструментами Android SDK, без Gradle и без загрузок из интернета.
$ErrorActionPreference = 'Stop'
$sdk = "$env:LOCALAPPDATA\Android\Sdk"; $bt = "$sdk\build-tools\36.0.0"; $jar = "$sdk\platforms\android-36\android.jar"
$env:JAVA_HOME = 'C:\Program Files\Android\Android Studio\jbr'; $java = "$env:JAVA_HOME\bin"
$env:PATH = "$java;$env:PATH"
$apk = Join-Path (Split-Path $PSScriptRoot) 'NeoRing.apk'
function Assert-Ok($what) { if ($LASTEXITCODE) { throw "Build failed: $what" } }
Push-Location $PSScriptRoot
try {
    if (Test-Path build) { Remove-Item build -Recurse -Force }
    New-Item -ItemType Directory build\classes, build\gen | Out-Null
    & "$bt\aapt2.exe" compile --dir res -o build\res.zip; Assert-Ok 'aapt2 compile'
    & "$bt\aapt2.exe" link -o build\base.apk -I $jar --manifest AndroidManifest.xml --java build\gen build\res.zip; Assert-Ok 'aapt2 link'
    $src = Get-ChildItem src, build\gen -Recurse -Filter *.java | ForEach-Object { $_.FullName }
    & "$java\javac.exe" -nowarn -encoding UTF-8 -source 17 -target 17 -Xlint:-options -classpath $jar -d build\classes $src; Assert-Ok 'javac'
    & "$java\jar.exe" cf build\classes.jar -C build\classes .; Assert-Ok 'jar'
    & "$bt\d8.bat" --release --min-api 28 --lib $jar --output build build\classes.jar; Assert-Ok 'd8'
    & "$java\jar.exe" uf build\base.apk -C build classes.dex; Assert-Ok 'dex'
    & "$bt\zipalign.exe" -f 4 build\base.apk build\aligned.apk; Assert-Ok 'zipalign'
    # Ключ отладки Android Studio: обновления ставятся поверх, пока APK собран тем же ключом.
    & "$bt\apksigner.bat" sign --ks "$env:USERPROFILE\.android\debug.keystore" --ks-pass pass:android --out $apk build\aligned.apk; Assert-Ok 'apksigner'
    Remove-Item "$apk.idsig" -ErrorAction SilentlyContinue
    "OK: $apk"
} finally { Pop-Location }
