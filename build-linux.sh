#!/usr/bin/env bash
# One file with .NET inside: publish/linux-x64/CopyBara
set -euo pipefail
cd "$(dirname "$0")"
dotnet publish src/CopyBara -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish/linux-x64 --nologo -v quiet
