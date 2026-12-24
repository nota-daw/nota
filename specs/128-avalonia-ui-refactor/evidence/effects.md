# 037 · Share lazy effect tab pages and panel lifetime

Base c9ae7e953, implementation e957b10ec. Apple M4 Max, macOS 26.6.2 arm64,
.NET 10.0.100, Release, disposable headless fixtures.

## SC-001 and SC-002 · cases and ownership

At c9ae7e953 Auto Filter and Beat Repeat each managed lazy page construction
and right-hand panel mounting. EffectTabPages now owns one cache per build and
uses DeviceTabFrame. Device-specific extras, readouts, mapping and ticks stay local.

- E1 · DeviceTabsChecks T1 visited Timeline, Slices, Filter, the Auto Filter
  pages and Ceiling side by side in four themes. The highlighted tab, centre,
  panel and readout agreed, including BPM, slice duration, cents and detector
  readouts. T2 found the full ordered parameter arrays and undo history unchanged.
- E2 · EffectsChecks opened both effects in a real DeviceChainView, switched to
  an empty track and back. No previous refresh callback survived. The reopened
  chain had the original number of callbacks and history remained empty.

The remaining modulation, pitch, spectral, delay, reverb, saturation, utility
and generic bodies keep their own formats and layout. Fusion panels and the
spectrum view are effect-specific. No common refresh lifetime was imposed on
them or IDeviceBody. Auto Filter Build flow fell from 121 to 115 and Beat Repeat
from 116 to 101. Beat Repeat dropped below the size ceiling. Fourteen obsolete
copy allowances were removed.

## Verification

[Platform build and smoke](https://github.com/nota-daw/nota/actions/runs/51020147167) passed on Linux.

Local checks passed for 322 unit tests, --device-tabs, --imports,
--localization and the changed-file architecture check (17 keys, 0 above candidate limits).
The combined 033–037 check on develop 90cd7d9ea passed 327 unit tests and the
architecture self-test, with 37 measured keys and none over their limits.
Existing smoke and headless registrations remain in place.

The arm64 base build and smoke passed with NOTA_UNIVERSAL_BINARY=OFF. The original --device-tabs and --imports routes also passed on the base.

No user-visible or file-format change. No new dependencies or native edits.
New sources carry the project headers. Spec Kit convergence review for
037-effects at e957b10ec found no open acceptance gaps.
