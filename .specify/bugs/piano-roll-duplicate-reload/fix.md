# Fix for duplicate drag during a note reload

Both note-loading entry points cancel a duplicate drag before replacing the clip set or snapshotting selection. The existing cancellation path discards the preview, restores the original selection, stops audition and clears the drag without committing a note edit.
