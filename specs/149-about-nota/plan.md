<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# About Nota implementation plan

`feat/about-nota` · [Spec](spec.md) · #1455

## Summary

1. Build the two version readouts and disclosures in AboutWindow using NotaWindow,
   BrandMark, Glyph, theme slots and localisation. Size vertically to the open section.
2. Draw the static header wave from fixed curves with theme-aware colours.
3. Run scripts/about_contributors.py from MSBuild to generate an embedded
   UTF-8 resource under obj. Give release packaging jobs Python 3 and full Git
   history. Omit credits when Python or Git history is unavailable.
4. Collect commit IDs per contributor from Git shortlog. Match public names
   and GitHub logins in AUTHORS, apply the aliases at the top of the script, then
   union the IDs before sorting.
   Only names reach the embedded resource.
5. Embed LICENSES/third-party.md. Read its five tables on first disclosure
   with the existing Markdig parser. Keep family names, licence choices and
   individual package details together in the register. Use a fixed header,
   scrolling rows and an attribution reference in the desktop view.

## Technical context and constitution check

.NET 10 and Avalonia on macOS, Windows and Linux. The generator uses Python's standard library.
No network call in the generator or app, new package, project format, native code,
ABI change, audio callback work or transport dependency. Verify with the
headless startup checks, Python fixtures and the build script.

## Project structure

Desktop sources in src/managed/Nota.App, English in Nota.Application/Localization,
generator and fixtures in scripts, packaging in .github/workflows/release.yml,
UI checks in tests/Nota.ModularUiTest. See [research](research.md),
[state](data-model.md), [contract](contracts/about.md) and [validation](quickstart.md).
