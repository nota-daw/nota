# Piano roll horizontal navigation

Approved issue [#1188](https://github.com/nota-daw/nota/issues/1188).

## Specification

- Users can pan left and right past the open MIDI clips and bring either boundary to the center of the editor.
- Horizontal wheel zoom holds the beat under the pointer in place when working at either clip boundary, including when the clip fits inside the editor.
- The piano roll shades space outside the clips and shows both boundaries when visible. Navigation preserves notes, clip timing, and the existing Auto expand editing rules.
- A new clip still opens fitted. Reopening a clip restores its saved horizontal view within the available range.
