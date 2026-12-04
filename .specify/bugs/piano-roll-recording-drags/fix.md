# Fix for Piano Roll drags during recording

- Date 2026-12-02
- Status applied
- [Assessment](assessment.md)

Recording refreshes remap velocity and stretch previews to the matching original notes. The fresh engine notes remain the undo and cancellation baseline. A refresh that removes a target or makes the preview's clip geometry incompatible cancels the gesture.

The headless regression drives real pointer input in the Arrangement and Session Piano Rolls. It inserts a recorded note before the target and refreshes between movement and release.
