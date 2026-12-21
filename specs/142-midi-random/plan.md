# Implementation plan
1. Extend MidiRandom's existing float scope with a bounded atomic snapshot. Leave the first ten
   values, parameter indices and automation identities stable. Separate Drop from the hit flag.
2. Extract the editor's seeded C# roll into Nota.Application.Midi and compare its outputs
   with the native device via smoke tests. Supply tempo from the editor and snap through
   MidiToolContext. Use the catalog and palette to enter the normal preview lifecycle.
3. Refresh both sizes of card from scope, localize labels and document playback changes.
4. Check native strict build, tests, architecture, captures, benchmark and platform build.
## Constitution
No new dependencies or ABI entry points. Fixed storage, no waits, allocation or calls
into the UI on the render thread. Desktop consumes DeviceChain via its existing target.
