# The phone connection port · 066

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/066-phone-connection/spec.md) · [Plan](../slices/066-phone-connection/plan.md) · [Tasks](../slices/066-phone-connection/tasks.md)

The window, the Connect Phone popup and Preferences use IPhoneRemote. Only the composition root names Nota.Remote.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| When the server runs, and that it stays stopped after the shutdown | RemoteService (from App to Nota.Remote) | RemoteServiceTests, ExternalRefreshChecks |
| The address, the QR and the code | RemoteService | RemoteServiceTests |
| Trusted phones, and forgetting one | RemotePairing, seen as TrustedPhone | RemoteServiceTests |

## Results

Run on Windows on 2026-12-29.

| Check | Result |
|---|---|
| `--remote`, with 9 new RemoteServiceTests | passed |
| `--external-refresh` on a real window | 46 passed |
| `--startup` | 74 passed |
| `--midi-map` | 75 passed |
| `--detail-selection`, with the window close | 75 passed |
| `--skins` | 26 passed |
| Unit tests | 835 passed |
| Architecture baseline | 1,318 → 1,239 entries: 79 Nota.Remote removed, none added |

The popup and the Preferences pane were not opened with a phone connected. The full smoke test was not run locally.
