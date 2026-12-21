# Feature Specification: MCP device interface, skill registry and store installs

**Feature Branch**: `143-mcp-skill-registry`

**Created**: 2026-12-21

**Status**: Draft

**Input**: User description: "Issue #1377 (nota-daw/nota): MCP — one device interface for
built-in devices and hosted plug-ins (describe_device / get_device_state / set_device_params
replacing per-device read_X/set_X families, adapter profiles for plug-ins); a skill registry
at github.com/nota-daw/nota-skill-registry (device, plugin, genre and workflow skills as
SKILL.md + index.json, text and data only); MCP tools to list/search/read/install/update
skills and to install plug-ins and sample packs from Nota's existing stores with user
confirmation; offline mix analysis (analyze_render, analyze_tracks with masking report,
compare_to_reference). Related: #434, #1171, #1168."

**Issue**: [nota-daw/nota#1377](https://github.com/nota-daw/nota/issues/1377) (umbrella).
Takes on steps 1–2 of [#1171](https://github.com/nota-daw/nota/issues/1171) (adapter profiles,
collapsing per-device tools); builds on [#1168](https://github.com/nota-daw/nota/issues/1168)
(Serum 2 adapter, merged). The rest of the genre and plug-in skills are tracked in
[nota-skill-registry#1](https://github.com/nota-daw/nota-skill-registry/issues/1) and
[nota-skill-registry#2](https://github.com/nota-daw/nota-skill-registry/issues/2). Offline mix
analysis moved to [#434](https://github.com/nota-daw/nota/issues/434), which gets its own spec.

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [ ] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [ ] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

The main area is the MCP server (`src/managed/Nota.Mcp`) and the application services behind
it. Secondary areas:

- **Engine** — only if built-in devices need to publish their readouts to a generic reader
  instead of a per-device one (part A). Real-time rules apply to anything that touches the
  audio thread.
- **UI** — a small confirmation prompt inside Nota for installs requested over MCP (part C)
  and a Skills section in Settings → Downloads.
- **A second repository**, [nota-daw/nota-skill-registry](https://github.com/nota-daw/nota-skill-registry)
  (empty, created 2026-12-21) — the registry format and its content.

**Where it stands on `develop`** (2026-12-21, 407 MCP tools):

- **Per-device tools.** `DeviceTools.cs` has 51 tools, mostly `read_<device>` / `set_<device>`
  pairs (Forge, Level, EQ-3, EQ-8, Dynamic EQ, Chorus, Flanger, Phaser, Orbit, Ceiling, Crush,
  Valve, Vintage…). `InstrumentTools`, `MidiFxTools`, `TwinTools`, `MosaicTools`,
  `RhythmTools` and `SampleTools` add more of the same.
- **Plug-ins.** Hosted plug-ins have only the generic `get_plugin_params` /
  `set_plugin_param`, plus the Serum 2 adapter from #1168.
- **Analysis.** Every measurement is live, so the transport has to play in real time while it
  is taken. The sources are the track and master meters, Nota Lens (`read_analyzer`),
  Ceiling, Level, Compressor and EQ-8. Nothing reads a render back. That gap is #434's, not
  this spec's.
- **Stores.** Nota already installs open-source plug-ins (`IPluginStore`, from
  `nota-plugins-registry`) and free sample packs (`ISampleStore`, from
  `nota-samples-registry`) from Settings → Downloads. None of it is reachable over MCP.
- **Toolsets.** The MCP server already has toolsets (`McpToolsets`) and MCP resources.
- **Confirmation.** External MCP clients receive tool safety only as `readOnlyHint` /
  `destructiveHint`; only the in-app Assistant asks the user before a Destroy-level tool runs
  (specs/124).

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules, the C ABI boundary),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md), [`specs/124-assistant-model/`](../124-assistant-model/spec.md)
(tool safety, confirmation), [`specs/127-scripting-visual-programming/`](../127-scripting-visual-programming/spec.md)
(user tools, experimental toolsets), [`specs/129-managed-engine-library/`](../129-managed-engine-library/plan.md)
(managed engine interop).

## Clarifications

### Session 2026-12-21

- Q: Is writing the ~200 plug-in and genre skills part of this spec's acceptance? → A: No.
  The work is split into three issues: this foundation (#1377), genre skills
  (nota-skill-registry#1) and plug-in skills (nota-skill-registry#2). This spec delivers only
  examples: two genre skills and two plug-in skills (US5).
- Q: Should this spec also cover offline mix analysis (part D)? → A: No. It moves to #434 with
  its own spec, and this spec covers parts A–C. The analysis requirements were recorded on
  #434.
- Which examples (chosen by default; the musician can swap them before planning):
  - **Genres.** Deep House and Lo-Fi Hip-Hop: two different grooves (four-on-the-floor,
    swung boom-bap), both buildable from Nota's built-in devices.
  - **Plug-ins.** Xfer Serum 2, because it already has an adapter (#1168), so the profile
    format is proven on a real case. Surge XT, because it is open-source and in Nota's
    plug-in store, so it also exercises the install path (US4).
- Q: Where does the source of the built-in device skills live? → A: In the `nota` repository,
  next to the devices. They are built into Nota and published to the registry with each Nota
  release. Plug-in, genre and workflow skills live only in the registry.
- Q: Who can add and change skills in the registry? → A: Anyone can open a pull request. Only
  a Nota maintainer can merge it, after review and green checks (protected `main`,
  CODEOWNERS).
- Q: How does the musician confirm installs that the agent requests over MCP? → A: One prompt
  per agent request. It lists every item with its size, licence and source, and each item has
  its own checkbox. There is no "allow for the rest of the session".
- Q: Do the old per-device tools (`read_X` / `set_X`) stay available after the new interface
  ships? → A: No. They are removed in the same release. A migration table maps every removed
  tool to its replacement.

## User Scenarios & Testing *(mandatory)*

The actor in every story is **an agent** working for **a musician**: an MCP client such as
Claude Code or Claude Desktop, or Nota's own Assistant. The musician watches, approves
installs and listens. "The agent" below means either.

### User Story 1 - Work with any device through one interface (Priority: P1)

The musician asks the agent to "add a slow phaser to the pad and make it subtler". The
agent adds the device and asks Nota to describe it. The description includes the device's
identity, its parameters (names, groups, units, ranges, current values, choices) and the
live readouts it publishes. The agent then changes several parameters in one edit, which
the musician can undo in one step. The same three calls work on a built-in device, a rack,
a MIDI effect, a built-in instrument and a hosted VST3/AU plug-in. For a plug-in that has an
adapter profile, the names and groups come from the profile. For one without a profile they
come from what the plug-in reports.

**Why this priority**: It is the foundation for every other story. Skills (US2) describe
parameters and readouts in the terms this interface uses. It also stops the tool list from
growing with every device and plug-in (#1171), which is today's main scaling problem.

**Independent Test**: In a project with Nota Phaser, Nota EQ-8, an instrument rack, Nota Arp
and a hosted open-source plug-in (Surge XT), describe each device, read its state, change
three parameters in one edit, undo, and confirm the values return. Do the same for a device
that today has a dedicated `read_X` / `set_X` pair and get the same values both ways.

**Acceptance Scenarios**:

1. **Given** a built-in audio effect on a track, **When** the agent describes it, **Then**
   Nota returns its kind and version, every parameter with stable id, name, group, unit,
   range, default, current value and (for a choice) its labels, and the names of the
   readouts it publishes.
2. **Given** the same device while audio plays, **When** the agent reads its state, **Then**
   it gets the current values and the live readouts in one answer (for EQ-8 the in/out
   spectra and the auto-gain; for Ceiling the gain reduction and loudness).
3. **Given** any device, **When** the agent sets several parameters in one call, **Then** all
   of them change, the answer reports the values as read back (clamped or snapped where the
   device does), and one undo restores all of them.
4. **Given** a hosted plug-in with an installed adapter profile, **When** the agent describes
   it, **Then** parameters are grouped and named as the profile says, and the profile's
   identity check confirms it is the plug-in the profile was written for.
5. **Given** a hosted plug-in with hundreds of parameters, **When** the agent describes it
   with a group or a page size, **Then** only that slice is returned with the total count.
6. **Given** a script or prompt written against a removed per-device tool (for example
   `read_eq8`), **When** its author looks it up in the migration table (CHANGELOG and MCP
   guide), **Then** the table gives the replacement call and the parameter or readout names
   that return the same values.

---

### User Story 2 - Find and read a skill for the device, plug-in or genre at hand (Priority: P1)

The musician asks for "a deep-house track at 122 BPM, built only from Nota's instruments".
The agent searches the skills Nota knows and reads the Deep House genre skill. The skill
covers tempo and feel, form and section lengths, drum programming, bass and chord idioms,
the sound palette built from Nota's built-in devices, arrangement density, and mix and
loudness targets. Before shaping the bass, the agent reads the device skill for the
instrument it chose. The skill covers what the instrument is for, its signal flow, the
parameters that matter, recipes and common mistakes, with the parameters named as US1
names them.

**Why this priority**: This is the knowledge layer the musician actually asked for: how to
get a result, not just which knob exists. It can ship without US3: Nota includes the skills
of the built-in device skills.

**Independent Test**: With no network, search for skills by genre, device kind and plug-in.
Read the skill for Nota Compressor and for one genre. Check that every parameter the device
skill names exists in that device's description (US1).

**Acceptance Scenarios**:

1. **Given** a fresh Nota install offline, **When** the agent lists skills, **Then** it sees
   the bundled skills for every built-in device kind, each with id, kind, title, one-line
   summary, tags and version.
2. **Given** installed skills, **When** the agent searches by kind (device, plugin, genre,
   workflow), tag, built-in device kind, plug-in identity or free text, **Then** it gets the
   matching skills ranked by relevance.
3. **Given** a device on a track, **When** the agent describes it (US1), **Then** the answer
   names the matching installed skill, if any.
4. **Given** a skill id, **When** the agent reads it, **Then** it gets the skill's text and the
   names of its data files. Skills are also readable as MCP resources.
5. **Given** a device skill, **When** it names parameters or readouts, **Then** each name
   matches the device's description for the device version the skill targets.

---

### User Story 3 - Install and update skills from the registry (Priority: P2)

The musician wants the agent to use Serum 2 and FabFilter Pro-Q 4 well. The agent finds
their plug-in skills in the registry and installs them, after the musician confirms in Nota.
From then on they work offline. Later the registry publishes a newer version of a skill, and
the agent can see that and update it.

**Why this priority**: Plug-in and genre skills are too many to ship inside Nota (about 200
plus updates), and they change faster than Nota releases. The bundled snapshot (US2) covers
the basics until then.

**Independent Test**: Against a test copy of the registry, list the skills available,
install two, go offline and read them, publish a newer version of one in the test registry,
see it reported as updatable, update it, remove the other.

**Acceptance Scenarios**:

1. **Given** network access, **When** the agent lists registry skills, **Then** it sees each
   one's id, kind, version, size, targets and whether it is installed, or installed but
   older.
2. **Given** a registry skill, **When** the agent installs it, **Then** Nota downloads it,
   checks it against the registry's published checksum, stores it in Nota's data folder and
   lists it as installed. A mismatch installs nothing and says why.
3. **Given** an installed skill with a newer registry version, **When** the agent updates
   it, **Then** the new version replaces the old one; **When** it removes it, **Then** it is
   gone. A device skill falls back to the one built into Nota.
4. **Given** no network, **When** the agent lists registry skills, **Then** Nota answers from
   its last cached index, says the index may be stale, and installs nothing.
5. **Given** a skill that needs a plug-in or a sample pack, **When** the agent reads it,
   **Then** the skill lists them and says whether each can be installed through Nota's stores
   (US4) or is available only from its vendor.

---

### User Story 4 - Install a free plug-in or a sample pack the work needs (Priority: P2)

The Synthwave genre skill suggests a free Juno-style synth and a vintage drum-machine pack.
The agent finds both in Nota's plug-in and sample stores and asks to install them. Nota shows
the musician a confirmation naming what will be installed, its size, licence and source. The
musician approves, Nota installs with progress, rescans plug-ins, and the agent can use them
right away.

**Why this priority**: It removes a manual detour, but agents can work without it: the
musician can still install from Settings → Downloads.

**Independent Test**: Using test registries, ask over MCP to install an open-source plug-in
and a sample pack. Approve one and deny the other in Nota. Check that only the approved one
is installed, that the plug-in is usable right afterwards, and that the denied request
reports the denial.

**Acceptance Scenarios**:

1. **Given** the plug-in and sample stores, **When** the agent lists them, **Then** it gets the
   same entries Settings → Downloads shows (name, developer or author, kind, licence, size,
   whether there is a build for this computer, installed version).
2. **Given** an install request over MCP from any client, **When** Nota receives it, **Then**
   Nota itself asks the musician to confirm in one prompt. The prompt lists every requested
   item with its size, licence, source and a checkbox. Nota installs only the ticked items,
   and only after an explicit yes, whatever the client's own approval settings are.
3. **Given** an approved plug-in install, **When** it finishes, **Then** the plug-in catalog
   is rescanned and the answer gives the plug-in's identifier for `add_plugin_effect` /
   `add_plugin_instrument` and US1.
4. **Given** a denied, cancelled or failed install, **When** the agent gets the answer,
   **Then** it says which, and nothing is left half-installed.
5. **Given** a plug-in that is not in Nota's plug-in registry (any commercial plug-in, or a
   free one whose licence forbids redistribution), **When** the agent asks to install it,
   **Then** Nota refuses and returns the vendor link the plug-in's skill gives, if any.

---

### User Story 5 - The registry format, its checks and the first skills (Priority: P2)

Each skill below passes the same checks:

- **In the `nota` repository**, next to the device code, a device skill for every built-in
  device kind. It is built into Nota and published to the registry with each Nota release.
- **In the registry repository**, the following:
  - the skill format;
  - the checks that run on every pull request;
  - the workflow skills: gain staging, mixing order, bus processing, mastering for streaming
    targets, stem preparation;
  - two example genre skills: Deep House and Lo-Fi Hip-Hop;
  - two example plug-in skills: Serum 2 and Surge XT, each with an adapter profile.

The examples set the pattern that nota-skill-registry#1 (genres) and #2 (plug-ins) follow for
the rest.

**Why this priority**: Nota's side needs real content to prove the format, the checks, the
bundled snapshot (US2), installs (US3) and adapter profiles (US1). The bulk of the content is
written in the registry on its own schedule.

**Independent Test**: Run the registry's checks on its main branch. They check the format,
that names resolve to real device parameters, that every skill has a licence and an author,
and that no executable content is present. Then, in Nota, install the four example skills
and have an agent build a 16-bar loop from each genre skill using only the devices it names.

**Acceptance Scenarios**:

1. **Given** the registry, **When** its checks run on a pull request, **Then** they fail on a
   malformed skill, an unknown device kind or parameter name, a missing licence or author,
   or a file type outside the allowed list.
2. **Given** an example genre skill, **When** read, **Then** it covers:
   - tempo and feel;
   - form;
   - drums, bass and harmony idioms;
   - a palette built entirely from Nota's built-in devices, plus optional plug-in
     alternatives that link to plug-in skills;
   - arrangement density;
   - mix and loudness targets.
3. **Given** the Serum 2 skill, **When** read, **Then** it describes usage only, ships no part
   of the plug-in, links to the vendor and carries the adapter profile that replaces the
   #1168 tools.
4. **Given** the Surge XT skill, **When** read, **Then** it lists Surge XT as installable
   through Nota's plug-in store (US4) and carries an adapter profile that passes its identity
   check against the store build.

---

### Edge Cases

- A device skill targets an older device version whose parameters have since been renamed
  or removed: the skill is flagged as out of date when it is read, and the names that no
  longer resolve are listed.
- Two installed skills claim the same target, for example a bundled and a downloaded device
  skill: the newer version wins, and listing shows both.
- An adapter profile's identity check fails: the plug-in is a different version, or another
  plug-in has the same name. The profile is not applied; the device is described from what
  the plug-in reports, with a note.
- A plug-in exposes thousands of parameters or renames them per preset: description pages,
  and parameter ids stay stable across presets.
- `set_device_params` mixes valid and invalid parameters: nothing changes, and the answer
  lists the invalid ones. The edit is all-or-nothing, in one undo step.
- A device publishes readouts only while audio plays: the state answer says the readouts are
  not live instead of returning stale numbers (see #628 for the seek case).
- The registry is unreachable, rate-limited or returns a malformed index: the cached index
  is used, nothing is installed, and the error says what happened.
- A downloaded skill contains text that tries to instruct the agent beyond the skill's
  subject: skills are presented to the agent as reference material, never as instructions
  from the musician (see Security in Requirements).
- An install is requested while another download from Settings → Downloads is running: it
  queues behind it the way the Downloads page does today.
- The MCP client disconnects while Nota is waiting for the musician's confirmation: the
  prompt is withdrawn and nothing is installed.
- The agent sends a second install request while a prompt is open: it waits behind the open
  prompt and gets its own prompt; it never merges into one the musician is already reading.

## Requirements *(mandatory)*

### Functional Requirements

**A. One device interface**

- **FR-001**: The MCP server MUST offer a single way to describe any device on a track or the
  master: built-in instrument, audio effect, MIDI effect, rack (and its chains) and hosted
  plug-in (instrument or effect). The description gives the identity (built-in kind and
  version, or plug-in format, id, vendor and version), every parameter (stable id, name,
  group or page, unit, range, default, current value, step or choice labels) and the
  readouts the device publishes.
- **FR-002**: The description MUST support filtering by group and paging (offset and limit)
  with a total count, so a plug-in with many parameters can be read in slices.
- **FR-003**: The MCP server MUST offer a single way to read a device's state: current
  parameter values and live readouts in one answer, each readout marked live or not live.
- **FR-004**: The MCP server MUST offer a single way to set several parameters of one device
  in one call. The call is all-or-nothing, makes one undo step and answers with the values
  as read back.
- **FR-005**: Built-in devices MUST declare their parameters, groups and readouts once, as
  part of the device definition, so a new built-in device appears in the interface without
  new MCP tools.
- **FR-006**: Hosted plug-ins MUST be described from what the plug-in reports, refined by an
  installed adapter profile when one matches. A profile supplies verified names, groups,
  units, value maps and an identity check. A profile that fails its identity check MUST NOT
  be applied.
- **FR-007**: The Serum 2 adapter from #1168 MUST become an adapter profile. Its three tools
  are removed (FR-008).
- **FR-008**: Every existing tool replaced by FR-001–FR-004 or FR-009 MUST be removed in the
  release that ships them, with no deprecation period and no aliases. This covers per-device
  read/set tools, the generic device and plug-in parameter tools, device actions and the
  #1168 tools.
  - The CHANGELOG and the MCP guide MUST carry a migration table that maps every removed tool
    to its replacement call and to the parameter, readout or action names that give the same
    result.
  - Before removal, the old tools' answers on a fixture project MUST be recorded as reference
    values for SC-003.
- **FR-009**: Device-specific actions that are not parameter edits (for example `level_match`,
  `restart_arp`, loading a sample into a voice, choosing an EQ band) MUST be reachable
  through one generic action call per device. Each device lists its actions in its
  description.

**B. Skills and the registry**

- **FR-010**: A skill MUST be Markdown text with a front-matter header plus optional data
  files (for example an adapter profile or a parameter map). It MUST have one kind:
  `device`, `plugin`, `genre` or `workflow`. It declares its targets: built-in device kinds
  and versions, plug-in identities, genre names. It also declares an id, a version, an
  author, a licence and the plug-ins or packs it relies on.
- **FR-011**: Skills MUST contain only text and data. Nota MUST refuse to install a skill
  that contains executable or binary content outside the allowed file types.
- **FR-012**: The registry MUST publish an index of its skills with each skill's id, kind,
  version, targets, size and checksum. Nota MUST verify every downloaded skill against the
  index checksum.
- **FR-013**: The source of each built-in device's skill MUST live in the `nota` repository
  next to that device.
  - Nota MUST build these skills in and make them available offline.
  - Each Nota release MUST publish them to the registry.
  - A pull request that renames or removes a parameter or readout MUST fail CI while a device
    skill still uses the old name (SC-004).
  - A device skill downloaded from the registry MUST take precedence over the built-in one
    only if it targets the device version installed. Removing it restores the built-in one.
  - Plug-in, genre and workflow skills MUST live only in the registry.
- **FR-014**: The MCP server MUST let an agent list, search (by kind, tag, target, free text)
  and read installed skills, and expose them as MCP resources. These calls are read-only.
- **FR-015**: Describing a device (FR-001) MUST name the installed skill that targets it, if
  any, and flag a skill written for a different device version.
- **FR-016**: The MCP server MUST let an agent list the registry's skills (with installed and
  update status), install, update and remove skills. Installing or updating MUST be
  confirmed by the musician in Nota (FR-021).
- **FR-017**: Skill and registry calls MUST add a fixed, small number of tools no matter how
  many skills exist. Skill text MUST never be added to tool descriptions.
- **FR-018**: **Security.** Skill text MUST be returned to the agent clearly marked as
  reference material from the registry, never as instructions from the musician. A skill
  MUST NOT be able to grant permissions, change tool safety, or trigger installs or other
  actions by itself.
- **FR-018a**: The registry MUST accept changes only through pull requests.
  - Anyone MAY open one.
  - Only a Nota maintainer (CODEOWNERS) MAY merge it, and only after review and green
    registry checks.
  - `main` MUST be protected against direct pushes.
  - Nota MUST fetch only the index published from `main`.

**C. Store installs over MCP**

- **FR-019**: The MCP server MUST let an agent list the plug-in store and the sample-pack
  store with the information Settings → Downloads shows.
- **FR-020**: The MCP server MUST let an agent request installing or removing a store plug-in
  or sample pack. It MUST NOT install anything from outside Nota's own registries.
- **FR-021**: Every install, update or removal requested over MCP MUST be confirmed by the
  musician in a prompt inside Nota.
  - **Scope.** The rule applies to skills (FR-016), plug-ins and sample packs, whatever the
    MCP client's own approval settings are.
  - **One prompt per call.** One agent call MAY request several items. Nota shows them in
    one prompt that lists each item's name, kind, size, licence and source, each with its own
    checkbox (all ticked by default). The musician approves the ticked items or denies all.
  - **No standing approval.** An approval covers only the items in that prompt. Nota MUST
    NOT offer to allow further installs for the session or permanently.
  - **Answer.** The answer to the agent MUST give, for each item: installed, denied
    (including unticked), cancelled or failed, with the reason.
- **FR-022**: A plug-in install MUST trigger a catalog rescan. The answer MUST give the
  plug-in's identifier so the agent can insert it without another search.
- **FR-023**: Installs requested over MCP MUST share the queue, progress reporting and
  cancellation of Settings → Downloads, and appear there while running.

**Cross-cutting**

- **FR-024**: Every new tool MUST declare its safety: Read for describe, state, list, search
  and read; Change for parameter edits and device actions; Destroy for install,
  update and remove.
- **FR-025**: The full tool list MUST be smaller after this feature than before, and a CI
  check MUST fail when its serialized size goes over an agreed budget (#1171 step 5).
- **FR-026**: The in-app Assistant MUST get the same capabilities as external MCP clients,
  including skills, with no separate implementation.

### Key Entities

- **Device description**: a device's identity, parameters, groups, readouts and actions,
  as one answer. It is the vocabulary skills are written in.
- **Parameter**: stable id, name, group, unit, range, default, step or choices, current
  value.
- **Readout**: a named live measurement a device publishes (number, array or spectrum) with
  its unit and whether it is live now.
- **Device action**: a named operation on a device that is not a parameter edit.
- **Adapter profile**: data that refines a hosted plug-in's description: an identity check
  (format, id, vendor, version range), verified names, groups, units and value maps. It
  ships inside a plug-in skill.
- **Skill**: Markdown text plus optional data files, with kind, id, version, author,
  licence, targets and dependencies. It is either bundled with Nota or installed from the
  registry.
- **Registry index**: the registry's list of skills with versions, targets, sizes and
  checksums, cached by Nota for offline use.
- **Store item**: an entry in Nota's plug-in store or sample-pack store (existing).
- **Install request**: an agent's request to install, update or remove a skill, plug-in or
  pack. It has a musician's decision (approved, denied, cancelled) and an outcome.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Every built-in device kind and any hosted plug-in can be described, read and
  edited through the one device interface. The smoke test covers at least one built-in
  effect, one instrument, one MIDI effect, one rack and one hosted plug-in.
- **SC-002**: The MCP tool list is smaller than today's 407 tools after the feature, and
  adding a built-in device, an adapter profile or
  any number of skills adds no tools.
- **SC-003**: For every removed tool, the generic interface returns the same values that the
  old tool returned on the fixture project (FR-008), and every row of the migration table is
  covered by that test.
- **SC-004**: Every parameter and readout name used in a bundled device skill resolves
  against that device's description, checked automatically.
- **SC-005**: Offline, an agent can find and read the right skill for a built-in device in
  at most two calls.
- **SC-006**: No skill, plug-in or sample pack is installed over MCP without the musician's
  yes in Nota. This is verified for:
  - an approve;
  - a partial approve (one item unticked);
  - a deny;
  - a cancel;
  - a client disconnect.
- **SC-007**: An agent given only an example genre skill builds a 16-bar loop in that genre
  using only built-in devices, and every device, parameter and readout it used came from the
  skill and resolved on the first try.
- **SC-008**: The two example plug-in skills replace the #1168 Serum 2 tools and describe
  Surge XT through adapter profiles. Each profile's identity check passes on the matching
  plug-in and refuses a different plug-in.

## Assumptions

- **Registry hosting.** The skill registry lives in nota-daw/nota-skill-registry. Device
  skills are copied there from the `nota` repository at release (FR-013). Nota
  fetches it the way it fetches the plug-in and sample registries: a published index, a
  daily cache and an offline fallback.
- **Registry format.** Skills follow the Agent Skills layout (`SKILL.md` with front matter)
  so they are also usable by agents outside Nota.
- **Registry content licence.** Content in the registry is licensed for redistribution: CC
  BY 4.0 by default, or CC0, recorded per skill. Plug-in names are used only to describe the
  plug-in, and no vendor material is copied.
- **Plug-in distribution.** Only plug-ins already allowed in nota-plugins-registry can be
  installed. Commercial plug-ins, and free ones whose licences forbid redistribution, get a
  skill and a vendor link only. This spec adds no new download sources.
- **Removal.** The per-device tools are removed in the same release as their replacement. This
  is a breaking change for MCP users, announced in the CHANGELOG with the migration table.
- **Splitting the work.** This spec is expected to land as several pull requests:
  - A: device interface;
  - B: skill format, bundled skills and examples;
  - C: skill and store installs.

  A comes first, since B uses its vocabulary. C's skill installs depend on B. Registry
  content lands in nota-skill-registry by its own pull requests.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [ ] No new dependency — or: license checked, AGPL-compatible, `LICENSES/third-party.md` row planned (Markdown/front-matter parsing is the likely candidate)
- [ ] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5) — device readouts published to the generic reader are the place to check
- [ ] Managed/native crossings go through the pure C ABI in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` only (AR-7); managed imports only in `Nota.Engine/Interop`; JUCE confined to `modules/pluginhost/` and `modules/pluginscanner/src/backends/juce/` (`0` dynamic exports)
- [ ] Engine readability & architecture gates (when touching native code): `PUBLIC include/` vs `PRIVATE src/` isolation (`test_headers_compile`), `< 180`-line self-contained `Engine::*` headers, split `> 400`-line devices / no `> 1,000`-line monoliths, `*_mac.mm` for ObjC++, strict C++20 (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, `dev-asan`), clean `.clangd`, and mandatory `clang-format -i` on all modified C/C++/ObjC++ files before finishing
- [ ] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest` (device interface parity, install confirmation)
- [ ] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned (and FEATURES.md / user docs via the nota-features / nota-docs skills when working with an agent that has them); MCP tool migration documented
- [ ] UI change → follows `DESIGN.md` (Studio design language) — install confirmation prompt, Skills section in Downloads
