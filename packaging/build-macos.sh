#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ARCH="${1:-osx-arm64}" # Pass osx-arm64 (Apple Silicon) or osx-x64 (Intel Mac)
DIST_DIR="$ROOT_DIR/dist/$ARCH"
APP_BUNDLE="$DIST_DIR/OpenCraft Studio.app"
CONTENTS="$APP_BUNDLE/Contents"
MACOS_BIN="$CONTENTS/MacOS"
RESOURCES="$CONTENTS/Resources"

echo "Building OpenCraft Studio for macOS ($ARCH)..."
rm -rf "$APP_BUNDLE"
mkdir -p "$MACOS_BIN" "$RESOURCES"

dotnet publish "$ROOT_DIR/src/OpenCraft.Desktop/OpenCraft.Desktop.csproj" \
    -c Release -r "$ARCH" --self-contained true \
    -o "$MACOS_BIN"

dotnet publish "$ROOT_DIR/src/OpenCraft.Cli/OpenCraft.Cli.csproj" \
    -c Release -r "$ARCH" --self-contained true \
    -p:PublishSingleFile=true \
    -o "$DIST_DIR/cli"

cp "$ROOT_DIR/packaging/macos/Info.plist" "$CONTENTS/Info.plist"
cp "$DIST_DIR/cli/opencraft-cli" "$MACOS_BIN/opencraft-cli"
chmod +x "$MACOS_BIN/OpenCraftStudio" "$MACOS_BIN/opencraft-cli"

echo "macOS app bundle created at: $APP_BUNDLE"
echo "CLI/MCP binary available at: $DIST_DIR/cli/opencraft-cli"
