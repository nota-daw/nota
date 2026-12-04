# Contract: settings, command line and environment

## settings.json

Three string fields, defined in [data-model.md](../data-model.md):
- `GraphicsRendering`
- `GraphicsCard`
- `GraphicsPresentation`

The empty string means Automatic. Older Nota versions ignore these fields; newer versions read an
unknown value as Automatic.

## Command line

`--safe-graphics`:
- Draws with the CPU for this run.
- Does not read or change the saved graphics values, and does not use the start marker.
- Case-insensitive.
- Other arguments are passed on as before.

## Environment

`NOTA_SAFE_GRAPHICS`: any non-empty value other than `0` works like `--safe-graphics`.

## Files

`<DataDir>/graphics-start.pending`:
- Holds the graphics values that were tried, as one line of JSON.
- Present only while a start with custom graphics values hasn't yet drawn its first frame.
- Safe to delete by hand.

## Restart

Restart from the Graphics page uses `AppRestart` (as the Language page does) and relaunches
without arguments, so safe mode ends with the restart.
