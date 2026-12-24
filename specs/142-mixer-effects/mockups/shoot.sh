#!/bin/sh
# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
# Renders every scene of ../mockup.html in Studio Dark and Studio Light (headless Chrome).
cd "$(dirname "$0")" && python3 build.py >/dev/null || exit 1
C="/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"
for v in dark light; do
  for s in regular scroll hidden compact; do
    "$C" --headless=new --disable-gpu --hide-scrollbars --allow-file-access-from-files \
      --force-device-scale-factor=2 --window-size=1700,${H:-720} \
      --screenshot="$PWD/$s-$v.png" "file://$PWD/../mockup.html?variant=$v&scene=$s" >/dev/null 2>&1
  done
done
