# Bug assessment for the Piano Roll wheel target

- Verdict valid
- Severity high because the gesture silently edits a different note
- Reviewed on 2026-11-30

Draw a note with Auto expand on while recording appends a different note. Shift-scroll over the drawn note before the placement timer fires. The first velocity edit can synchronously commit the draw and reload the editor in a different note order. The wheel still addresses indices captured before that reload. [Review thread](https://github.com/nota-daw/nota/pull/1125#discussion_r4730059614)

Commit the pending draw before hit-testing the pointer or choosing selection targets. Verify with a headless wheel event that inserts a recorded note ahead of the drawn note during the commit callback.
