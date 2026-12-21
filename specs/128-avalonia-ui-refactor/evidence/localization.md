# 024 · Separate language restart decisions and shortcut confirmation from input

Base 8be97d66a, implementation 2b8e46a10. macOS 26.6.2 arm64, Apple M4 Max, .NET 10.0.100.

LanguagePicker previously compared the installed choice with the running language
inline. OnCaptureKey combined key capture with the Return shortcut decision.

- SC-001 · LocalizationTests.RestartUsesTheInstalledChoice reads a stored code with
  casing and whitespace, checks missing and installed translations and distinguishes
  a same-language update. ReturnLeavesConflictsForExplicitResolution reopens the
  bindings after a conflict and an accepted edit. The conflict saves nothing and
  leaves both bindings intact. A free chord saves once.
- SC-002 · LanguageSelection keeps the stored code available even for a missing
  language. Startup fallback stays with UiLanguage. The picker still owns live
  progress and installed rows. NotaLanguages, MacSystemLanguage and ManualLanguage
  keep their respective startup, OS and manual responsibilities. Editing toggles
  remain immediate. ShortcutConfirmation uses KeyBindings.FindConflicts, leaving
  explicit replacement, focus, cancellation and key translation in the editor.

Retain --shortcuts and --localization for catalogue, persistence and language
integration. Both passed on the base. The xUnit cases add the editor decision.

[Platform build and smoke](https://github.com/nota-daw/nota/actions/runs/50819590374) passed on Linux. At review time the remaining jobs were Windows in progress, macOS queued.

The local arm64 build passed native, unit and headless tests. Render-pool timing exceeded the local budget in the full smoke run. The Return token moved with its localization data entry. Both --shortcuts and --localization passed after that move. The universal base build failed in FLAC NEON for x86_64. Concurrent builds also exceeded the Fusion timing budget. No timing limits changed.

The changed-file architecture check passed. No duplicate inline runner scenario
was removed. Source headers checked. No new dependencies, user-facing changes,
saved data, native engine or ABI changes.
