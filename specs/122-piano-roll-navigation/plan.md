# Implementation plan

Extend the shared piano roll scroll bounds by one viewport of space on each side of the clip span. Keep any additional pre-clip range already available with Auto expand. Use those bounds for zoom, panning, the scrollbar, and view restore. Keep the ruler's musical origin independent of the scroll limits.

Check the real piano roll with headless wheel input at both boundaries. Verify panning can center each boundary, and that drawing in pre-clip space respects the existing editing rules.
