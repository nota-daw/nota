<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Waveform verification

2026-12-19 · macOS arm64

The original headless left trim moved the large pulses with the mouse. Matching captures after the fix show the same pulses at their timeline positions at rest, during drag and after release.

- Passed 21 checks with Nota.ModularUiTest --arrangement-trim-waveform.
- Passed Arrangement clip copy, MIDI stretch and loop checks.
- Nota.ArchitectureTests --check reported 0 above candidate limits.

Windows and Linux rendering were not exercised locally.
