#!/usr/bin/env bash
# Готовит Ubuntu к сборке NeoRing: Java, Android SDK 36, .NET SDK и описания .NET Framework 4.8.
# Можно запускать повторно: готовое не скачивается заново. Лицензию Android SDK скрипт принимает от имени владельца среды.
set -euo pipefail
tools="${NEORING_TOOLS:-$HOME/neoring-tools}"; sdk="$tools/android"; mkdir -p "$sdk"
as_root() { if [ "$(id -u)" = 0 ]; then "$@"; else sudo "$@"; fi; }

if ! command -v javac >/dev/null || ! command -v unzip >/dev/null || ! command -v curl >/dev/null; then
    as_root apt-get update -q
    as_root env DEBIAN_FRONTEND=noninteractive apt-get install -y -q openjdk-17-jdk-headless unzip curl ca-certificates
fi

if [ ! -x "$sdk/build-tools/36.0.0/aapt2" ] || [ ! -f "$sdk/platforms/android-36/android.jar" ]; then
    tmp="$(mktemp -d)"
    curl -fsSL --retry 3 -o "$tmp/cli.zip" https://dl.google.com/android/repository/commandlinetools-linux-17093898_latest.zip
    echo "004febf4fc1c08a429c3a8bb9811ce5b48c69652  $tmp/cli.zip" | sha1sum -c -
    unzip -q "$tmp/cli.zip" -d "$tmp"
    (set +o pipefail; yes | "$tmp/cmdline-tools/bin/sdkmanager" --sdk_root="$sdk" --licenses >/dev/null)
    "$tmp/cmdline-tools/bin/sdkmanager" --sdk_root="$sdk" "platforms;android-36" "build-tools;36.0.0" >/dev/null
fi

if [ ! -x "$tools/dotnet/dotnet" ]; then
    curl -fsSL --retry 3 -o "$tools/dotnet-install.sh" https://dot.net/v1/dotnet-install.sh
    bash "$tools/dotnet-install.sh" --channel 8.0 --install-dir "$tools/dotnet" --no-path
fi

# Только описания библиотек Windows от Microsoft: нужны компилятору, в программу не попадают.
if [ ! -f "$tools/net48/build/.NETFramework/v4.8/mscorlib.dll" ]; then
    curl -fsSL --retry 3 -o "$tools/net48.zip" https://api.nuget.org/v3-flatcontainer/microsoft.netframework.referenceassemblies.net48/1.0.3/microsoft.netframework.referenceassemblies.net48.1.0.3.nupkg
    unzip -q -o "$tools/net48.zip" -d "$tools/net48"
fi
echo "Готово: bash .cursor/build.sh"
