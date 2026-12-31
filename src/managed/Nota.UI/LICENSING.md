# Licence of Nota.UI

Nota.UI is under **AGPL-3.0-only**, like the rest of Nota. The plan is to offer the library under MIT, so that apps with other licences can use it. That needs the consent of everyone whose work is in it ([spec](../../../specs/157-nota-ui/spec.md), FR-025 and FR-026).

**No version is published until** every author below has agreed in writing, or a maintainer has decided otherwise and written it here.

## Authors and their answers

Nobody has been asked yet.

| Author | Agreed to MIT | Where |
|---|---|---|
| Egor Khindikaynen | Not asked | |
| Chris Laupama | Not asked | |
| rafi612 | Not asked | |
| vv7r | Not asked | |
| ret_xed | Not asked | |
| Asish | Not asked | |
| IllusionDX | Not asked | |
| diverdm | Not asked | |

The list has everyone with a commit to a file that is now in `Nota.UI` or `Nota.UI.Core`, under its earlier names too, as of 2026-12-30. Some of their work may no longer be in the files. Make the list again before the first package:

```bash
for f in $(git ls-files src/managed/Nota.UI src/managed/Nota.UI.Core | grep -E '\.(cs|axaml|json)$'); do
  git log --follow --format='%an' -- "$f" | sort -u
done | sort | uniq -c | sort -rn
```

Work by someone who does not agree is replaced or left out before the library moves to MIT.

## Fonts

Geist and Geist Mono are under the SIL Open Font License 1.1 and stay under it.
