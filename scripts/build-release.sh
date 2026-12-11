#!/usr/bin/env bash
set -euo pipefail

penny_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$penny_root"

penny_version="$(sed -n 's:.*<Version>\([^<]*\)</Version>.*:\1:p' source/Penny.csproj)"
if [[ "${GITHUB_REF_TYPE:-}" == 'tag' && "${GITHUB_REF_NAME:-}" != "v$penny_version" ]]; then
  printf '%s\n' 'The release tag must match the version in source/Penny.csproj.' >&2
  exit 1
fi

dotnet run --project source/Checks/Penny.Checks.csproj -c Release
dotnet publish source/Penny.csproj -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableSingleFileAnalyzer=false -p:PublishTrimmed=false -p:DebugType=None \
  -o artifacts/publish

mkdir -p artifacts
(
  cd artifacts/publish
  7z a -tzip ../Penny-portable-win-x64.zip Penny.exe
)

if [[ "${1:-}" == "--portable-only" ]]; then
  (cd artifacts && sha256sum Penny-portable-win-x64.zip > SHA256SUMS.txt)
  exit 0
fi

penny_iscc="${PENNY_ISCC:-}"
if [[ -z "$penny_iscc" ]]; then
  penny_iscc="$(find '/c/Program Files (x86)' '/c/Program Files' -maxdepth 3 -iname ISCC.exe -print -quit 2>/dev/null || true)"
fi
if [[ -z "$penny_iscc" ]]; then
  printf '%s\n' 'Inno Setup 6.3 or later is required for the installer. Set PENNY_ISCC to ISCC.exe, or use --portable-only.' >&2
  exit 1
fi

MSYS_NO_PATHCONV=1 "$penny_iscc" "/DAppVersion=$penny_version" \
  "/DPublishDir=$(cygpath -w "$penny_root/artifacts/publish")" \
  "$(cygpath -w "$penny_root/packaging/Penny.iss")"
(cd artifacts && sha256sum Penny-Setup.exe Penny-portable-win-x64.zip > SHA256SUMS.txt)
