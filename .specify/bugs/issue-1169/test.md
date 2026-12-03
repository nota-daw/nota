# Bug Verification — VST2 editors open with a black window on Linux

- **Slug** `issue-1169`
- **Tested** 2026-12-03
- **Assessment** [assessment.md](assessment.md)
- **Fix** [fix.md](fix.md)
- **Result** Partial overall. The reported rendering defect is verified fixed on X11.

## Checks performed

| Check | Command or action | Result |
|---|---|---|
| Regression before and after the fix | `test_pluginhost` on an isolated X11 server | Before the fix, X11 reported `BadWindow` for the native parent. With the fix, it remained mapped during both editor openings. |
| VST2 rendering | Load Helm and Vital through Nota's C ABI and capture each editor on X11 | Both rendered their interfaces. Helm also rendered after closing and reopening. |
| Native regression suite and standalone headers | `ctest --test-dir src/native/nota.engine/build --output-on-failure` | All 12 tests passed. |
| Linux native and managed build with smoke test | `scripts/build.sh`, using temporary app data | Build and smoke test passed. |
| Linux plug-in discovery | Scanner self-test, scan scale, default scan paths, and scan path upgrade | Passed. |
| Formatting and strict compilation of changed C++ files | `clang-format --dry-run --Werror` and compiler checks with `-Werror` | Passed. Clangd reported no missing or unused includes. |
| Whole-engine strict Release build | Configure with `NOTA_STRICT_WARNINGS_AS_ERRORS=ON` | Blocked by existing diagnostics in `JuceHostBackend.cpp` (JUCE null dereference warning) and `SelfTests.cpp` (shadowed `rms`). |

## Remaining verification

Vital's internal JUCE X11 thread sometimes crashed after its editor was reopened. The same stack trace was reproduced in a minimal VST2 host using a plain X11 parent window and the plug-in's editor open and close dispatchers. This crash is outside the rendering fix.

The virtual display established rendering and the native window lifecycle. Synthetic clicks did not give conclusive evidence about control interaction. Physical X11 and Wayland sessions were outside the test environment.

## Recommendation

Close #1169 for the verified rendering fix. Track the independent reopen crash separately.
