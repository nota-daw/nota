# Quickstart: Browser panel side (#624)

Validation guide — what to run and what to look for. See [contracts/ui-contract.md](contracts/ui-contract.md)
for the behaviour contract and [data-model.md](data-model.md) for the setting.

## Automated

```bash
# Unit: view model write-once/refresh + schematic geometry (both sides × placements)
dotnet test tests/Nota.UnitTests --filter LayoutTests

# Headless UI: the Layout page's cards against the real settings service and the
# main window's browser position (both sides, both Detail placements), screenshots
# to NOTA_LAYOUT_SHOTS for the docs pass
NOTA_LAYOUT_SHOTS=/tmp/browser-side-shots dotnet run --project tests/Nota.ModularUiTest -- --layout

# Full gate before a PR (build + smoke test, includes the localization key check)
scripts/build.sh
```

Expected: all green. The localization smoke check fails if the two new `en.json` keys are
missing or unused.

## Manual (macOS; the same steps apply on Windows/Linux)

1. `scripts/build.sh` then run the app. **Default check**: browser on the left, exactly as
   before; Preferences → Layout shows the Browser section with **Left** checked.
2. Preferences → Layout → pick **Right**: the window moves the browser to the right at once;
   the preview's browser block is on the right; the picked card is marked.
3. With the browser right: drag the splitter (limits hold), double-click it (width resets to
   default), fold to the rail (rail hugs the right edge), unfold, switch tabs — all behave as
   on the left; the rail faces the main area.
4. Set Detail placement to **Center** with the browser right: browser full height on the
   right, Detail panel under the main view only. Set it back to **Bottom**: Detail spans the
   full width.
5. Restart the app: the browser is still on the right, the card still checked.
6. Open the Assistant/Scripts side area: it stays full height on the far right; the assistant
   width fit still respects the browser's width.
7. **Note names (FR-009)**: open a MIDI clip's piano roll. With "Label every note in the
   piano roll" off (default): only C rows labelled — the old behaviour. Turn it on: every row
   labelled (rows tall enough). Turn it off again: back to C-only.
8. Delete the settings file (or start with a fresh profile): browser on the left — the
   default keeps today's behaviour for everyone.