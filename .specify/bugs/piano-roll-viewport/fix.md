# Piano roll viewport fix

- Issue — [#1160](https://github.com/nota-daw/nota/issues/1160)
- Assessment — [assessment.md](assessment.md)

The shared ScrollViewer measures the pitch area between the ruler and the Event Lane. Its content grid gives both pitch surfaces an exact shared height. The viewport height divided by the active pitch row count defines the zoom floor. At the floor the content height uses the measured viewport height directly.

The viewer continues to clamp scroll and drive the scrollbar. The editor restores pitch offsets after arranging the new extent, preserves the center pitch on resize where possible, and saves the top row in pitch coordinates. Choosing minimum zoom follows both increases and decreases in the available height. Fit-to-notes and Fold use the same extent, including when a drum rack shows only a few rows.

The Event Lane keeps its own layout and resizing logic. Very short note rows use bounded drawing insets so their highlights and outlines fit. The changelog and the English, Russian, and French manual pages describe the updated zoom behavior.

The review follow-up gives folded racks zoom headroom proportional to the viewport-based row height when the ordinary ceiling is too low. The Windows build script runs the viewport regression, so the Windows CI job exercises it automatically.
