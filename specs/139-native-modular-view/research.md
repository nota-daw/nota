# Research — Native Modular View logic

## Checked input edits

`AutomationOps::setRoutingModInput` already validates input kind and publishes the
track. Raw field 10/11 edits reach it, but Track announces mutation even on rejection.
Global checks object identity separately and has a bool result. Use one additive
checked edit in the native setter path for both views. Track snapshots can reuse a
modulator ID after undo. The existing per-object identity distinguishes that case.
Also compare the observed input source before reconnecting or clearing a cable.
Global exposes missing inputs, which must stay disconnectable.

## Parameter CV and topology

Reuse stable route identity and native endpoint resolution. Verify nested MIDI address
encoding and stale object identity at the edit. The historical project loader accepts
some pending plug-in parameters that interactive edits reject. Preserve those paths
while migrating UI callers. Preserve existing depth-preview history behavior.

## Signal reads

Modular LFO generation is already native. The first increment preserves the fixed
CV control quantum, standalone Scope cadence and Math/Scope dependency order.
Scope uses timed history, and Freeze keeps the raw samples so current window/trigger
can apply to them. Native trace preparation can preserve that split on the reader
side. Device previews should use the device's evaluator without mutating its runtime.
Aurora is a separate evaluator from Modular LFO.
