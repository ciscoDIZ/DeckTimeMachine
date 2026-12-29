#!/usr/bin/env bash
# Builds the self-contained executables of a release into dist/.
#
#   scripts/package.sh 1.0.0              every platform
#   scripts/package.sh 1.0.0 win-x64      only the ones named
set -euo pipefail

if [[ $# -lt 1 ]]; then
    echo "Usage: scripts/package.sh <version> [<runtime>...]" >&2
    exit 1
fi

version=$1
shift
runtimes=("$@")
if [[ ${#runtimes[@]} -eq 0 ]]; then
    runtimes=(linux-x64 win-x64 osx-arm64)
fi

cd "$(dirname "$0")/.."
mkdir -p dist
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

for runtime in "${runtimes[@]}"; do
    name="dtm-$version-$runtime"
    echo "Building $name"
    # The artifacts path keeps these builds out of the obj folders the IDE uses.
    dotnet publish src/MagicDiff.Cli \
        --configuration Release \
        --runtime "$runtime" \
        --self-contained \
        --artifacts-path "$work/artifacts" \
        --output "$work/$name" \
        --verbosity quiet \
        -p:Version="$version" \
        -p:PublishSingleFile=true \
        -p:IncludeNativeLibrariesForSelfExtract=true \
        -p:DebugType=none
    cp LICENSE README.md "$work/$name/"

    if [[ $runtime == win-* ]]; then
        rm -f "dist/$name.zip"
        (cd "$work" && zip -qr "$OLDPWD/dist/$name.zip" "$name")
    else
        tar -czf "dist/$name.tar.gz" -C "$work" "$name"
    fi
done

ls -lh dist
