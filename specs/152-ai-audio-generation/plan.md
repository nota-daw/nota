# Implementation Plan: Generate audio

**Branch**: `feat/ai-audio-generation` | **Date**: 2026-12-27 | **Spec**: [spec.md](spec.md)

**Input**: [`spec.md`](spec.md), the agreed [`mockup.html`](mockup.html) and the model trial in [`trial/`](trial/README.md).

## Summary

A panel on the right of the main window turns a description into loops, melodies and vocals.
The music is made by a separate program (`am-server` or `ace-server`) that Nota downloads,
checks and starts on this computer for the length of one generation. Nota then does what the
trial's `fit.py` did: finds the tempo and the downbeat, cuts whole bars, checks the notes
against the key, and places an ordinary warped clip. No engine change is needed.

## Technical Context

**Language/Version**: C# / .NET 10. No C++ change.

**Primary Dependencies**: none in the build. Two downloads at run time, each a program with its
model files: acemusic.cpp (MIT) with ACE Music V1 Flash (its own license), and acestep.cpp (MIT)
with ACE-Step 1.5 sft (MIT). Voice only reuses htdemucs and ONNX Runtime.

**Storage**: models and programs in Nota's `models` folder; results as WAV with a JSON file beside
each, in `Generated` inside the default sample folder; picks and accepted terms in Settings.

**Audio-Thread Impact**: none. Generation is another process at below-normal priority; clips are
placed through the existing C ABI calls on the control thread.

**Testing**: `tests/Nota.UnitTests` (view model, suggestions, prompt), `tests/Nota.SmokeTest`
(fit on synthetic audio, store, a fake generator server, placement, MCP), `tests/Nota.ModularUiTest
-- --generate-audio` (the panel's states, and its screenshots).

**Target Platform**: macOS arm64 (Metal), Windows x64 and Linux x64 (Vulkan, falling back to the
processor). Other platforms show that generation is not available there.

**Constraints**: nothing leaves the computer while generating (FR-017); the generator listens on
127.0.0.1 only; a failure never touches the project (FR-020).

## Constitution Check

| Principle | Result |
|---|---|
| 0 Issue first | nota-daw/nota#1527 |
| I Real-time safety | Pass: no code on the audio thread |
| II Boundary | Pass: only existing engine calls |
| III Licensing | Pass with work: SPDX headers; rows in `LICENSES/third-party.md` for both programs and both models. The Flash license is not AGPL-compatible as *linked code*, and is not used that way: weights are data, downloaded by the user after accepting the terms, and run in another process |
| IV Verification | Smoke test extended |
| VI Docs | CHANGELOG, FEATURES, nota-docs, shortcuts |
| VII Spec and mockup first | Done |

**Settled outside the code on 2026-12-27**: the team keeps Flash as the default (spec, Assumptions), and
the generator programs are published. Both are listed in [quickstart.md](quickstart.md) § Before release.

## Project Structure

```text
src/managed/
├── Nota.Application/Generation/     # request, result, prompt, suggestions, the port, clip placing
├── Nota.Infrastructure/
│   ├── Generation/                  # fit, generator processes, library of results, the Flash terms
│   └── ModelStore/                  # catalog entries for the generators; a model may bring its own program
├── Nota.Presentation/Generation/    # GenerateAudioViewModel
├── Nota.App/Generation/             # GeneratePanel and its parts
├── Nota.App/MainWindow.Generate.cs  # panel in the side area, placeholder, placing, preview
└── Nota.Mcp/Tools/GenerateAudioTools.cs
.github/workflows/generators.yml     # builds the two programs for each platform
```

**Structure Decision**: the parts that decide something (fit, suggestions, view model) are pure
and tested without a model; everything that needs one sits behind `IAudioGenerator`.

## Complexity Tracking

No violations.
