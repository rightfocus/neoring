#!/usr/bin/env bash
# Сборка NeoRing под Linux. Результат в папке out. Списки файлов берутся из build.ps1, поэтому правятся только там.
# Использование: bash .cursor/build.sh [phone|link|ring]...   Без слов собирает всё.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"; cd "$root"
tools="${NEORING_TOOLS:-$HOME/neoring-tools}"; sdk="${NEORING_SDK:-$tools/android}"; bt="$sdk/build-tools/36.0.0"; jar="$sdk/platforms/android-36/android.jar"
mkdir -p out

phone() (
    cd phone/android; b=build; rm -rf ./build; mkdir -p $b/classes $b/gen
    "$bt/aapt2" compile --dir res -o $b/res.zip
    "$bt/aapt2" link -o $b/base.apk -I "$jar" --manifest AndroidManifest.xml --java $b/gen $b/res.zip
    find src $b/gen -name '*.java' > $b/sources.txt
    javac -nowarn -encoding UTF-8 -source 17 -target 17 -Xlint:-options -classpath "$jar" -d $b/classes @$b/sources.txt
    jar cf $b/classes.jar -C $b/classes .
    "$bt/d8" --release --min-api 28 --lib "$jar" --output $b $b/classes.jar
    jar uf $b/base.apk -C $b classes.dex
    "$bt/zipalign" -f 4 $b/base.apk $b/aligned.apk
    # Настоящего ключа в облаке нет. Такой APK годится для проверки, но поверх установленной NeoRing не встанет.
    key="$tools/dev.jks"
    [ -f "$key" ] || keytool -genkeypair -keystore "$key" -storetype PKCS12 -storepass android -alias dev -keyalg RSA -keysize 2048 -validity 10000 -dname CN=NeoRing-dev 2>/dev/null
    "$bt/apksigner" sign --ks "$key" --ks-pass pass:android --out ../../out/NeoRing-dev.apk $b/aligned.apk
    rm -f ../../out/NeoRing-dev.apk.idsig
    "$bt/apksigner" verify ../../out/NeoRing-dev.apk
    echo "OK: out/NeoRing-dev.apk"
)

# Программа для Windows: папка с исходниками, имя файла.
windows() {
    local dir="$1" name="$2" net="$tools/net48/build/.NETFramework/v4.8" csc refs=(/r:mscorlib.dll) src=() res=() x
    csc="$(ls "$tools"/dotnet/sdk/*/Roslyn/bincore/csc.dll | tail -1)"
    for x in $(grep -v '^ *#' "$dir/build.ps1" | grep -oE '/r:[^" ]+\.dll'); do x="${x#/r:}"; refs+=("/r:${x##*\\}"); done
    for x in $(grep -v '^ *#' "$dir/build.ps1" | grep -oE '[A-Za-z]+\.cs"'); do src+=("$dir/${x%\"}"); done
    # Библиотеки, которые программа носит в себе: /resource:$src\lib\файл.dll,имя
    while IFS= read -r x; do [ -z "$x" ] || res+=("/resource:$dir/${x//\\//}"); done < <(grep -v '^ *#' "$dir/build.ps1" | grep -oE '/resource:\$src\\[^" ]+' | sed 's/^.resource:[$]src.//')
    [ ${#src[@]} -gt 0 ] && [ ${#refs[@]} -gt 5 ] || { echo "Не удалось прочитать $dir/build.ps1" >&2; return 1; }
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 "$tools/dotnet/dotnet" "$csc" /nologo /noconfig /nostdlib /langversion:5 /target:winexe /optimize+ /codepage:65001 "/lib:$net,$dir/lib" "${refs[@]}" "${res[@]}" \
        "/win32icon:$dir/NeoRing.ico" "/win32manifest:$dir/app.manifest" "/out:out/$name" "${src[@]}"
    echo "OK: out/$name"
}

[ $# -gt 0 ] || set -- phone link ring
for what in "$@"; do
    case "$what" in
        phone) phone ;;
        link) windows phone/windows NeoRingLink.exe ;;
        ring) windows src NeoRing.exe ;;
        *) echo "Не знаю, что такое $what: phone, link или ring" >&2; exit 1 ;;
    esac
done
