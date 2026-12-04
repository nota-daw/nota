# Piano Roll drags during recording

- Scope [#1122](https://github.com/nota-daw/nota/issues/1122)
- Verdict valid
- Source [PR #1125](https://github.com/nota-daw/nota/pull/1125) on GitHub, an allowlisted host

Recording refreshes replace the note list while velocity and stretch previews still refer to its old indices. Release can lose the preview, and another pointer move can edit the wrong index.

Match the original notes to each refreshed recording snapshot, then restore the preview and indices. Keep the fresh snapshot as the commit and cancellation baseline. Cancel safely when the targets cannot be matched. Verify both gestures with a refresh between pointer movement and release.
