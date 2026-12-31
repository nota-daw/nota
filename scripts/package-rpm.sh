#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
#
# Package Nota for Fedora, RHEL and openSUSE as an RPM. It packs the AppDir that
# scripts/package-linux.sh leaves in dist/, so the RPM and the AppImage carry the same
# binaries: run that script first. scripts/nota.spec describes the package.
#
# Needs rpmbuild (dnf install rpm-build, or apt install rpm).
#
# Usage: scripts/package-rpm.sh [x64|arm64]   (default: host arch)
# Output: dist/Nota-<version>-<arch>.rpm

set -euo pipefail
cd "$(dirname "$0")/.."

case "${1:-$(uname -m)}" in
  x64|x86_64)          RPM_ARCH="x86_64"  ;;
  arm64|aarch64)       RPM_ARCH="aarch64" ;;
  *) echo "Unknown arch '${1:-$(uname -m)}' (expected x64 or arm64)" >&2; exit 1 ;;
esac
if [ "${RPM_ARCH}" != "$(uname -m)" ]; then
  echo "error: the AppDir holds binaries for the build host ($(uname -m)), not ${RPM_ARCH}" >&2
  exit 1
fi

VERSION="$(tr -d '[:space:]' < VERSION)"
APPDIR="$(pwd)/dist/Nota.AppDir"
OUT="dist/Nota-${VERSION}-${RPM_ARCH}.rpm"

if [ ! -x "${APPDIR}/usr/bin/Nota.App" ]; then
  echo "error: ${APPDIR} is missing — run scripts/package-linux.sh first" >&2
  exit 1
fi
command -v rpmbuild >/dev/null || {
  echo "error: rpmbuild not found (dnf install rpm-build, or apt install rpm)" >&2
  exit 1
}

echo "==> Building RPM (${RPM_ARCH})…"
# rpmbuild can't work in a folder with a space in its path, and the checkout may have one.
TOP="$(mktemp -d)"
trap 'rm -rf "${TOP:?}"' EXIT
rpmbuild -bb --quiet --target "${RPM_ARCH}" \
  --define "_topdir ${TOP}" \
  --define "_libdir /usr/lib64" \
  --define "nota_version ${VERSION}" \
  --define "nota_root $(pwd)" \
  --define "nota_appdir ${APPDIR}" \
  scripts/nota.spec
mv -f "${TOP}/RPMS/${RPM_ARCH}/nota-daw-${VERSION}-1.${RPM_ARCH}.rpm" "${OUT}"

echo "==> Done: ${OUT}"
