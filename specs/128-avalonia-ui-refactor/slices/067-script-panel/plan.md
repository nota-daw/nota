# Plan · Show scripts through a presentation model

**Prerequisite**: [package 066](../066-phone-connection/spec.md).

## Approach

| Part | From | To |
|---|---|---|
| Items, tool declarations, line diff, listeners and run results as data | Nota.Scripting | `Nota.Application/Scripts` |
| The port the app uses | ScriptingService and its runtime, trust store and patch compiler | `IScriptLibrary` in `Nota.Application/Scripts` |
| Custom devices that wait to be allowed | CustomDeviceService, read through App.Services | `IDeviceTrust` |
| State and decisions | ScriptsPanel | `ScriptsModel` in `Nota.Presentation/Scripts` |
| The picker, the console and the message bars | ScriptsPanel | `ScriptPicker`, `ScriptConsole`, `ScriptBar` |
| The rows of a tool's form | one method | one method for each kind of control |

App builds the model through a factory it registers. The window passes its confirmation dialog. Moving the data changes the signatures of the inspector, the Patch editor, the tool form and the Assistant's focus, so their entries for packages 068 and 069 go here too.

## Checks

ScriptsModelTests (new) over a stand-in library, ScriptsPanelChecks (new) on a real window with the real script runtime, the scripting and custom device parts of the smoke test, the window checks around the panel, unit tests and the architecture check. No native, audio-thread or ABI edits.
