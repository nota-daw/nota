#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
#
# Common entry point for local macOS and Linux builds.

set -euo pipefail

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
host_os="$(uname -s)"

case "$host_os" in
  Darwin) exec "$script_dir/build.macos.sh" "$@" ;;
  Linux) exec "$script_dir/build-linux.sh" "$@" ;;
  *)
    printf 'error: scripts/build.sh supports macOS and Linux (detected %s).\n' "$host_os" >&2
    exit 1
    ;;
esac
