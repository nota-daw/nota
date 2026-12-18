# UI contract: Browser panel side

**B1 — Section.** Settings → Layout gains a **Browser** section as the first choice section
(below the preview, above Detail panel): sentence-case heading, one-line muted caption
("Which side of the main window the browser sits on."), two equal-width cards **Left** and
**Right** (titles only, reusing the existing card style). Exactly one card checked; picking
one saves and moves the browser at once.

**B2 — Preview.** The preview's browser block is drawn on the side the section says: left by
default, right when Right is picked — together with whatever Detail placement and header side
are chosen. Pointer over the Browser section highlights the browser block (the existing
`LayoutBlock.Browser` highlight); leaving returns to the page default.

**B3 — Main window, left (default).** Byte-for-byte today's arrangement: browser column 0 at
its remembered width, splitter over the seam, main view filling the rest; Bottom spans all
columns; Center puts the browser full height with the bottom panels under the main view.

**B4 — Main window, right.** The browser panel sits in the window's right body column with the
same width behaviour (drag via the splitter, 160–480 limits, double-click reset, fold to the
rail hugging the right edge); the 1px seam and the grab strip face the main view; the icon
rail mirrors to the window's right edge — the panel's interior mirrors with it (the rail's
column swaps with the body's, the divider faces the body, the active tab's tick follows). Fold state, current tab, last-tab memory
and dragged width survive the switch. Side area (Scripts / Assistant) stays full height on the
far right, unchanged.

**B5 — Interaction with Detail placement.** Center + browser right: the browser runs full
height on the right and Mixer/Detail stack under the main view only. Bottom + browser right:
Mixer/Detail span the full body width under the browser too. Maximise hides the browser on
either side; pop-out and Detail height memory unaffected.

**B6 — Persistence and defaults.** The choice is an app setting (this computer), saved on
pick, applied at startup before first paint. A settings file without the value (older Nota)
reads as Left. No View-menu toggle is added.

**B7 — Piano-roll note names (verified, unchanged).** Settings → General → Editing keeps
"Label every note in the piano roll" (off by default = only C rows labelled). Nothing about
the piano roll's labelling changes in this feature; the headless check re-verifies the
setting reaches the piano-roll keys column in both directions.