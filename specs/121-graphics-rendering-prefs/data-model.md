# Data model: Graphics rendering preferences

## Settings fields (settings.json, `Nota.Application.Settings`)

| Field | Type | Values | Default | Unknown / malformed |
|---|---|---|---|---|
| `GraphicsRendering` | string | `""` (Automatic), `angle`, `wgl`, `metal`, `opengl`, `egl`, `glx`, `vulkan`, `cpu` | `""` | Automatic |
| `GraphicsCard` | string | `""` (Automatic), `power-saving`, `high-performance` | `""` | Automatic |
| `GraphicsPresentation` | string | `""` (Automatic), `low-latency`, `compatibility` | `""` | Automatic |

- A value that names a method this OS doesn't offer (for example `metal` on Windows) reads as
  Automatic, and the stored value is left as is (spec Edge Cases).
- `GraphicsCard` and `GraphicsPresentation` are ignored off Windows.
- `GraphicsCard` is ignored unless Rendering resolves to Automatic or `angle` (research R4).

## GraphicsChoice (resolved, immutable, per run)

- `Rendering`: `Automatic | Angle | Wgl | Metal | OpenGl | Egl | Glx | Vulkan | Cpu`
- `Card`: `Automatic | PowerSaving | HighPerformance`
- `Presentation`: `Automatic | LowLatency | Compatibility`
- `SafeMode`: bool. When true, Rendering is Cpu and the saved values were not consulted.
- `IsAllAutomatic`: all three are Automatic and SafeMode is false. When true, no Avalonia option
  is changed.

`Resolve(settings, os, safeSwitch) → GraphicsChoice` is pure and never throws.

## Rendering list per OS (shown in this order)

| OS | Items |
|---|---|
| Windows | Automatic · ANGLE (Direct3D) · OpenGL · Vulkan (experimental) · CPU |
| macOS | Automatic · Metal · OpenGL · CPU |
| Linux | Automatic · EGL · GLX · Vulkan (experimental) · CPU |

Mapping to Avalonia:
- `angle` → `Win32RenderingMode.AngleEgl`
- `wgl` → `Wgl`
- `vulkan` → `Win32RenderingMode.Vulkan` or `X11RenderingMode.Vulkan`
- `egl` → `X11RenderingMode.Egl`
- `glx` → `Glx`
- `metal` → `AvaloniaNativeRenderingMode.Metal`
- `opengl` → `AvaloniaNativeRenderingMode.OpenGl`
- `cpu` → `Software`

## Fallback list rule

- Automatic: the platform default (option not set).
- A GPU method: `[method] ∪ default list ∪ [Software]`, de-duplicated, `Software` last.
- `Cpu` / safe mode: `[Software]`.

## Start marker (`DataDir/graphics-start.pending`)

The marker's content is the stored values of the three fields, as one line of JSON.

State transitions:
```
start, choice not all-Automatic, not safe ─▶ write marker ─▶ splash draws its first frame ─▶ delete marker
                                                     └─ crash / kill / hang ─▶ marker stays
next start, marker present ─▶ ignore saved choice, start Automatic ─▶ save fields as "" ─▶ delete marker ─▶ queue notice(old values)
safe mode ─▶ marker neither written nor read
```

## GraphicsInUse (per run, not saved)

- `Method`: `Cpu | Direct3D | OpenGl | Vulkan | Metal | Unknown`
- `CardName`: string?
- `Reason`: `Chosen | Automatic | SafeMode | FellBackAfterFailedStart`
