# Contract: skill format and registry index (part B, registry)

**Spec**: FR-010–FR-013, FR-018, FR-018a · **Research**: [../research.md](../research.md) R5–R7

## Folder

```text
<id>/
  SKILL.md        required — front matter + Markdown body
  adapter.json    plug-in skills only, optional — the adapter profile (R4)
  <name>.md       optional reference files, linked from SKILL.md
  <name>.json     optional data files
```

- Allowed extensions: `.md`, `.json`, `.txt`.
- Limits: 256 KB per file, 1 MB per skill.
- No symlinks and no hidden files.

## `SKILL.md` front matter

```yaml
---
name: nota-phaser                 # id: lowercase, digits, hyphens; unique in the registry
description: How to get classic and modern phasing from Nota Phaser, and what to listen for.
kind: device                      # device | plugin | genre | workflow
version: 1.0.0                    # semver 2.0.0 of the skill (prerelease and +build allowed)
author: Nota contributors
license: CC-BY-4.0                # SPDX id: CC-BY-4.0 or CC0-1.0
tags: [modulation, phaser]
targets:
  device: { family: audio, kind: 24, version: 1 }   # kind: device; family audio | midi | instrument (default audio)
  # plugin: { format: VST3, name: "Serum 2", uid: "c441d38e", versions: ">=2.1" }   # kind: plugin
  #   optional in plugin: vendorUrl: "https://…"  — where the plug-in is bought or downloaded; install_downloads returns it for a plug-in Nota's store lacks
  # genre: deep-house                                                               # kind: genre
requires:                          # optional: what the skill relies on
  plugins: []                     # plug-in skill ids
  packs: []                       # sample-pack ids from nota-samples-registry
nota: ">=0.70"                     # optional: Nota versions the skill is written for
---
```

`name` and `description` follow the Agent Skills spec. The remaining keys are Nota's. Other
agents ignore them.

## Body conventions

- Device and plug-in skills name things in backticks as the device interface does:
  - `values` names (`centerHz`);
  - part names with an index (`band[3].gainDb`);
  - readout names (`firstNotchHz`);
  - action names (`restartLfo`);
  - plug-in control names from `adapter.json` (`Filter 1 Freq`).

  The name check (SC-004) resolves every backticked token that matches one of these shapes.
  A part's value may also be named on its own (`q`), and the device tools' argument names
  (`part`, `partIndex`, `values`, `raw`, `options`, `text`, `action`, `intArg`, `id`,
  `group`) always resolve. Tokens that do not match one of these shapes are ignored.
- Recommended sections:
  - device and plug-in skills: *What it is for*, *Signal flow*, *Parameters that matter*,
    *Recipes*, *Common mistakes*, *What to check*;
  - genre skills: *Tempo and feel*, *Form*, *Drums*, *Bass and harmony*, *Palette (built-in)*,
    *Plug-in alternatives*, *Arrangement*, *Mix and loudness targets*, *Common mistakes*.

## `adapter.json`

```json
{
  "identity": { "format": "VST3", "name": "Serum 2", "uidSuffix": "c441d38e", "versions": ">=2.1.5" },
  "controls": [ { "id": "2000003", "name": "Filter 1 Freq", "category": "filters" } ]
}
```

A plug-in matches when its catalog id is `<format>-<name>-<hex>-<uidSuffix>`, compared the way
`PluginProfiles.SerumInstrument` does today. Duplicate control ids in the live parameter list
make that control ambiguous. A mismatch applies no profile.

## Registry index (`index.json`, served from Pages, built from `main`)

```json
{
  "schema": 1,
  "generated": "2026-12-21T00:00:00Z",
  "skills": [
    { "id": "nota-phaser", "kind": "device", "version": "1.0.0", "title": "Nota Phaser",
      "summary": "…", "tags": ["modulation"], "targets": { "device": { "kind": 24, "version": 1 } },
      "requires": { "plugins": [], "packs": [] }, "license": "CC-BY-4.0", "author": "…",
      "url": "https://github.com/nota-daw/nota-skill-registry/releases/download/…/nota-phaser-1.0.0.zip",
      "size": 4096, "sha256": "…" }
  ]
}
```

## Registry rules (FR-018a)

- `main` is protected.
- Merging needs a CODEOWNERS (Nota maintainer) review and a green `check` workflow. The workflow
  validates the format, licence, author, allowed files and sizes, and resolves names for device
  and plug-in skills.
- Pages and release assets are built only by the workflow on `main`.
- Device skills under `devices/` are written only by the Nota release job (R6). Pull requests that
  edit them by hand are rejected by the check.
