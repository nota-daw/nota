# Data model: Generate audio

**GenerationRequest** (`Nota.Application.Generation`)
| Field | Rule |
|---|---|
| Kind | Loop, Melody, Vocal |
| Description | not empty after trimming |
| Lyrics, Language, VoiceOnly | Vocal only; language is one the model lists |
| LengthBeats, StepsPerBar | > 0; 16ths per bar, 16 for 4/4 |
| Bpm | 30–300; asked of the model folded into 60–200 |
| Key | null: the model chooses, nothing is shifted |
| Variations | 1, 2 or 4 |
| Seed | the first; each variation adds one |

**GeneratedAudio**: Path, Kind, Description, Lyrics, Language, Model, Seed, Bpm (asked), HeardBpm, FittedBpm, LengthBeats, StepsPerBar, Aligned, Key, NotesFit, Semitones, Made. Saved as `<file>.json` beside the WAV. A file without it is still an ordinary sample.

**GeneratorModel**: Id, Name, About, Needs, Languages, TermsVersion (null: none). Size, license and installed state come from `IModelStore`.

**Settings**: `GenerateShown`, `GenerateModel`, `GenerateTerms` (model id → version, date).

**Panel state**: Setup (no model) → Ready → Generating → Results or Error. Models and Terms open over Ready, Results or Error and return there. Generating blocks Model.

**Which model is in use**: the picked one if installed; otherwise the other if installed, and the panel says so; otherwise Setup.
