# Plan · Give phone connection screens a port

**Prerequisite**: [package 065](../065-phone-host/spec.md).

## Approach

| Part | From | To |
|---|---|---|
| The port the app uses | RemoteService with its hub and pairing | `IPhoneRemote` in `Nota.Application/Remote` |
| Connected phones and addresses as data | Nota.Remote | `Nota.Application/Remote` |
| Trusted phones as data | TrustedDevice, with the token's hash | `TrustedPhone`: id, name and last seen |
| The service | App | Nota.Remote. App passes the path of the trusted phones' file |

App wires the service in OnFrameworkInitializationCompleted, the one approved member. The hub, the pairing and the server don't change.

## Checks

RemoteServiceTests (new) and the rest of the phone part of the smoke test, ExternalRefreshChecks on a real window, startup, window close and MIDI map checks, unit tests and the architecture check. No native, audio-thread or ABI edits.
