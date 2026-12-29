# Data model: Nota.UI

| Entity | Fields | Rules |
|---|---|---|
| Theme (`NotaColourTheme`) | id, name, kind, colour per token, corners, typefaces, source | Every token in the catalogue has a value; only listed tokens may be translucent |
| Accent (`AccentChoice`) | preset id, or custom colour | Custom colours are adjusted in lightness, or refused with a reason |
| Text (`UiText`) | key, English text | English in the library equals Nota's `en.json` for the same key |
| Showcase page | id, group, name, search words, examples | Ids are unique; a page has at least one example |
| Example | name, control type, states, code | Each public control has one; the code is the text shown |

Theme states: built-in → worn; a theme file → checked → worn, or refused with the current theme kept.
