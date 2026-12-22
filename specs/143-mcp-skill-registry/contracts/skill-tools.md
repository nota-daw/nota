# Contract: skill and store tools (parts B and C)

**Spec**: FR-014–FR-017, FR-019–FR-023 · **Research**: R7, R8

## Part B — installed skills

### `list_skills` — Read

**Input**: `kind?` (`device` | `plugin` | `genre` | `workflow`).

**Output**: `[{ id, kind, title, summary, tags, version, origin: "builtin" | "installed", targets }]`.

### `search_skills` — Read

**Input**: `query?` (free text), `kind?`, `tag?`, `deviceKind?` (int) with `deviceFamily?`
(audio, midi or instrument; kinds repeat across families), `pluginId?` (catalog id), `genre?`,
`limit?` (1..50, default 10).

**Output**: the same entries as `list_skills`, ranked. Ranking is an exact target match first,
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

All install, update and remove tools ask through `IInstallApproval` (one prompt per call) before
doing anything (FR-021).

### `list_registry_skills` — Read

**Input**: `kind?`, `refresh?` (bool).

**Output**: `{ stale: bool, fetched: time, skills: [{ id, kind, title, version, size, targets,
installed: version | null, update: bool }] }`.

### `install_skills` — Destroy

**Input**: `ids` (1..20 skill ids), `update?` (bool: also update the ones already installed).

**Output**: `[{ id, outcome: "installed" | "updated" | "denied" | "cancelled" | "failed", reason? }]`.

### `remove_skills` — Destroy

**Input**: `ids`.

**Output**: the same shape. Removing a downloaded device skill restores the built-in one (FR-013).

### `list_store_items` — Read

**Input**: `store` (`plugins` | `packs`), `query?`, `refresh?`.

**Output**: the entries Settings → Downloads shows:
- `{ id, name, developer, kind, license, size, platformBuild: bool, installed: version | null,
  notes }`;
- for packs, `developer` is the author and `credit` is added.

### `install_store_items` — Destroy

**Input**: `store`, `ids` (1..10).

**Output**: `[{ id, outcome, reason?, pluginIds?: [catalog ids] }]`.
- `pluginIds` is filled after the catalog rescan, for plug-in installs (FR-022).
- An id that is not in Nota's store answers `failed` with reason `not in Nota's store`. If an
  installed plug-in skill names a vendor URL for that plug-in, the answer adds it as
  `vendorUrl` (US4 scenario 5).

### `remove_store_items` — Destroy

**Input**: `store`, `ids`.

**Output**: the same shape.

## `IInstallApproval` (port, `Nota.Mcp/Abstractions.cs`)

```csharp
public sealed record InstallItem(string Id, string Name, string Kind, long Size, string License, string Source, string Action);
public interface IInstallApproval
{
    /// <summary>One prompt for the items; returns the approved subset, empty on deny,
    /// cancel, close or <paramref name="ct"/>. Requests queue behind an open prompt.</summary>
    Task<IReadOnlyList<InstallItem>> AskAsync(IReadOnlyList<InstallItem> items, CancellationToken ct);
}
```

- `Action` is `install`, `update` or `remove`.
- The default implementation, used when no window is present, denies every request.
