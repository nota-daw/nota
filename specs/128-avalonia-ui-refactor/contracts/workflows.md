# Interaction contracts

No new public API. These are internal contracts at the boundary between decisions and desktop effects. Case IDs link to the [specification](../spec.md).

## D · Detail (FR-001, SC-001)

Start from MainWindow.Detail.cs (FollowTrack, FollowSessionSlot, FollowClips and SyncClipTab). Capture the selection event and workspace facts once. A pure decision returns the editor action, visible tab or floating pane, device target and selection effects. One App adapter applies them under the current reentrancy guard. Keep arm-on-select ahead of the multi-clip early return. A command or click supplies intent directly. No fabricated routed events.

| ID | Transition | Expected result |
|---|---|---|
| D1 | Docked Devices → populated slot | Devices stays visible, hidden editor targets that slot |
| D2 | Docked Clip → empty slot | Clear editor and Pattern target, show empty slot |
| D3 | Pattern → audio clip | Display Clip with the audio target |
| D4 | Track follows several selected MIDI clips | Preserve active editor and selected set, run normal arming |
| D5 | Floating editor → unrelated track without selection | Clear upper pane and update lower device chain |
| D6 | Track mode → another MIDI track with no editor or explicit clip | Select its first eligible clip |

Test each as a pure decision and against a live window. Confirm subsequent edits hit the intended target. Include docking round-trip, loss of selection and undo. Do not move the full initialization method into a coordinator.

## B · Browser (FR-002, SC-002)

At BrowserViewModel.ShowSimilarAsync and ClearSimilar introduce a request owner separate from RefreshBrowseAsync. The UI receives one coherent result, never a stale count. B1 complete B first, then empty A. B2 call ClearSimilar directly on the model before any anchor exists, then complete A. For desktop verification establish an anchor first, start its replacement and clear the visible chip. Do not add a new control. B3 complete a current empty search. B4 apply a new tree via ApplySampleTree or successfully RevealSample while A is pending. Invalidate A before resetting the old anchor. Preserve the replacement tree or revealed selection even on a late exception. A failed reveal and an unrelated folder listing leave A valid. Test each branch separately. Check rows, anchor and feedback together. Also dispose before completion and simulate a failed obsolete request. Inject a controlled ISampleIndex fake at the existing constructor parameter. Use per-path start and release signals inside synchronous Similar with bounded waits, always release in cleanup and await completion on the UI side. Avoid sleeps and extra production wrappers. If a baseline failure is observed, retain reproduction and follow FR-010 before claiming a behavior-preserving extraction.

## A · Appearance (FR-003, SC-003)

Replace duplicated picker synchronization at PreferencesWindow.cs with one section owner. A1 count writes on open, reselect, change, close and reopen (0, 0, 1, 0, 0). A2 change through View on Windows/Linux and count one update, zero extra writes. On macOS the selector remains absent. Test repeated attach and detach. Migrate construction in MainWindow.Menu, Commands, Downloads, Welcome and Skins/SkinPreviewRenderer before retiring the ignored model argument. Preserve persisted toolbar keys and theme previews.

## T · Device tabs (FR-004, SC-004)

T1 visit Level, Reduction, Loudness on Ceiling and Filter, Envelope, LFO on Auto Filter. Compare highlight, tab body, extras and callback order. Each card owns its selection. T2 set a parameter, navigate away and back. Check value and undo history. Preserve the lifetime of DeviceCardContext refresh registrations. Avoid extending the shared primitive to Consort or Grain until their distinct input and selection semantics are covered.

## G · Editing (FR-005, SC-005)

- G1 extract the row-delta decision from ArrangementView.LaneControl.ClampRowDelta. Range or type failure for any required destination cancels vertical movement for the entire group. Keep the independent horizontal change.
- G2 linked partners stay on their tracks for move. Copy validates their destinations and refuses group rows. Exercise both existing call sites for preview and completion.
- G3 extract PianoRollView.NoteGrid.BeginStretch and UpdateStretch math using original timings, direction, bounds and existing meter-aware grid. Preserve the original edge when no legal grid line fits. Test both edges, off-grid input, crossing meter changes and multiple owners. Cancel restores originals, release commits the preview, one Undo restores the selection's original timings and clip lengths.
- Retain pointer capture, scrolling, drawing and live preview delivery in App. Check normal release on macOS separately from cancellation on deactivation. Test during stopped and active playback.
