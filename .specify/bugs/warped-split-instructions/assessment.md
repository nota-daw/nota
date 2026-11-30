# Bug assessment for warped clip split instructions

Issue scope is approved under #1129. The performance report on PR #1141 records a 4.14% increase in instructions for eight warped clip splits and eight undos. The gate allows 1%. Both wall times round to 0.00 ms. Verdict is valid and severity is low for interactive latency.

The split path copies the source into two temporary AudioClip values, then moves both into a reserved vector. Time mapping adds retained timing fields to AudioClip, increasing work on this path. The exact share of the measured delta attributable to the moves is unverified.

Construct each piece directly in the destination vector and reuse the existing carve logic. Verify the split behavior with the smoke suite and measure against the same baseline with the performance gate.
