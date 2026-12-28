# The Scripts panel's model · 067

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/067-script-panel/spec.md) · [Plan](../slices/067-script-panel/plan.md) · [Tasks](../slices/067-script-panel/tasks.md)

ScriptsModel holds the open item and decides. ScriptsPanel draws it, in 299 lines instead of 665.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| The open item, unsaved text and when it is saved | ScriptsModel | ScriptsModelTests, ScriptsPanelChecks |
| A draft: when it shows, comparing and deciding | ScriptsModel | ScriptsModelTests, ScriptsPanelChecks |
| A run, its result and its error line | ScriptsModel | ScriptsModelTests, ScriptsPanelChecks |
| What came with a project and waits to be allowed | ScriptsModel, through IScriptLibrary and IDeviceTrust | ScriptsModelTests |
| The arguments of a tool's form | UserToolForm | ScriptsPanelChecks |
| The list, the console and the message bars | ScriptPicker, ScriptConsole, ScriptBar | ScriptsPanelChecks |

## Results

Run on Windows on 2026-12-29.

| Check | Result |
|---|---|
| `--scripts-panel` on a real window, 14 new checks | 19 passed |
| `--external-refresh` | 46 passed |
| `--assistant-turn` | 45 passed |
| `--startup` | 74 passed |
| `--detail-selection`, with the window close | 75 passed |
| `--midi-map` | 75 passed |
| `--device-patch` | 37 passed |
| `--scripting` | 613 passed in one of four runs. The other three failed only the time limit for 20 beat listeners |
| `--custom-devices` | 740 passed |
| `--assistant-model` | 962 passed |
| `--remote` | 630 passed |
| Unit tests, 6 new | 841 passed |
| Architecture baseline | 1,239 → 896 entries, none added: 157 of this package, 114 of 068 and 72 of 069 |

The time limit is 4 ms for one tick. The same check failed in both runs of package 066, without these changes, on the same computer: 21 and 92 ms.

The review window and the Patch editor compile against the port and were not opened by a check of their own here. The full smoke test was not run locally.
