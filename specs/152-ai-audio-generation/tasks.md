# Tasks: Generate audio

**Input**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/)

Tests are part of each story: the constitution asks for a green smoke test, and most of this can be checked without a model.

## Phase 1: Foundation

- [x] T001 Request, result, prompt and port types in `src/managed/Nota.Application/Generation/`
- [x] T002 Settings `GenerateShown`, `GenerateModel`, `GenerateTerms` in `src/managed/Nota.Application/Settings.cs`
- [x] T003 A model may bring its own program, without ONNX Runtime, in `src/managed/Nota.Infrastructure/ModelStore/ModelStore.cs`
- [x] T004 Catalog entries for both models and their programs in `ModelStore/GeneratorCatalog.cs`
- [x] T005 `.github/workflows/generators.yml` builds `am-server` and `ace-server` per platform

## Phase 2: US1 A loop on the grid (P1)

- [x] T006 [US1] `AudioFit`: tempo, downbeat, best bars, cut with a seamless end, in `Nota.Infrastructure/Generation/`
- [x] T007 [US1] `GeneratorServer`, `FlashGenerator`, `AceStepGenerator` (contracts/generator-servers.md)
- [x] T008 [US1] `AudioGenerator`: whole run with progress, cancel, clear errors, files in Generated
- [x] T009 [US1] `GeneratedClips`: place and replace a warped clip as one undo step
- [x] T010 [US1] Smoke tests: fit on synthetic loops, fake server, placement, undo, errors

## Phase 3: US2 Install, US8 Change the model

- [x] T011 [US2] Flash terms embedded, accepted version remembered
- [x] T012 [US2] `GenerateAudioViewModel`: states, model in use, download, terms
- [x] T013 [US8] Pick in the panel and in Settings → Downloads → AI models; falls back when the model in use is removed

## Phase 4: US3 Audition, US4 Melody, US5 Vocal

- [x] T014 [US3] `AuditionCopy` in project time; play, replace, drag
- [x] T015 [US4] Notes check and shift; the label of each result
- [x] T016 [US5] Lyrics, language, Voice only through `StemSeparator`; asks before htdemucs downloads; warns when lyrics are too long

## Phase 5: US7 Suggestions

- [x] T017 [US7] `PromptIdeas` with rules of FR-023 to FR-026; genres from the skills
- [x] T018 [US7] Unit tests for the suggestions and the view model

## Phase 6: The panel

- [x] T019 `GeneratePanel` as in the mockup, toolbar button, `view.generateAudio`, View menu, side area for three panels
- [x] T020 Placeholder, target rules, closing the project while generating
- [x] T021 ACE Music link in the panel, About Nota and README
- [x] T022 Headless checks `--generate-audio` with screenshots; run from the build scripts

## Phase 7: US6 Assistants

- [x] T023 [US6] MCP `generate_audio` within the tool list's budget

## Phase 8: Finish

- [x] T024 [P] CHANGELOG, FEATURES, `LICENSES/third-party.md`, BUILD.md, nota-docs EN and RU, shortcuts
- [x] T025 The build script's steps green; converge; pull request with screenshots

**Order**: Phase 1 blocks the rest; the panel needs phases 2 to 5.
