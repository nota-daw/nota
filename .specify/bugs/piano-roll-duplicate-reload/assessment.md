# Duplicate drag during a note reload

- Scope [#1122](https://github.com/nota-daw/nota/issues/1122)
- Verdict valid
- [Review thread](https://github.com/nota-daw/nota/pull/1125#discussion_r4739846371)

A duplicate drag adds previews to the view's note list. A recording refresh replaces that list while the drag still stores its preview indices. Pointer movement or release can then access removed notes.

Cancel the duplicate preview using the existing cancel path before the reload and before saving the selection. Reproduce with a duplicate gesture and a synchronous note reload before a subsequent pointer move.
