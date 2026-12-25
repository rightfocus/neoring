# Собирает NeoRing-play.aab для Google Play из тех же исходников. Обычный APK по-прежнему собирает build.ps1.
# Сборщик bundletool от Google берётся из кэша Android Studio, в само приложение он не попадает.
$ErrorActionPreference = 'Stop'
$sdk = "$env:LOCALAPPDATA\Android\Sdk"; $bt = "$sdk\build-tools\36.0.0"; $jar = "$sdk\platforms\android-36\android.jar"
$env:JAVA_HOME = 'C:\Program Files\Android\Android Studio\jbr'; $java = "$env:JAVA_HOME\bin"; $env:PATH = "$java;$env:PATH"
$root = Split-Path $PSScriptRoot; $aab = "$root\NeoRing-play.aab"; $key = "$root\play-key\upload.jks"; $pass = "$root\play-key\password.txt"
if (-not (Test-Path $key)) { throw "Нет ключа загрузки: $key" }
function Assert-Ok($what) { if ($LASTEXITCODE) { throw "Build failed: $what" } }
$cache = "$env:USERPROFILE\.gradle\caches\modules-2\files-2.1"
$jars = foreach ($m in 'com.android.tools.build\bundletool', 'com.google.guava\guava', 'com.google.guava\failureaccess', 'com.google.protobuf\protobuf-java', 'com.google.protobuf\protobuf-java-util', 'com.google.dagger\dagger', 'javax.inject\javax.inject', 'jakarta.inject\jakarta.inject-api',
        'com.android.tools.build\aapt2-proto', 'com.google.auto.value\auto-value-annotations', 'com.google.errorprone\error_prone_annotations', 'org.bitbucket.b_c\jose4j', 'org.slf4j\slf4j-api', 'com.google.code.gson\gson') {
    Get-ChildItem "$cache\$m" -Recurse -Filter *.jar -ErrorAction SilentlyContinue | Where-Object Name -notmatch 'sources|android\.jar' | Sort-Object { [version](($_.Name -replace '^.*?-(\d+(\.\d+)+).*$', '$1') -replace '[^\d.]', '') } -ErrorAction SilentlyContinue | Select-Object -Last 1 | ForEach-Object FullName
}
Push-Location $PSScriptRoot
try {
    if (Test-Path build-play) { Remove-Item build-play -Recurse -Force }
    New-Item -ItemType Directory build-play\classes, build-play\gen, build-play\base\manifest, build-play\base\dex | Out-Null
    # Google не пропустит доступ ко всем фото и показ поверх окон ради вопроса о скриншоте. Без этих строк приложение само прячет раздел «Скриншоты». Доступ к уведомлениям для записи оплат тоже убираем.
    [xml]$m = Get-Content AndroidManifest.xml -Raw -Encoding UTF8; $ns = 'http://schemas.android.com/apk/res/android'
    $drop = 'READ_MEDIA_IMAGES', 'READ_EXTERNAL_STORAGE', 'SYSTEM_ALERT_WINDOW', 'REQUEST_IGNORE_BATTERY_OPTIMIZATIONS' | ForEach-Object { "android.permission.$_" }
    $gone = @($m.manifest.'uses-permission' | Where-Object { $drop -contains $_.GetAttribute('name', $ns) }) + @($m.manifest.application.'activity-alias' | Where-Object { $_.GetAttribute('name', $ns) -eq '.Pair' }) + @($m.manifest.application.service | Where-Object { $_.GetAttribute('name', $ns) -eq '.PayWatch' }) + @($m.manifest.queries)
    if ($gone.Count -ne 7) { throw "Манифест изменился: ожидалось 7 строк, найдено $($gone.Count)" }
    $gone | ForEach-Object { [void]$_.ParentNode.RemoveChild($_) }
    $m.Save("$PSScriptRoot\build-play\AndroidManifest.xml")
    & "$bt\aapt2.exe" compile --dir res -o build-play\res.zip; Assert-Ok 'aapt2 compile'
    & "$bt\aapt2.exe" link --proto-format --auto-add-overlay -o build-play\base.zip -I $jar --manifest build-play\AndroidManifest.xml --java build-play\gen build-play\res.zip; Assert-Ok 'aapt2 link'
    $src = Get-ChildItem src, build-play\gen -Recurse -Filter *.java | ForEach-Object { $_.FullName }
    & "$java\javac.exe" -nowarn -encoding UTF-8 -source 17 -target 17 -Xlint:-options -classpath $jar -d build-play\classes $src; Assert-Ok 'javac'
    & "$java\jar.exe" cf build-play\classes.jar -C build-play\classes .; Assert-Ok 'jar'
    & "$bt\d8.bat" --release --min-api 28 --lib $jar --output build-play\base\dex build-play\classes.jar; Assert-Ok 'd8'
    Push-Location build-play\base; & "$java\jar.exe" xf ..\base.zip; $e = $LASTEXITCODE; Pop-Location; if ($e) { throw 'Build failed: unpack' }
    Move-Item build-play\base\AndroidManifest.xml build-play\base\manifest\
    & "$java\jar.exe" cfM build-play\module.zip -C build-play\base .; Assert-Ok 'module'
    # Имя модуля берётся из имени файла.
    Move-Item build-play\module.zip build-play\base.zip -Force
    $cp = $jars -join ';'
    & "$java\java.exe" -cp $cp com.android.tools.build.bundletool.BundleToolMain build-bundle --modules=build-play\base.zip --output=build-play\out.aab; Assert-Ok 'bundletool'
    & "$java\jarsigner.exe" -keystore $key -storepass:file $pass -sigalg SHA256withRSA -digestalg SHA-256 -signedjar $aab build-play\out.aab upload | Out-Null; Assert-Ok 'jarsigner'
    & "$java\java.exe" -cp $cp com.android.tools.build.bundletool.BundleToolMain validate --bundle=$aab | Out-Null; Assert-Ok 'validate'
    # Такой же APK, какой соберёт Google, для проверки на эмуляторе.
    & "$java\java.exe" -cp $cp com.android.tools.build.bundletool.BundleToolMain build-apks --mode=universal --bundle=$aab --output=build-play\test.apks --aapt2="$bt\aapt2.exe" --ks="$env:USERPROFILE\.android\debug.keystore" --ks-pass=pass:android --ks-key-alias=androiddebugkey --key-pass=pass:android; Assert-Ok 'build-apks'
    Push-Location build-play; & "$java\jar.exe" xf test.apks universal.apk; Pop-Location
    "OK: $aab"
} finally { Pop-Location }
