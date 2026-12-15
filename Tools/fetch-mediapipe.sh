#!/usr/bin/env bash
# Downloads the MediaPipe Unity package that Packages/manifest.json refers to.
# Run it after a fresh clone and before opening or building the project.
set -euo pipefail
VERSION=0.16.3
SHA256=cc3e77a219e0b99618ae3be64c31a566197deedc69c1e136acf52d65d7cf2e79
FILE="com.github.homuler.mediapipe-$VERSION.tgz"
cd "$(dirname "$0")/../Packages"

check() {
  if command -v sha256sum >/dev/null; then echo "$SHA256  $FILE" | sha256sum -c -
  else echo "$SHA256  $FILE" | shasum -a 256 -c -; fi
}

if [ -f "$FILE" ] && check; then exit 0; fi
curl -fL --retry 3 -o "$FILE" "https://github.com/homuler/MediaPipeUnityPlugin/releases/download/v$VERSION/$FILE"
check
