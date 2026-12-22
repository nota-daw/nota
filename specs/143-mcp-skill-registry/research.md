# Research: MCP device interface, skill registry and store installs

**Spec**: [spec.md](spec.md) · **Plan**: [plan.md](plan.md) · **Date**: 2026-12-21

Measured on `develop` at `6e938074`.

## R1. What the per-device tools actually do

**Finding.** The 78 tools in the removal set ([contracts/migration.md](contracts/migration.md))
come in three shapes.

- **Generic parameter tools.** Ten of them address a device by family and read or write raw
  engine parameters by index: `get_device_params`, `set_device_param`, `get_plugin_params`,
  `set_plugin_param`, `get_instrument_params`, `set_instrument_param(_by_id)`,
  `get_midi_fx_params`, `set_midi_fx_param`, and the rack chain pairs. The engine already
  gives everything they need through `AudioEffect`, `Track.Instruments`, `PluginHost` and
  `DeviceEditTarget`: count, name, min, max, default, value, and for plug-ins id, text, steps
  and step text.
- **Readers in units** (`read_<device>`, `get_<midi fx>`). Each one reads normalized
  parameters, the device's scope array (`Scope(...)`) and its text ids 0/1, then returns a
  typed C# record (`PhaserReading`, `Eq8Reading`, `ArpState`, …) whose fields are named and
  unit-bearing.
- **Setters in units** (`set_<device>`, `set_<device>_band`, `set_forge_stage`, `set_arp_step`,
  …). Each takes optional, named, unit-bearing arguments (`centerHz`, `mixPercent`,
  `waveform`), converts each to normalized values with per-device code (`ForgeSet`, curve
  maps, enum tables), applies it as a hand edit and returns the reader's record. Some take a
  **part index** first (`band`, `stage`, `step`, `slot`, `note`, `lane`).

**Decision.** The unified interface **re-hosts this code instead of rewriting it**.

- **Profiles in place.** Each reader and setter keeps its body and its place. Its
  `[McpServerTool]` attribute is replaced by a *profile attribute* naming the device kind and
  role: `[ProfileRead]`, `[ProfileSet]`, `[ProfilePart("band", 8)]`, `[ProfileAction("match")]`.
- **Registry.** `DeviceProfiles` finds these methods by reflection and builds one profile per
  `(family, kind)`. The four generic tools call through it.
- **Parity.** Parity (SC-003) then holds by construction, and the fixture comparison only
  guards the plumbing.
- **All or nothing.** The old setters validate field by field and can stop halfway. The generic
  setter first validates names and JSON types against the setter's signature, then snapshots
  every raw parameter of the device. If the setter throws, it restores the snapshot inside the
  same undo group, so nothing changes (FR-004).

**Rationale.** About 4,000 lines of unit mapping in `DeviceTools.cs`, `MidiFxTools.cs` and
`InstrumentTools.cs` already encode the right musical units, and existing smoke tests cover
them. A data-only re-description (curves and units in tables) would be cleaner. It would also
be a full rewrite with new bugs, for no user-visible gain.

**Alternatives considered.**
- *Declare units in the native engine (C ABI metadata per parameter).* This is the right long
  term direction, but it touches every built-in device in C++ and the ABI. Out of scope.
- *Keep the per-device tools and add the generic ones beside them.* The spec rules this out
  (FR-008, Q4).

## R2. Describing a profile without hand-written schemas

**Decision.** A device profile declares:

- `Kind` and family (instrument, audio effect or MIDI effect), plus a version;
- **values**, the unit-bearing settable fields. They are derived by reflection from the
  setter's parameters: name, CLR type to JSON type, `[Description]` text as the unit and
  range note, enum choices from the setter's validation table where it has one.
- **parts**, which are indexed sub-objects: `band` (EQ-8 ×8, Dynamic EQ ×8), `stage` (Forge
  ×4), `step` (Arp ×32), `lane` (Arp), `slot` (Chord shift ×6), `note` (Scale ×12). Each
  part has a count and its own values, derived from its setter in the same way.
- **readouts**, the reader record's properties (name, JSON type). Readouts are live when
  the track is processing audio. Each profile marks which properties are live meters and
  which are settings echoed back.
- **actions**, named device commands with their engine id and argument meaning, moved from
  `DeviceGuides` text and from tools such as `level_match` and `restart_arp`.

Devices without a profile (any built-in kind not yet profiled, and every hosted plug-in) are
described from raw engine parameters only: index, name, range, default, value. Plug-ins add
id, display text, steps and step texts, and adapter-profile categories (R4).

**Rationale.** The reflection keeps one source of truth: the setter's signature is both the
code and the description. Adding a built-in device means adding a profile class, not a tool
(FR-005, SC-002).

## R3. Addressing a device

**Finding.** Tools address devices in four incompatible ways today:

- `(trackId, deviceIndex)` for audio effects;
- `(trackId, index)` for MIDI effects;
- `(trackId)` for the instrument;
- `(trackId, deviceIndex = -1)` for a plug-in instrument;
- rack chains as `(trackId, chain[, index])` or `(trackId, midiIndex, chain, device)`.

The engine's `DeviceEditTarget` already binds any of them, including rack chain slots through
`EffectRack`, `InstrumentRack` and `MidiEffectRack.GetChain*Target`, and checks identity on
every access.

**Decision.** One `device` argument object, `{ track, chain: "audio" | "midi" | "instrument",
index, rack? }`:

- `track` is a track id, or `"master"`.
- `index` is ignored for `"instrument"`.
- `rack` is `{ chain, slot, kind: "audio" | "midi" | "instrument" }` and addresses a device
  inside the rack found at the outer address.

It resolves to a `DeviceEditTarget` for raw parameters, plus the existing track or device
accessors for profile code. The answer always echoes the resolved identity (built-in kind
or plug-in id), so an agent can tell when a slot now holds something else.

**Alternatives considered.** Opaque device handles. These are stable across reorders but
force an extra lookup on every call. The rest of the MCP surface uses track ids and indices,
so the device object follows it.

## R4. Adapter profiles

**Finding.** `PluginProfiles.cs` already has the right shape after #1168:
- an identity matcher on the catalog id;
- verified `(id, name, category)` controls;
- `Resolve`, which rejects duplicate or renamed ids.

It is compiled in and holds one profile (Serum 2.1.5).

**Decision.** Profiles become data: an `adapter.json` file inside a plug-in skill. It holds
an identity check (format, name, a vendor-UID suffix pattern, optional version range) and
controls (`id`, `name`, `category`, optional `unit` / value map). The compiled Serum profile
moves to `adapter.json` in the example Serum 2 skill. Until part B lands, profiles load from
an embedded resource folder. After that they load from installed plug-in skills, with the
bundled ones as fallback. Matching keeps today's rules: exact id pattern, duplicate ids
make a control ambiguous, and a failed identity check means no profile.

## R5. Skill format

**Decision.** The Agent Skills layout, so registry skills also work in other agents:

```text
<id>/
  SKILL.md         # front matter + Markdown body
  adapter.json     # plug-in skills only, optional
  *.md | *.json    # optional reference files
```

The front matter is a small YAML subset (scalars, string lists, one nested map for
`targets`), parsed by a hand-written reader of about 120 lines. **No new dependency.** The
fields are in [contracts/skill-format.md](contracts/skill-format.md).

Allowed file types: `.md`, `.json`, `.txt`. Anything else, a symlink, or a file over 256 KB
fails validation (FR-011).

**Alternatives considered.** A YAML library (YamlDotNet, MIT) would need a licence row and
a dependency for about 10 fields. A JSON manifest would break compatibility with the Agent
Skills format.

## R6. Where device skills live and how they are checked

**Decision.** Following the clarification Q1, each built-in device skill sits next to its
profile:

```text
src/managed/Nota.Mcp/Devices/Skills/<slug>/SKILL.md   # slug = the profile's slug, e.g. nota-phaser
```

The skills are embedded into `Nota.Mcp.dll` (`EmbeddedResource`). A smoke test,
`DeviceSkillNameTests`, parses every embedded device skill. It checks that each name in
backticks that the skill declares as a value, part, readout or action resolves against the
profile's description, and it fails the build when one does not (SC-004).

When a release is published, the `publish-skills` workflow runs
`scripts/publish-device-skills.py`, which copies `Devices/Skills/*/` into the registry under
`devices/`, and opens a pull request there from `nota-release/<version>`. Only skills that
changed are copied: a published archive is never replaced, so a changed skill needs a new
`version:`. Each skill gets a `profile.json` with the names its device has, from
`Devices/Profiles/<slug>.json`. A smoke test keeps those files equal to the devices;
`Nota.SmokeTest --device-profiles` rewrites them.

`DeviceGuides` (`nota://devices/{kind}`) is retired: its text moves into the device skills,
and the resource URI becomes `nota://skills/{id}`.

## R7. Registry index and fetching

**Finding.** `Nota.Infrastructure/PluginStore` already has everything else needed:
- `RegistryClient`, which fetches an index from GitHub Pages, caches it for a day with an
  offline fallback, and downloads with a size and sha256 check;
- an archive unpacker;
- the same pattern in `SampleStore`.

**Decision.** `SkillStore` reuses `RegistryClient`.

- **Index.** It is served from `https://nota-daw.github.io/nota-skill-registry/index.json`,
  overridable through `NOTA_SKILL_REGISTRY` like the other stores. The index is built by the
  registry's CI from `main` only. That satisfies FR-018a: Pages deploys from protected
  `main`.
- **Packaging.** Each skill version is a `.zip` release asset with its size and sha256 pinned
  in the index.
- **Install location.** Skills install to `<data>/skills/<id>/`. Unpacking reuses
  `ArchiveUnpacker` with the R5 allow-list.

## R8. Confirmation inside Nota

**Finding.** Two confirmation paths exist today:
- the in-app Assistant asks through `IConversationHost.AskConfirmationAsync`, using a
  confirmation card with Allow / Allow for request / Deny;
- external MCP clients get only `destructiveHint` and can ignore it.

Downloads go through `DownloadJobs.Shared`, which queues, reports progress and can be
cancelled.

**Decision.** A new port, `IInstallApproval`, sits in `Nota.Mcp/Abstractions.cs` and is
implemented in `Nota.App`.

- **Prompt.** It shows one modal prompt per call, with a checkbox list of items: name, kind,
  size, licence, source. It returns the ticked subset, or nothing on Deny, Cancel, a window
  close, or client disconnect (the request's `CancellationToken`).
- **Queueing.** A second request queues behind an open prompt (Q3).
- **Assistant.** Its own confirmation card is skipped for these tools, so the user is not
  asked twice. The tool asks through the port instead, the same for every client.
- **Installing.** Approved items go to `DownloadJobs.Shared`, so they appear in Settings →
  Downloads.
- **No window.** When Nota runs without one (headless smoke runs), the port denies.

## R9. Tool-list budget

**Finding.** `tools/list` has never been measured. #1171 estimated about 51 KB of
descriptions at roughly 260 tools, and there are 407 tools today.

**Decision.** `McpToolListBudgetTests` serializes the server's tool list through the same
`McpServerTool.Create` path `ToolCatalog` uses. It records the size, and it fails if the size
grows past the budget.

- **Budget.** It is set to the measured size after part A, minus nothing, plus 2 %
  headroom. Each later part may only lower it.
- **Tool count.** SC-002 is checked by the same test: count < 407.

## R10. Splitting into pull requests

**Decision.** The change lands in four pull requests to `develop`, each green on
`scripts/build*.sh`:

| PR | Content | Depends on |
|----|---------|------------|
| **A** | The device interface (`describe_device`, `get_device_state`, `set_device_params`, `run_device_action`); profiles for every kind in the removal set; raw fallback for the rest and for plug-ins; adapter profiles as data (embedded); removal of the 78 tools; migration table; tool-list budget | — |
| **B** | The skill model and parser; embedded device skill folders; `list_skills`, `search_skills`, `get_skill`; `nota://skills/{id}` resources; `describe_device` names the skill; the device-skill name check; `DeviceGuides` retired | A |
| **C** | `SkillStore` and the registry client; `list_downloads`, `install_downloads`, `remove_downloads` over skills, plug-ins and packs; `IInstallApproval` and its prompt; adapter profiles from installed plug-in skills | B |
| **Registry** | In nota-skill-registry: the format, the checks, the index build on Pages, the workflow skills, and the four example skills | B (format) |

Each PR updates CHANGELOG, FEATURES.md and the docs for its part.
