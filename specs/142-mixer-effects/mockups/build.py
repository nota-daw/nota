# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
#
# Builds effects.html — the specs/142 mockup (Devices section on Mixer strips) — with
# every colour taken from the theme files, so the mockup cannot drift from the app's tokens.
# Usage: python3 build.py  →  effects.html next to this file; open with ?variant=light etc.

import json
import pathlib

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[2]
THEMES = ROOT / "src/managed/Nota.App/Theme/Themes"
VARIANTS = {"dark": "studio-dark", "light": "studio-light",
            "ember-graphite": "ember-graphite", "ember-paper": "ember-paper"}


def css_vars(theme_id):
    colors = json.loads((THEMES / f"{theme_id}.json").read_text(encoding="utf-8"))["colors"]
    out = []
    for k, v in colors.items():
        if len(v) == 9:   # #AARRGGBB → rgba
            a, r, g, b = (int(v[i:i + 2], 16) for i in (1, 3, 5, 7))
            v = f"rgba({r},{g},{b},{a / 255:.3f})"
        out.append(f"--{k}:{v};")
    return "".join(out)


themes_css = "\n".join(
    f'html[data-variant="{name}"]{{{css_vars(tid)}}}' for name, tid in VARIANTS.items())
html = (HERE / "effects.template.html").read_text(encoding="utf-8")
html = html.replace("/*THEMES*/", themes_css).replace("{{FONTS}}", (ROOT / "assets/fonts").as_uri())
(HERE / "effects.html").write_text(html, encoding="utf-8")
print(HERE / "effects.html")
