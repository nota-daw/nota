# Research: Generate audio

## R1. How to run the models
- **Decision**: start the model's own server program per generation, on 127.0.0.1 and a free port; stop it when the audio is made.
- **Rationale**: the trial ran exactly this. A crash or a lack of memory stays out of Nota (FR-020), and the graphics memory is free again before the voice is separated and while the user listens.
- **Rejected**: linking ggml into the engine (a crash takes the project down); keeping the server running (holds 6–9 GB); ONNX exports (none exist for either model).
- A program left over from a crash of Nota is found by a pid file and stopped at the next start. The file holds the start time, so another process with a reused pid is not touched.

## R2. Where the programs come from
- Neither project publishes binaries. `.github/workflows/generators.yml` builds both at the pinned commits: Metal on macOS, Vulkan elsewhere. It uploads them as artifacts and publishes nothing by itself.
- **Decision**: the catalog pins URL, size and SHA-256 per platform, like every other model. A platform with no entry reports that generation is not available there.
- `NOTA_GENERATOR_DIR` points at a folder with `am-server` / `ace-server` built by hand, for development.
- The store used to say that nothing it fetches is executed. That is no longer true for these two; the comment and the docs say so.

## R3. Model files
Same files, revisions and hashes as the trial: Flash Q8 (6.0 GB) and ACE-Step 1.5 sft Q8 (5.6 GB). A generator model does not need ONNX Runtime, and removing the last ONNX model must not depend on it.

## R4. The fit
A port of `trial/fit.py` to C# without its numpy: onset strength every 5 ms, comb over tempo with octave folding, 16th grid, downbeat, best run of bars. Differences:
- metre is counted in 16ths per bar, so 3/4 and 6/8 work;
- the length is in beats, so a selection that is not whole bars can be filled;
- the end of a loop is cross-faded for 5 ms into the audio just before its start, so it repeats without a click and the first hit keeps its attack (FR-012).
The file holds exactly the cut. Markers go on every bar line of the even grid; all 16 trial loops were within 15 ms of it.

## R5. Key
Share of the peak chroma energy on the chosen key's scale. Shift only if it is below 0.80 **and** another shift reaches 0.80 and gains at least 0.10; among shifts within 0.02 of the best, the smallest. "Fits" is 0.80 and above. The shift is the clip's own pitch setting, so the user can take it back.

## R6. Audition in time
The engine's preview plays a file as it is, so the panel plays a copy stretched to the project tempo and shifted (`AuditionCopy`, WSOLA). While the project plays it starts at the matching place in the bar.

## R7. One undo step with a placeholder on a new track
Undo entries are snapshots of the whole project, so a track hidden from the history would come back when the user undoes an edit made meanwhile. The track is therefore added as an ordinary step. When the result arrives and nothing was edited since, that step is taken back and the track and the clip are added together in one group. If something was edited, the clip is placed as its own step.

## R8. Suggestions
The words are data in one JSON file. Genres come from the genre skills built into Nota; the file only gives family and display name to those it knows. A new skill lands in "More".

## R9. Progress
The mockup lists Composing, Making audio, Separating the voice, Fitting. ACE-Step has a separate composing step; Flash does both in one request, so its first step is "Loading the model".
