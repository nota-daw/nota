# Research: Nota.UI

## Where the theme file rules live

**Decision**: `Nota.UI.Core`, without Avalonia. **Rationale**: `ThemeFile`, `ThemeFolder`, `SkinGeometry` and the accent maths are pure code used by Application, Presentation, MCP and the smoke test. **Rejected**: keeping them in Application (the library would depend on Nota); a copy in the library.

## Namespace

**Decision**: everything in both assemblies is in `Nota.UI`. Nota's projects import it with one global using. **Rationale**: about 350 files use these types; only the declarations change.

## Internal types that Nota still uses

**Decision**: helpers that are not for other apps stay `internal`, and the library names `Nota.App` and its tests as friends. **Rationale**: FR-012 keeps the public surface small, and Nota does not need edits at every call site.

## Theme switching

**Decision**: the library owns wearing a theme: brushes, shadows, corners, typeface, repaint. Its public entry is `NotaTheme`, a style collection an app adds after `FluentTheme`. Nota's `NotaThemeService` keeps what is Nota's own (stored choice, follow system, looks, try-on) and calls the same code. **Rationale**: one implementation, and the classic look still reaches moved controls because it only changes the colours, corners and values typeface that the library wears.

## Texts

**Decision**: `UiText` in Core returns the library's English text, or what the app's own lookup gives for that key. Nota points it at `Loc`. A smoke test compares the library's English with Nota's `en.json`. **Rejected**: referencing Nota's translation table.

## Automation marks

**Decision**: a control calls `ControlMark.Draw` last in its own drawing. By default nothing is drawn; Nota sets the painter to `AutomationMarker`. The state property stays in Nota. **Rejected**: an adorner, which would add a visual to each of hundreds of knobs.

## Windows and single views

**Decision**: code that walks open windows asks one helper for the app's roots. On desktop it returns the windows as today; in a browser or on a phone, the main view. **Rationale**: theme and text size must switch there too.

## Coverage check

**Decision**: reflection over public, non-abstract `Control` types in `Nota.UI`, compared with the types each example declares; the test also opens each page in each theme without a window system. **Rationale**: a new control cannot be forgotten (FR-014).

## Controls near the line

`KeyPicker` and `CurveCell` stay in Nota: both use music or clip types. `ParamPickerPanel` stays: it lists device parameters. `RuleSection` moves with group 3: it only draws a titled section. `BrandMark` stays: it is Nota's logo.
