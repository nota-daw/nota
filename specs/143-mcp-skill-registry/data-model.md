# Data model: MCP device interface, skill registry and store installs

**Spec**: [spec.md](spec.md) Key Entities · **Contracts**: [contracts/](contracts/)

All types are managed (C#). Nothing crosses the C ABI, and no project file format changes.

## Part A — devices

### `DeviceAddress` (`Nota.Mcp/Devices/DeviceAddress.cs`)

| Field | Type | Rule |
|---|---|---|
| `Track` | `int?` | null means master. Must name an available track |
| `Chain` | `DeviceChainKind` (`Audio`, `Midi`, `Instrument`) | |
| `Index` | `int` | ≥ 0. Ignored for `Instrument` |
| `Rack` | `RackSlot?` (`Chain` int ≥ 0, `Kind` `DeviceChainKind`, `Slot` int ≥ 0) | Only when the outer device is a rack |

Resolved by `DeviceResolver` to a `ResolvedDevice`.

### `ResolvedDevice`

| Field | Type | Meaning |
|---|---|---|
| `Address` | `DeviceAddress` | As requested |
| `Identity` | `DeviceIdentity` | `Family`, `Kind` (int?, built-in), `Name`, `Version`, `Plugin` (`PluginIdentity?`: Id, Name, Vendor, Format, Version) |
| `Target` | `DeviceEditTarget` | Raw parameters, bypass. Identity-checked on every access |
| `Profile` | `DeviceProfile?` | Chosen from the registry by `(Family, Kind)`; null for plug-ins and for unprofiled kinds |
| `Adapter` | `AdapterProfile?` | Plug-ins only, when the identity check passes |

### `DeviceProfile` (`Nota.Mcp/Devices/DeviceProfile.cs`)

This is built by `DeviceProfiles` from the attributed methods on the tool classes (research R1).

| Member | Meaning |
|---|---|
| `Family`, `Kind`, `Name`, `Slug` | Registration key and the skill folder name |
| `Version` | Bumped when values, parts, readouts or actions change meaning |
| `Values` | `ValueSpec[]`, from the setter's parameters (R2) |
| `Parts` | `PartSpec[]` (`Name`, `Count`, `ValueSpec[]`) |
| `Readouts` | `ReadoutSpec[]` (`Name`, `JsonType`, `Live`), from the reader record's properties |
| `Actions` | `ActionSpec[]` (`Name`, `Description`, `ArgSpec[]`) |
| `Read(address)` | Invokes the `[ProfileRead]` method, the body of the removed `read_X` / `get_X` |
| `Set(address, values)` | Invokes the `[ProfileSet]` method with JSON values bound to its parameters by name |
| `SetPart(address, part, index, values)` | Invokes the `[ProfilePart]` method |
| `Run(address, action, args)` | Invokes the `[ProfileAction]` method |

The methods are bound to their tool-class instance, which is resolved from the MCP service
provider the way the server builds tools. The address is passed as the method's `trackId`
and `deviceIndex` / `index` parameters. Profiles apply only to top-level devices; a device
inside a rack chain is described from raw parameters.

**Validation.** `Set` and `SetPart` validate every entry before any write (FR-004). Unknown
names, wrong JSON types and out-of-range values are collected into `DeviceEditError` (list of
`{ field, message }`).

**Registry.** `DeviceProfiles` is an OOP registry: profiles are classes registered by
`(Family, Kind)` at start-up from the assembly. There is no `switch` factory.

### `ValueSpec`, `ArgSpec`

| Field | Type |
|---|---|
| `Name` | string, unique within its owner |
| `JsonType` | `number`, `integer`, `boolean`, `string`, `number[]` |
| `Description` | string, from `[Description]` (units and range) |
| `Choices` | string[]? (enums) |

### `AdapterProfile` (`Nota.Mcp/Devices/AdapterProfile.cs`)

| Field | Meaning |
|---|---|
| `Identity` | `Format`, `Name`, `UidSuffix`, `Versions?`. Matched against the catalog id (R4) |
| `Controls` | `{ Id, Name, Category, Unit? }[]`. `Name` is unique within the profile |
| `Source` | `embedded:<file>` (part A) or `skill:<id>@<version>` (part C) |

States: *matched* → applied; *identity mismatch* → not applied, with a note; *control ambiguous*
(duplicate live id) → that control is unavailable, with a note.

## Part B — skills

### `Skill`

| Field | Type | Rule |
|---|---|---|
| `Id` | string | `^[a-z0-9][a-z0-9-]{1,62}$`, unique |
| `Kind` | `device` \| `plugin` \| `genre` \| `workflow` | |
| `Version` | semver | |
| `Title`, `Summary` | string | `Summary` ≤ 200 chars |
| `Author`, `License` | string | `License` ∈ {`CC-BY-4.0`, `CC0-1.0`} |
| `Tags` | string[] | |
| `Targets` | `SkillTargets` (`Device?{Kind, Version}`, `Plugin?{Format, Name, UidSuffix, Versions}`, `Genre?`) | Exactly one, matching `Kind`; none for `workflow` |
| `Requires` | `{ Plugins[], Packs[] }` | |
| `Origin` | `Builtin` \| `Installed` | |
| `Files` | `SkillFile[]` (`Name`, `Size`) | Allowed types and sizes (contracts/skill-format.md) |

**Precedence (FR-013).** For a device target, an installed skill wins over the built-in one only
if `Targets.Device.Version` equals the installed device profile's `Version`. Otherwise the
built-in skill is used and the installed one is listed as `outdated`.

### `SkillLibrary` (`Nota.Mcp/Skills/SkillLibrary.cs`)

This is the in-memory index of the built-in skills (embedded) and the installed ones
(`<data>/skills/`). It serves list, search and get. It reloads when the installed folder
changes.

## Part C — registry and installs

### `RegistrySkill`

The index entry ([contracts/skill-format.md](contracts/skill-format.md)): `Id`, `Kind`,
`Version`, `Title`, `Summary`, `Tags`, `Targets`, `Requires`, `License`, `Author`, `Url`,
`Size`, `Sha256`.

### `InstalledSkill` (`<data>/skills/installed.json`)

`Id`, `Version`, `Sha256`, `InstalledAt`.

### `InstallItem` and `InstallOutcome`

These are defined in [contracts/skill-tools.md](contracts/skill-tools.md). The lifecycle of an
`InstallItem`:

```text
requested → (prompt) → approved → queued → downloading → verifying → installed
                     ↘ denied                                  ↘ failed (reason)
           (disconnect/close) → cancelled
```
