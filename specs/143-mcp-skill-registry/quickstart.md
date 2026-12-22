# Quickstart: validating the device interface, skills and installs

**Spec**: [spec.md](spec.md) · **Contracts**: [contracts/](contracts/)

## Prerequisites

- A green build: `scripts/build-win.ps1` (Windows) or `scripts/build.sh` (macOS and Linux).
  Each runs the smoke test.
- For the plug-in checks, the Surge XT VST3, installed from Settings → Downloads or by the
  part C flow.

## Part A — one device interface

1. **Smoke test.** Run `scripts/build-win.ps1`. The new tests are:
   - `DeviceInterfaceTests`: describe, state, set and undo on Phaser, EQ-8 (a part), Arp, the
     Keys instrument, an instrument-rack chain device and the master; all-or-nothing on a mixed
     valid and invalid edit;
   - `DeviceParityTests`: every removed reader's fields against `get_device_state` on the
     fixture project, every row of [contracts/migration.md](contracts/migration.md);
   - `McpToolListBudgetTests`: fewer than 407 tools, and a size within budget.

   Expected result: all pass.
2. **By hand, over MCP.** Start Nota and connect an MCP client. Add Nota Phaser to a track, then:
   - `describe_device {track, chain:"audio", index:0}` lists `values` such as `centerHz` and
     readouts such as `firstNotchHz`;
   - `set_device_params` with `values: {centerHz: 800, mixPercent: 40}`, then one `undo`,
     restores both;
   - `set_device_params` with `values: {centerHz: 800, nope: 1}` changes nothing and names
     `nope`.
3. **Plug-in.** Insert Surge XT. `describe_device` with `limit: 20` returns 20 of `total`
   parameters with ids. Insert Serum 2, if available: the parameters carry the adapter
   categories (`oscillators`, `filters`, …).
4. **Removed tools.** `tools/list` has no `read_phaser`, `set_eq8_band`, `get_arp` or
   `set_plugin_param`. CHANGELOG `[Unreleased]` carries the migration table.

## Part B — skills

1. **Smoke test.** `SkillParserTests`, `SkillLibraryTests` and `DeviceSkillNameTests`. The last
   one fails if a device skill names a value, part, readout or action that its profile lacks.
2. **Offline.** Disconnect the network:
   - `list_skills {kind:"device"}` lists one skill per profiled kind;
   - `describe_device` on Phaser returns `skill: "nota-phaser"`;
   - `get_skill {id:"nota-phaser"}` starts with the reference-material notice.
3. **Name check.** Rename a value in a test profile. The build fails in `DeviceSkillNameTests`
   and names the skill and token.

## Part C — registry and installs

1. **Smoke test.** `SkillStoreTests` (against a local index via `NOTA_SKILL_REGISTRY`) and
   `InstallApprovalTests`. The approval tests use a scripted approval and cover approve,
   partial, deny, cancel and disconnect (SC-006).
2. **By hand.** With the test registry:
   - `install_downloads {source:"skills", ids:["serum-2","surge-xt"]}` opens one Nota prompt with two rows;
   - untick one and approve: only the ticked one is installed, and the answer says `denied`
     for the other;
   - `install_downloads {source:"plugins", ids:["surge-xt"]}` asks, installs, rescans and
     returns `pluginIds`;
   - `install_downloads {source:"plugins"}` with a commercial plug-in id answers `failed: not in Nota's store`.

## Registry

In nota-skill-registry, the `check` workflow passes on `main` and fails on a pull request
that adds a `.exe`, drops `license`, or names `centerHzz` in a device skill.
