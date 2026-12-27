# Feature Specification: Generate audio

**Feature Branch**: `feat/ai-audio-generation`

**Created**: 2026-12-26

**Status**: Draft

**Input**: Issue [#1527](https://github.com/nota-daw/nota/issues/1527) "Generate loops, melodies and vocals from a description, fitted to the project's grid, tempo and key".

**Mockup**: [`mockup.html`](mockup.html): the Generate audio panel in the main window, with its first-use, ready, generating, results and error states for Loop, Melody and Vocal, in Studio Dark and Studio Light. Agreed on 2026-12-26; the Sound kind it first showed was then removed, because sound effects are outside the issue's scope. Suggestions under the description were added and agreed on 2026-12-27, with the genre list widened to all of Nota's genre skills at the same time. The choice of model, its terms and the ACE Music link were added and agreed on 2026-12-27, and so were the labels that say whether a result fits the key.

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [ ] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.App`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [x] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md` *(the generator is a new download for each platform)*
- [ ] Docs only

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md).

**Where things stand today**: Nota already downloads AI models on demand and runs them on the
computer (Separate Stems, Convert to MIDI), warps audio clips to the grid with editable
markers, detects a sample's tempo and key, and stores a project key. Nothing creates new
audio: a sample made in another service has to be downloaded, cut, warped and transposed by
hand.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Generate a loop that sits on the grid (Priority: P1)

I'm writing drum and bass at 174 BPM and need a break. I open Generate audio, choose Loop,
type "jungle break, chopped amen, dusty and fast", pick 4 bars and press Generate. A clip of
exactly 4 bars appears at my chosen place, already in time with the other tracks.

**Why this priority**: the automatic fit to length and grid is the point of the feature, and
a loop shows it without vocals or keys.

**Independent Test**: in a 174 BPM project generate a 4-bar loop at bar 5 and play it with the
metronome; the clip runs from bar 5 to bar 9, repeats without a gap and its hits follow the
beat with no manual edit.

**Acceptance Scenarios**:

1. **Given** the model is installed and the project is at 174 BPM in 4/4, **When** I generate a 4-bar loop at bar 5, **Then** a warped audio clip from bar 5 to bar 9 appears, its first downbeat on bar 5.
2. **Given** a range is selected on an audio track, **When** I choose Selection as the length, **Then** the result fills that range on that track.
3. **Given** the model's output is slower, faster, or at half or double the requested tempo, **When** the result is placed, **Then** it plays at the project tempo and still has the chosen number of bars.
4. **Given** a generated clip, **When** I open it in the clip editor, **Then** its warp markers, mode, tempo and pitch can be edited like those of any audio clip.
5. **Given** a generated clip, **When** I change the project tempo, **Then** the clip follows it.
6. **Given** a generated clip was just placed, **When** I press Undo once, **Then** the clip, and a track made for it, are gone.

---

### User Story 2 - Install the model on first use (Priority: P1)

I open the panel for the first time. It says that the audio is made on my computer, shows the
model choices with their download size and what each needs, and what my computer has. I
download one and start generating.

**Why this priority**: nothing can be generated without it, and the download is several
gigabytes, so the choice must be informed.

**Independent Test**: on a clean profile open the panel, read and accept the terms, install the
default model, generate a loop with the network off, then remove the model in Settings.

**Acceptance Scenarios**:

1. **Given** no model is installed, **When** I open the panel, **Then** I see each choice's download size, hardware need and license, ACE Music V1 Flash is picked, and nothing downloads until I press the download button.
2. **Given** a download is running, **When** I cancel it, **Then** it stops and no partial model counts as installed.
3. **Given** the model is installed and the computer is offline, **When** I generate, **Then** it works.
4. **Given** the computer is below what a choice needs, **When** I look at that choice, **Then** the panel says so before I download.
5. **Given** ACE Music V1 Flash is picked, **When** I look at it, **Then** I see that it has its own terms, can open them in full, and the button reads Accept and download.
6. **Given** ACE-Step 1.5 is picked, **When** I press Download, **Then** it downloads without a further agreement, because its license is MIT.

---

### User Story 3 - Audition variations and choose one (Priority: P2)

The first result is close, but not it. I listen to the other three in time with my track and
put the third in place of the first.

**Why this priority**: generated results vary, so choosing between several is how a usable
one is found.

**Independent Test**: generate four variations with the project playing, audition each, replace
the placed one, and drag another to a Session slot.

**Acceptance Scenarios**:

1. **Given** four variations and the project playing, **When** I play one in the panel, **Then** it is heard at the project tempo, aligned to the bar.
2. **Given** variation 1 is placed, **When** I press Replace on variation 3, **Then** variation 3 takes its position and length, in one undo step.
3. **Given** a list of variations, **When** I drag one to a track or Session slot, **Then** a clip with the same fit appears there.
4. **Given** I close the panel or restart Nota, **When** I open Generated in the browser's Files tab, **Then** the variations are still there.

---

### User Story 4 - Generate a melody in the project key (Priority: P2)

My project is in A minor. I ask for a warm analog arpeggio and get one that fits the chords.

**Why this priority**: it extends the first story to pitched material; without the key the
result often cannot be used.

**Independent Test**: set the project key to A minor, generate a melody and play it
over an A minor chord; its notes fit, and the panel says so.

**Acceptance Scenarios**:

1. **Given** the project key is A minor, **When** I generate a melody, **Then** A minor is requested, and the panel says whether the notes of the result fit it.
2. **Given** the notes of a result clearly do not fit the chosen key and clearly fit it after a shift, **When** it is placed, **Then** it is transposed by that shift, the shorter way, and the panel shows the shift.
3. **Given** the notes do not fit and no shift clearly helps, **When** the result is placed, **Then** it is not transposed and the panel says that it may not fit the key.
4. **Given** the notes fit the chosen key but another key, such as its relative or one a fifth away, would also explain them, **When** the result is placed, **Then** it is not transposed.
5. **Given** no project key is set, **When** I generate a melody, **Then** the model chooses the key and nothing is transposed.

---

### User Story 5 - Generate a vocal from my lyrics (Priority: P3)

I paste a verse and a chorus, choose English, describe a breathy voice and leave Voice only
on. I get an a cappella in my tempo and key.

**Why this priority**: valuable, but it depends on every earlier story and adds the least
certain step, removing the backing.

**Independent Test**: generate a 16-bar vocal from two lines of lyrics with Voice only on, and
listen to it alone and with the project.

**Acceptance Scenarios**:

1. **Given** lyrics, a language and a description, **When** I generate a vocal, **Then** the voice sings those lyrics in the project's tempo and key.
2. **Given** Voice only is on, **When** the result arrives, **Then** it holds the voice without the backing, cut out of a whole song, with either model.
3. **Given** Voice only is off, **When** the result arrives, **Then** it holds the voice with its backing.
4. **Given** Voice only needs a further model that is not installed, **When** I turn it on, **Then** I am told its size and asked before it downloads.
5. **Given** the lyrics are too long for the chosen length, **When** I am about to generate, **Then** the panel warns me and suggests a longer length.

---

### User Story 6 - Let an AI assistant generate audio (Priority: P3)

I ask the assistant connected to Nota for a 4-bar break at bar 9, and it appears there.

**Why this priority**: Nota's other AI features are available over MCP, but the feature is
complete for a person without it.

**Independent Test**: call the generation tool from an MCP client and compare the clip with one
made in the panel from the same settings.

**Acceptance Scenarios**:

1. **Given** the model is installed, **When** an assistant asks for a loop with a description, length and position, **Then** the clip is placed with the same fit as in the panel.
2. **Given** the model is not installed, **When** an assistant asks, **Then** it is told how the user can install it, and nothing downloads.

---

### User Story 7 - Build the description from suggestions (Priority: P2)

I don't know which words the model understands. Under the description I pick a genre, a sound
and a couple of details; each becomes part of the text, which I can still edit.

**Why this priority**: in the trial short descriptions worked better than long ones, and
suggestions lead people to that form. Typing alone is still enough to generate.

**Independent Test**: with an empty description, build one for each kind only from
suggestions, edit it by hand, and generate from it.

**Acceptance Scenarios**:

1. **Given** an empty description, **When** I pick a genre, **Then** its name is in the description, the suggestion shows as picked, and Generate becomes available.
2. **Given** a picked suggestion, **When** I pick it again or delete its words from the text, **Then** it is no longer in the text or shown as picked.
3. **Given** "Jungle, chopped amen, dusty, my own words", **When** I pick House, **Then** House replaces Jungle, "chopped amen" goes because it belongs to Jungle, and the rest stays.
4. **Given** the genre list, **When** I search for "dnb", **Then** I see drum and bass and its styles, though none has "dnb" in its name.
5. **Given** a genre that is not in the list, **When** I type it in the description, **Then** I can generate with it.
6. **Given** results are shown, **When** I look at the panel, **Then** the suggestions are folded away, and one press brings them back.

---

### User Story 8 - Change the model (Priority: P2)

The default model does not give me the sound I want. I open Model in the panel, switch to the
other one and generate again from the same description.

**Why this priority**: the two models sound different and have different licenses, so the
choice belongs to the user. One model is enough for everything else to work.

**Independent Test**: install both models, generate the same loop with each, restart Nota and
check that the last choice is still in use.

**Acceptance Scenarios**:

1. **Given** both models are installed, **When** I pick the other one, **Then** the next generation uses it, and my description, lyrics and settings stay as they were.
2. **Given** the other model is not installed, **When** I pick it, **Then** I see its size, hardware need and license, and the current model stays in use until the download is complete.
3. **Given** I picked a model, **When** I restart Nota or open another project, **Then** it is still picked.
4. **Given** results from one model are shown, **When** I switch, **Then** they stay, and each result still says which model made it.
5. **Given** a generation is running, **When** I look at Model, **Then** it cannot be changed until the generation ends or is cancelled.
6. **Given** I remove the model in use and the other is installed, **When** I return to the panel, **Then** the other is in use and the panel says so.

### Edge Cases

- **The chosen length is shorter than the model can make**: a longer piece is generated and the best run of whole bars is cut from it.
- **No beat can be found in a result**: it is cut to length from its first sound at the requested tempo and marked as not aligned.
- **The target range already holds clips, or the selected track cannot hold audio**: the result goes to a new audio track; existing clips are never overwritten.
- **The user edits, moves or deletes the target while generating**: the result goes to the place chosen at the start, on a new track if that one is gone or occupied.
- **The project tempo changes while generating**: the clip still fills the chosen bars at the new tempo.
- **The project has a Tempo lane or another time signature**: length is counted in the project's bars at the target position, and the clip follows the tempo map.
- **The project is closed while generating**: the user is asked whether to cancel.
- **The graphics card runs out of memory, or the generator crashes**: the panel explains it and suggests closing other apps, a shorter length, or the model that needs less memory when that is not the one in use; the project, playback and unsaved work are untouched.
- **The disk is full**: generation stops with a clear message and leaves no partial files.
- **A second generation is started while one is running**: not possible; Generate becomes Cancel.
- **An empty description**: Generate is unavailable.
- **The chosen language is one the picked model cannot sing**: the language list holds only what the model supports; after a switch an unsupported language is cleared and the panel asks for another.
- **The terms of a model change in a later version**: that version is not downloaded or used until its terms are accepted; the installed one keeps working under the terms it came with.

## Requirements *(mandatory)*

### Functional Requirements

**Panel and input**

- **FR-001**: Users MUST be able to open and close a Generate audio panel on the right of the main window from a toolbar button and a bindable shortcut.
- **FR-002**: The panel MUST offer three kinds: Loop, Melody and Vocal, each with a free-text description.
- **FR-003**: Vocal MUST also offer lyrics with section marks, a language, and a Voice only switch that is on by default.
- **FR-004**: Length MUST be chosen in bars (1, 2, 4, 8 for Loop and Melody; 8, 16, 32 for Vocal) or taken from the Arrangement selection, with the resulting seconds and position shown.
- **FR-005**: Tempo and key MUST default to the project's, each with an override. Loop MUST request no key by default.
- **FR-006**: Users MUST be able to ask for 1, 2 or 4 variations.
- **FR-023**: Each kind MUST offer suggestions in groups: Genre, Sound and Details for Loop; Genre, Instrument, Character and Playing for Melody; Genre, Voice and Delivery for Vocal. Picking one MUST add its words to the description, and picking it again MUST remove them. The description stays free text and is the only thing sent to the model from this part of the panel.
- **FR-024**: Genre, Instrument and Voice MUST allow one suggestion at a time; a new pick replaces the old one. Changing a Loop's genre or a Melody's instrument MUST remove suggested details that belong only to the old one, and MUST NOT remove other words.
- **FR-025**: The genre list MUST hold every genre skill built into Nota (100 today), plus styles that have no skill of their own (seven from the trial: Jungle, Liquid drum and bass, Two-step drum and bass, Footwork, Hard techno, Trip hop, Afrobeat). It MUST be grouped by family, work offline, and be searchable by name and by the skill's tags. A genre skill added to Nota later MUST appear without a separate list to update.
- **FR-026**: Suggestions MUST be hideable, and folded away while generating and when results are shown. A description of more than six words or phrases MUST show a hint that short ones work best, without blocking Generate.

**Automatic fit**

- **FR-007**: Every result MUST be cut to exactly the chosen number of bars, starting on a downbeat.
- **FR-008**: Every result MUST be warped to the project's grid with ordinary, editable warp markers, in a warp mode suited to its kind.
- **FR-009**: The system MUST check a result's actual tempo rather than trust the request, and correct half- and double-time readings.
- **FR-010**: For Melody and Vocal the system MUST check how well the notes of the result fit the scale of the chosen key. It MUST transpose the result only when they clearly do not fit and one shift makes them fit clearly better, and MUST otherwise leave the pitch alone. The name of a detected key MUST NOT by itself cause a shift. For Vocal with Voice only on, the check MUST use the whole song, before the voice is cut out.
- **FR-011**: The panel MUST show for each variation the tempo heard, for Melody and Vocal whether its notes fit the chosen key, and what was changed.
- **FR-012**: A loop MUST repeat without a click or gap at its boundary.
- **FR-027**: Voice only MUST make a whole song and cut the voice out of it, with every model, using the same separation as Separate Stems. It MUST NOT rely on asking the model for a voice alone.

**Results**

- **FR-013**: When generation finishes, the first variation MUST be placed at the target as one undo step; a placeholder with progress MUST mark the target until then.
- **FR-014**: Users MUST be able to audition variations in time with the project, replace the placed one, and drag any to a track or Session slot.
- **FR-015**: Results MUST be kept as audio files in a Generated folder shown in the browser's Files tab, with their description, settings, seed and the model that made them.
- **FR-016**: A project using generated audio MUST reopen with it on a computer that has no model installed.

**Running**

- **FR-017**: Generation MUST run on the user's computer; descriptions, lyrics and audio MUST NOT leave it.
- **FR-018**: Models MUST be optional downloads that state size, hardware need and license beforehand, are verified, and can be removed in Settings → Downloads → AI models.
- **FR-019**: Generation MUST show progress by step, be cancellable at any time, and leave the rest of Nota usable, including playback and editing.
- **FR-020**: A generator failure MUST NOT stop audio, close Nota or change the project.
- **FR-021**: Errors MUST say what happened and what the user can do next.
- **FR-022**: Loop, Melody and Vocal generation MUST be available over MCP with the same fit; MCP MUST NOT be able to download models, accept their terms or change the model the user picked.

**Choice of model and its terms**

- **FR-028**: Users MUST be able to choose between two models: ACE Music V1 Flash, the default, and ACE-Step 1.5. Both MUST make all three kinds. The choice MUST be reachable from the panel and from Settings → Downloads → AI models, apply to every project, and survive a restart.
- **FR-029**: Either model MUST work without the other installed, and both MAY be installed at once.
- **FR-030**: Before ACE Music V1 Flash is downloaded, the user MUST be shown its license and Acceptable Use Policy, with the full text one press away, and MUST accept them. Nota MUST remember which version was accepted and when. The text MUST stay readable offline after the download.
- **FR-031**: The summary beside the terms MUST say at least that results may be used commercially, that a company earning over USD 500,000 a year needs its own agreement with the model's authors, that results must not train other AI models, and that imitating a real singer without consent is not allowed.
- **FR-032**: While ACE Music V1 Flash is the model in use, the panel MUST show the words "ACE Music" as a link to https://acemusic.ai, always visible without scrolling or hovering, and no smaller than the panel's ordinary secondary text. It MUST NOT be shown as the maker of results from ACE-Step 1.5.
- **FR-033**: About Nota, the README and the download page MUST carry the same link whichever model is picked, because Nota offers the model. The assistant tools' documentation MUST name it with the address.

### Key Entities

- **Generation request**: kind, description, lyrics and language, length in bars, tempo, key, number of variations, target track and position.
- **Variation**: one generated audio file with the model that made it, its seed, detected tempo, how well its notes fit the chosen key, the corrections made, and whether it is placed.
- **Generator model**: a downloadable choice with its size, hardware need, license, languages, installed state, whether it is the one in use, and, where it has terms, the version accepted and when.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: With a model installed, a user goes from opening the panel to a loop playing in time in under 2 minutes on a computer that meets the default model's stated need.
- **SC-002**: In a fixed set of 40 loop descriptions across 90–180 BPM, 100% of placed clips have exactly the chosen number of bars, and at least 90% have their downbeats within 15 ms of the bar lines with no manual edit.
- **SC-003**: In a fixed set of 40 melody descriptions, the notes of at least 80% of placed clips fit the chosen key, judged by ear over that key's chord, and no clip fits worse after a shift than before it.
- **SC-004**: In a listening test on the loop set, at least one of four variations is judged usable for at least 70% of the descriptions.
- **SC-005**: Playing a typical project during generation causes no audible dropouts on a computer that meets the stated need.
- **SC-006**: No request, lyric or audio is sent over the network during generation.
- **SC-007**: In a fixed set of 20 vocal descriptions with Voice only on, at least one of two variations is judged a usable a cappella for at least 80% of them.
- **SC-008**: SC-002 to SC-004 and SC-007 are measured for each model separately. The default model meets them all; where the other one falls short, the panel's description of it says what it is weaker at.

## Assumptions

- **What the trial showed.** Both models were run on a Mac on 2026-12-27 and rated by one listener ([`trial/`](trial/README.md)). Usable results:

  | | ACE Music V1 Flash | ACE-Step 1.5 (sft) |
  |---|---|---|
  | Loops | 8 of 8 | 6 of 8 |
  | Melodies | 7 of 7 | 3 of 8 |
  | Vocals, voice cut out of a song | 12 of 12 | 12 of 12 |
  | Vocals, asked for a cappella | 3 of 12 | 11 of 12 |

  Loops and melodies come from four descriptions each, vocals from six. In a longer run of ACE-Step 1.5 alone, 44 of 63 loops and 14 of 24 melodies were usable. So this ranks the models but does not prove SC-004 or SC-007.

  Measured on the same runs, before any correction Nota would make:

  | | ACE Music V1 Flash | ACE-Step 1.5 (sft) |
  |---|---|---|
  | Loops with every measured bar line within 15 ms | 8 of 8 | 8 of 8 |
  | Melodies heard in the requested key or its relative by the trial | 5 of 8 | 2 of 8 |
  | Median time for one piece, all kinds | 20 s | 8 s |
  | Median time for one vocal, without cutting out the voice | 29 s | 11 s |
  | Pieces that could not be made | 0 | 0 |

  Time and grid are within SC-001 and SC-002 on this small set: four pieces from Flash one after another take about 80 s, plus loading the model.

  **Key detection, more than the models, is the open risk.** The nine melodies counted as misses were measured again from their audio, by how much of the sound falls on notes of the requested key. In eight of them, all three from Flash included, it is 89–98%; only one, from ACE-Step 1.5, is clearly off (64%). Unrelated keys rarely pass such a check, but a key a fifth away often does, so it shows that the notes fit, not that the tonic is right. Nobody has checked this by ear.

  The first rule of FR-010, which moved a result when another key was detected, was then tried on all 28 melodies and vocals with a copy of Nota's present key detection. It would move six: three would fit the requested key worse than before, three slightly better, and the clearly wrong ones would stay as they are. FR-010 now goes by the notes instead. With a margin of 10 percentage points that rule would move only the two worst of the 28, and both would fit better. The margin was chosen on these same pieces, so the plan has to check it on new ones. As built, a shift also has to bring at least 80% of the energy onto the scale (research R5), and on the same 28 pieces that moves none: the two worst stay and are labelled "May not fit". The rule leans towards leaving music alone.
- **Suggestions are not a promise of quality.** Most of the 107 genres have not been tried with the model, and some that were tried gave few usable results. The listening test for SC-004 includes descriptions made only from suggestions.
- **The models**: ACE Music V1 Flash under the [ACE Music v1 Flash Community License](https://huggingface.co/ACE-Music/ACE-Music-V1-Flash/blob/main/LICENSE) (read on 2026-12-27), and ACE-Step 1.5 (sft) under MIT. How each is run belongs to the plan.
- **The team decided on 2026-12-27 to keep ACE Music V1 Flash as the default.** Section 4.3 of its license asks for a separate license for applications "built mainly for music generation" and exempts products whose main purpose is something else. The team takes Nota to be exempt: it is a DAW where generation is one tool among many. The authors have not been asked. If they object, making ACE-Step 1.5 the default may not be enough: Flash may have to be taken out of Nota until there is a separate license. The license also counts the Nota project's own yearly revenue against USD 500,000: above that the authors must be told within 30 days, and a separate license is needed.
- If Nota hosts the Flash files itself, a copy of the license and the NOTICE text it prescribes go with them.
- **Sizes**: 6.0 GB for ACE Music V1 Flash and 5.6 GB for ACE-Step 1.5, as downloaded in the trial, plus 0.2 GB for Voice only unless Separate Stems is already installed. **Hardware needs are provisional**: 8 GB and 12 GB of graphics memory are the authors' guidance, and the need on a Mac has not been measured.
- A computer without a supported graphics card may still generate, with a warning that it will be slow; the trial decides whether this is worth offering.
- Voice only builds on Nota's existing stem separation; faint traces of the backing are acceptable.
- The user is responsible for the rights to lyrics they enter and for how they use the results.
- Out of scope: sound effects and one-shots, editable MIDI parts ([#1220](https://github.com/nota-daw/nota/issues/1220)), 6-stem separation ([#1219](https://github.com/nota-daw/nota/issues/1219)), cloning or training a voice, extending or repainting existing audio, and cloud generation.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [ ] New dependencies (the generator and its models): license checked, AGPL-compatible, `LICENSES/third-party.md` rows planned
- [ ] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5)
- [ ] Managed/native crossings go through the pure C ABI in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` only (AR-7); JUCE confined to `modules/pluginhost/` and `modules/pluginscanner/src/backends/juce/` (`0` dynamic exports)
- [ ] Engine readability & architecture gates (when touching native code): `PUBLIC include/` vs `PRIVATE src/` isolation (`test_headers_compile`), `< 180`-line self-contained `Engine::*` headers, split `> 400`-line devices / no `> 1,000`-line monoliths, `*_mac.mm` for ObjC++, strict C++20 (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, `dev-asan`), clean `.clangd`, and mandatory `clang-format -i` on all modified C/C++/ObjC++ files before finishing
- [ ] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest`
- [ ] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned (and FEATURES.md / user docs via the nota-features / nota-docs skills when working with an agent that has them)
- [ ] UI change → follows `DESIGN.md` (Studio design language)
