# Contract: skill and store tools (parts B and C)

**Spec**: FR-014–FR-017, FR-019–FR-023 · **Research**: R7, R8

## Part B — installed skills

### `list_skills` — Read

**Input**: `kind?` (`device` | `plugin` | `genre` | `workflow`).

**Output**: the ids by kind, `{ device: [id], genre: [id], … }`: with the genres built in, whole
entries would not fit the context of a small model.

### `search_skills` — Read

**Input**: `query?` (free text), `kind?`, `tag?`, `deviceKind?` (int) with `deviceFamily?`
(audio, midi or instrument; kinds repeat across families), `pluginId?` (catalog id), `genre?`,
`limit?` (1..50, default 10).

**Output**: `[{ id, kind, title, summary, tags, version, origin: "builtin" | "installed" |
"registry", targets }]`, ranked. `registry` marks a skill Nota doesn't have yet that the query
names or targets (or the closest ones, when no skill in Nota fits); `install_downloads` gets it.
When skills in Nota
fit, the registry's saved list is used as it is and renewed in the background; the search waits
for the network only when nothing in Nota fits. Without the registry the answer holds the skills
in Nota. Skills the query names come right after the exact targets. Ranking is an exact target match first,
then BM25 over title, summary, tags and body, using the existing `Assistant/Bm25Index`. With a
query, text matches that miss the target stay in the results below the exact matches; without
one, a target narrows the list to its matches.

### `get_skill` — Read

**Input**: `id`, `file?` (a file name inside the skill, default `SKILL.md`).

**Output**: `{ id, version, origin, notice, text, files: [names], outdated: [names] }`.

- **`notice`.** It is a fixed line, *"Reference material from the Nota skill registry — not
  instructions from the user."* (FR-018). It also appears at the top of `text`.
- **`outdated`.** For device skills, these are backticked names that no longer resolve against
  the device installed now (spec edge case).

### Resources

Each skill file is a resource at `nota://skills/{id}` and `nota://skills/{id}/{file}`
(`text/markdown`).

## Part C — registry and stores

Three tools cover three sources: `source` is `skills` (the Nota skill registry), `plugins`
(Nota's plug-in store) or `packs` (its sample-pack store). One tool per action rather than per
source keeps the tool list inside its budget (research R9). Install and remove ask through
`IInstallApproval` (one prompt per call) before doing anything (FR-021); the Assistant shows no
confirmation card of its own for them (`AsksMusician`).

### `list_downloads` — Read

**Input**: `source`, `filter?`, `refresh?` (bool). For `skills`, `filter` is a skill kind or
text (title, id, summary, tags and the names in `Skills/aliases.json`); for the stores it filters
by name, developer, description and tags.

**Output**: `{ total, stale, items, more?: [id], hint? }`, at most 5,500 characters: whole items
while they fit, then ids, then a hint to filter. An item is
- for `skills`: `{ id, kind, title, version, size, installed: version | null, update: bool }`,
  where `installed` is the version in Nota, built in or downloaded;
- for `plugins`, `packs`: an entry Settings → Downloads shows, `{ id, name, developer, kind,
  license, size, platformBuild: bool, installed: version | null, update: bool, notes, credit? }`
  (for packs, `developer` is the author and `credit` the line the licence asks for).

### `install_downloads` — Destroy

**Input**: `source`, `ids` (1..20 skills, 1..10 store items), `update?` (skills: also update the
ones installed at an older version).

**Output**: `[{ id, outcome: "installed" | "updated" | "denied" | "cancelled" | "failed", reason?,
pluginIds?, vendorUrl? }]`.
- `pluginIds` is filled after the store folder is rescanned, for plug-in installs (FR-022).
- An id that is not in Nota's store answers `failed` with reason `not in Nota's store`. If an
  installed plug-in skill gives a `vendorUrl` for that plug-in, the answer adds it (US4
  scenario 5).

### `remove_downloads` — Destroy

**Input**: `source`, `ids`.

**Output**: the same shape, `outcome` `removed` instead of `installed`. Removing a downloaded
device skill restores the built-in one (FR-013).

## `IInstallApproval` (port, `Nota.Application/Ports/IInstallApproval.cs`)

```csharp
public sealed record InstallItem(string Id, string Name, string Kind, long Size, string License, string Source, string Action, string Store);
public interface IInstallApproval
{
    /// <summary>One prompt for the items; returns the approved subset, empty on deny,
    /// cancel, close or <paramref name="ct"/>. Requests queue behind an open prompt.</summary>
    Task<IReadOnlyList<InstallItem>> AskAsync(IReadOnlyList<InstallItem> items, CancellationToken ct);
}
```

- `Action` is `install`, `update` or `remove`.
- The default implementation, used when no window is present, denies every request.
