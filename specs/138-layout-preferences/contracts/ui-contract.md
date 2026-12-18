# UI contract: Layout page in Preferences

**U1 — Page.** Preferences → General lists **Layout** right after Appearance, with an icon and the
subtitle "Where panels sit in the main window". Selecting it shows, top to bottom: the live
preview, Detail panel, Track headers, Clip editor panel.

**U2 — Preview.** A rounded frame drawing the side area (right, full height), browser, main view
with its track-header strip, and the Detail panel, arranged as the current choices arrange the
main window. The highlighted block uses the soft accent tint and an accent stroke; the rest use
the shell surface with 1px seams. Default highlight: Detail panel.

**U3 — Section.** Uppercase-free, sentence-case heading; one-line muted caption; a row of equal-
width cards. Each card: title (foreground) and one-line description (muted). Exactly one card
checked: soft accent fill + accent border.

**U4 — Detail panel section.** Caption "Where the Detail panel and the docked Mixer sit."
Cards: **Bottom** — "Full width along the bottom."; **Center** — "Under the main view only; the
browser stays full height." Picking one rearranges the main window at once and saves.

**U5 — Track headers section.** Caption "Which side of the Arrangement and Session the track
headers sit on." Cards: **Left**, **Right** (title only). Applies at once; the View menu's toggle
and this section stay in step both ways.

**U6 — Clip editor panel section.** Caption: the existing `preferences.clip_panel_hint`. Cards:
**Left**, **Right**. Open clip editors move their panel at once.

**U7 — Highlight.** Pointer over / focus within Detail panel or Clip editor panel → Detail block
highlighted; Track headers → header strip highlighted; leaving returns to the default.

**U8 — Removed elsewhere.** Appearance no longer shows Track headers; Editing no longer shows the
Clip editor section. Nothing else on either page moves.

**U9 — Main window.** Bottom = today's arrangement, byte-for-byte the same layout. Center: the
browser runs from the top of the body to the bottom; Mixer (if docked) and Detail stack under the
main view only. In both: side area stays full height on the right; maximise fills the whole body
and hides the browser; pop-out unaffected; Detail height memory and edge double-click reset work;
the main view keeps its minimum height and the window minimum still fits.
