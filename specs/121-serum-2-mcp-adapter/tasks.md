# Tasks

- [x] Add live identity detection and paginated metadata inspection.
- [x] Add validated named writes with readback and undo.
- [x] Test identity, mapping, read-only behavior and undo.
- [x] Verify the tool against a disposable Serum 2 instance.
- [x] Update the feature list, changelog and MCP documentation.

## Verification

- The managed Release solution and the English and Russian documentation build.
- The automated tests cover class identity, FX exclusion, pagination, host metadata, stable-ID lookup and stale mappings.
- On Windows with Serum 2.1.5, a disposable instance exposed 2,623 parameters. Inspecting it preserved its state. All 30 named controls passed write, readback and undo checks.
- The real-plugin test can be repeated with the smoke executable and `--serum2-vst3 <path-to-plugins.xml>`. It copies the catalogue into scratch storage before creating the test instance.
