# The phone host · 065

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/065-phone-host/spec.md) · [Plan](../slices/065-phone-host/plan.md) · [Tasks](../slices/065-phone-host/tasks.md)

MainWindow no longer implements IRemoteHost. PhoneHost does, with its inputs passed in.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| What a phone sees and does in the app | PhoneHost (from MainWindow) | ExternalRefreshChecks, RemoteTests with a stand-in host |
| The phone's colours and corners, built once per theme | PhoneLook (from MainWindow) | ExternalRefreshChecks, DesignTokenCheck |
| Whether a script is running | ScriptHost, seen as IScriptRuns | Not covered for a phone's undo |

## Results

Run on Windows on 2026-12-29.

| Check | Result |
|---|---|
| `--remote` | passed |
| `--external-refresh` on a real window, with 6 new checks for the host | 46 passed |
| `--midi-map` | 75 passed |
| `--startup` | 74 passed |
| `--detail-selection`, with the window close | 75 passed |
| `--assistant-turn` | 45 passed |
| `--session-grid` | 28 passed |
| Unit tests | 835 passed |
| Architecture baseline | 1,392 → 1,318 entries: 69 Nota.Remote, 3 Nota.Scripting and 2 App.Services removed, none added |
| MainWindow | 8,486 → 8,366 lines |

Package 065 had 63 entries and removes 56 of them. The other 7 read RemoteHub, so they go with package 066. The other 18 removed entries belonged to packages 066, 069 and 073.

`--detail-selection` failed 4 double-click checks once, while three test programs ran together. It passed twice on its own. The full smoke test was not run locally.
