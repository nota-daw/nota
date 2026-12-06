# Implementation plan

Extend the Arrangement edge drag with stretch modes and use the proposed length to scale the note preview. Publish the new geometry and MIDI timing together through one undoable engine operation. Keep validation and copy-on-write changes on the authoring side. Use the existing Arrangement status line for feedback.

Verify timing and source isolation in the engine, then drive the actual edge gestures in the headless Arrangement test harness.
