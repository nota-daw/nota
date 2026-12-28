# Prism settings and readings

Effect kind 21 retains parameters 0–52 including Amount (Depth), Output, Mix, three blocks of 13 band parameters, and View. New normalized parameters follow.

| Index | Name | Physical range | Default normalized |
|---|---|---|---|
| 53 | Time | 5 raised to (2v − 1), a factor of 0.2–5 | 0.5 |
| 54 | Upward | 0–100% lift strength | 1 |
| 55 | Downward | 0–100% reduction strength | 1 |
| 56 | Input | −24 to +24 dB | 0.5 |
| 57 | Low On | 0 = bypass Low band dynamics & gain, 1 = active | 1 |
| 58 | Mid On | 0 = bypass Mid band dynamics & gain, 1 = active | 1 |
| 59 | High On | 0 = bypass High band dynamics & gain, 1 = active | 1 |
| 60 | Stereo Link | 0–100% stereo gain link (0 = independent L/R or M/S, 1 = linked) | 1 |
| 61 | Mid/Side | 0 = Left/Right, 1 = Mid/Side (+6 dB Side detector emphasis) | 0 |
| 62 | Low Side Suppress | 0 = off, 1 = block upward lift on Low-Side in Mid/Side mode | 1 |
| 63 | Feedback | 0 = feedforward, 1 = feedback from compressed band output (off when Lookahead > 0) | 0 |
| 64 | Delta | 0 = normal, 1 = audition wet − dry difference (`kParamDisplayState`) | 0 |
| 65 | Depth Scale | 0 = fixed Output, 1 = scale Output gain with Mix × Depth | 0 |

Apply Time to both sets of attack and release. Depth scales both slopes. Upward scales only lifting, Downward scales above compression. Input trims the program before the split. External keys keep their own gain. `Detect` (param 5) selects `Peak` (`0`), `OTT` (`0.5` — 10 ms stereo-power `l² + r²` linear-amplitude fast-rise / multiplicative-fall envelope with Depth-scaled pre/post band weights, 2-sample sync and uniform upward lift down to −200 dBFS for smooth reverb tails), or `RMS` (`1`). Peak and RMS modes use per-channel threshold-clamped Above/Below envelopes and a sliding-window Lookahead maximum over `[t − la, t]`; Soft Clip runs 2× polyphase oversampled. Report mono detector levels in dB at scope offsets 20–22 (input) and 23–25 (wet), plus stereo L/R (or M/S) detector levels at 26–28 (in L), 29–31 (in R), 32–34 (wet L) and 35–37 (wet R), each ordered low, mid, high. Preserve the 20- and 26-value prefixes. Selected band and tab are transient editor state.
