# Contract: Preferences → Graphics

The page is in the General group, after Appearance. Page id `Graphics`, so
`ShowPage("Graphics")` opens it.

## Rows (shared label column, Studio form rows)

1. **Rendering**: dropdown with the per-OS list ([data-model.md](../data-model.md)). Vulkan is
   shown as "Vulkan (experimental)".
2. **Graphics card**: Windows only. Automatic / Power saving / High performance. Disabled, with a
   hint, unless Rendering is Automatic or ANGLE (Direct3D).
3. **Frame presentation**: Windows only. Automatic / Low latency / Compatibility.
4. **In use**: read-only line. Examples:
   - "ANGLE (Direct3D) · NVIDIA GeForce RTX 3060"
   - "CPU · safe graphics mode"
   - "Automatic · previous choice failed to start"

## Restart note

It appears as soon as any value differs from what this run started with. It is the same as the
Language page:
- "Applies after restart" and a Restart button, where `AppRestart.CanRelaunch`.
- Otherwise "Applies the next time Nota starts".

In safe mode, an extra line says that this run draws with the CPU because of safe graphics mode.

## Saving

Each change saves immediately through `ISettingsService`.

## Fallback notice (once, after a failed start)

Title: "Graphics settings were reset". The body names the failed choice and says Nota started
with automatic graphics. Buttons:
- "Open Graphics settings" opens the page.
- "OK".

All texts are `Loc` keys under `preferences.graphics.*` and `graphics.fallback.*`.
