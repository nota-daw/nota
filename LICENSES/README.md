# Licensing

Nota is licensed under [`AGPL-3.0-only`](AGPL-3.0-only.txt) (open source).

Every source file carries an SPDX identifier:

```
SPDX-License-Identifier: AGPL-3.0-only
```

## Why AGPL and not GPL

Nota hosts VST3 and AU plugins through [JUCE](https://juce.com), which is available
under **AGPLv3** (among other terms). JUCE is statically linked into
`nota_plugins` and `nota-scanworker`, so the combined build inherits AGPLv3 terms — including
the §13 network-use clause. Declaring GPL-3.0 while linking AGPL code would be a license
mismatch, so the whole project is AGPL.

The core audio engine stays deliberately JUCE-free (see `ARCHITECTURE.md`); JUCE is
confined to the plugin-hosting module.

## Files

| File | What it is |
|---|---|
| [`AGPL-3.0-only.txt`](AGPL-3.0-only.txt) | Full GNU AGPLv3 text (verbatim from the FSF) |
| [`GPL-3.0-only.txt`](GPL-3.0-only.txt) | Full GNU GPLv3 text — the license the Steinberg ASIO SDK is used under (Windows builds) |
| [`CC-BY-4.0.txt`](CC-BY-4.0.txt) | Full Creative Commons Attribution 4.0 International text — the license of the built-in skills |
| [`Apache-2.0.txt`](Apache-2.0.txt) | Full Apache License 2.0 text — the license of the Celemony ARA SDK |
| [`third-party.md`](third-party.md) | Register of every dependency and its license |
| [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md) | Copyright & attribution notices for bundled/linked third-party software |

The repository root also carries a copy of the AGPLv3 as `LICENSE`, so hosting platforms
detect the license correctly.

## Skills

The built-in device skills (`src/managed/Nota.Mcp/Devices/Skills/*/SKILL.md`) are reference
text, not code. Each declares `license: CC-BY-4.0` in its front matter and is licensed under
[`CC-BY-4.0`](CC-BY-4.0.txt), so the same files can be published to the skill registry
(nota-daw/nota-skill-registry), which accepts CC-BY-4.0 or CC0-1.0 only. The front matter
must open the file, so the skills carry no SPDX comment line; the `license` key states it.

The built-in genre and workflow skills (`src/managed/Nota.Mcp/Skills/Bundled/`) are copies of
the registry's, under the license and author each one's front matter states.
`scripts/update-bundled-skills.py` refreshes them.

## Contributions

Contributions are accepted under the same license — see `CONTRIBUTING.md`.
