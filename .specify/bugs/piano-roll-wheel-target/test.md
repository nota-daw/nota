# Verification of the Piano Roll wheel target

- Tested on Windows on 2026-11-30
- Result verified for the review finding
- [Assessment](assessment.md)
- [Fix](fix.md)

| Check | Result |
| --- | --- |
| Headless shift-wheel on a pending draw. The commit callback inserted a recorded note ahead of the drawn note and synchronously reloaded the editor. | Before the fix the recorded note changed from 0.4000 to 0.4094 and the drawn note stayed at 0.8000. With the fix the drawn note changed from 0.8000 to 0.8110 and the recorded note stayed at 0.4000. |
| Windows smoke test with `--midi-clip-trim` | Passed note and envelope retention, expansion, undo and redo. |
| Windows smoke test with `--shortcuts` | Passed. |
| CTest `headers_compile`, `nota_engine_cpp` and `nota_c_abi` | Passed. |

The headless test injects a recording update during commit and exercises the real Piano Roll input handler.
