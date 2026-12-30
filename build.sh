#!/usr/bin/env bash
# Builds Package Beaver and its three sample mods into <out>. Usage: build.sh <game Managed folder> <out, on a local disk>
set -euo pipefail
cd "$(dirname "$0")"
out=$2
build() { # <project> <name> <more properties>
  dotnet build "$1" -c Release -v q -nologo -o "$out/build/$2" "-p:TimberbornManagedDirectory=$game" "-p:BaseIntermediateOutputPath=$out/obj/$2/" "-p:MSBuildProjectExtensionsPath=$out/obj/$2/" "${@:3}"
}
game=$1
mkdir -p "$out"/{BeaverKit,BeaverKitSample,BeaverKitSampleCode,BeaverKitSampleModels}
build BeaverKit.csproj kit
build stubs/ModSettings.Core.csproj stub
build stubs/ModSettings.CoreUI.csproj stub "-p:ModSettingsDirectory=$out/build/stub"
build optional/BeaverKit.ModSettings.csproj settings "-p:ModSettingsDirectory=$out/build/stub" "-p:BeaverKitAssembly=$out/build/kit/BeaverKit.dll"
build example/code/BeaverKitSampleCode.csproj sample "-p:BeaverKitAssembly=$out/build/kit/BeaverKit.dll"
cp -r mod/. "$out/BeaverKit/"
cp "$out/build/kit/BeaverKit.dll" "$out/BeaverKit/"
# .bin, so the game never reads it by itself: without Mod Settings its missing parts would stop the game.
cp "$out/build/settings/BeaverKit.ModSettings.dll" "$out/BeaverKit/BeaverKit.ModSettings.bin"
cp -r example/files/. "$out/BeaverKitSample/"
cp -r example/code/mod/. "$out/BeaverKitSampleCode/"
cp "$out/build/sample/BeaverKitSampleCode.dll" "$out/BeaverKitSampleCode/"
cp -r example/models/. "$out/BeaverKitSampleModels/"
mkdir -p "$out/BeaverKit/docs"
cp -r docs/pictures docs/FIRST-MOD.md docs/WORKSHOP.md docs/MODDERS.md docs/ANIMATIONS.md docs/POSES.md docs/MODELS.md docs/BOTS.md "$out/BeaverKit/docs/"
