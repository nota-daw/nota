# Bug Fix: Aurora parallel smoke check on Windows

- **Slug**: aurora-parallel-smoke
- **Fixed**: 2026-11-29
- **Assessment**: ./assessment.md

Aurora's smoke check still compares the finite, non-silent renders with zero and four configured workers. It reports whether the samples match and includes worker CPU time as a diagnostic. Passing now depends on the rendered samples. The CPU-time measurement depends on OS accounting and how the caller and helpers share a short batch.

The develop merge also moved the existing Grain query for rack preset capture through RackChain and the sample instrument capability. RackPresetTests exercises that query through the C ABI.
