<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# AGENTS.md

Nota is a real-time audio application: a C++20 engine behind a pure C ABI, driven by a
.NET 10 / Avalonia app. Read [`CONTRIBUTING.md`](CONTRIBUTING.md) before changing
anything — the rules there are binding (AGPL headers, dependency policy, audio-thread
restrictions).

**Size the change first** — [How much process a change needs](CONTRIBUTING.md#how-much-process-a-change-needs)
is binding:

| Change | Issue | HTML mockup | Spec |
|---|---|---|---|
| Very small: a colour, a label or text, a typo, a minor bug with an obvious local fix | Not needed | — | — |
| Ordinary fix: clear cause, little regression risk | Yes | — | — |
| Risky or hard bug | Yes | — | Yes |
| Feature or behaviour change, no UI | Yes | — | Yes |
| Feature with UI | Yes | **Yes, before the spec** | Yes |

When in doubt, take the row with more process.

**Unless the change is very small, confirm there is a GitHub issue for it** (use
`gh issue view <N> --repo nota-daw/nota`). If the user hasn't provided an issue and you
can't find one, ask them to open one. For a very small change, go straight to it and
reference an issue only if one exists. Stay within the issue's scope and reference it in
the pull request or direct commit. Release pull requests cut by core contributors are
exempt. See [Start with an issue](CONTRIBUTING.md#start-with-an-issue).

**When the user starts work on an existing issue, assign it to them first**, before the
mockup, the spec, the bug assessment or any code:
`gh issue edit <N> --repo nota-daw/nota --add-assignee "@me"` (`@me` is the user's own `gh`
account). Look at the current assignees and comments first: if someone else has the issue,
tell the user and wait for their decision; never remove another assignee. Only reading or
discussing an issue is not starting work. If assigning fails, say so and offer a comment
instead. Once there is something worth sharing (the bug is reproduced, a cause is found),
you may offer a short comment in English saying so: only what was actually checked, with
suspected causes marked as such. Show the text and post it only after the user agrees.

Commit directly to `develop` by default. When preparing a pull request, use a separate
branch targeting `develop`.

- The project constitution for agents lives at `.specify/memory/constitution.md`.
- Non-trivial work is spec-driven. **When the user asks for a feature or behaviour
  change, do not start implementing: open with the speckit `specify` command on the
  request (for a UI feature, after the mockup below) and follow the phases** (`specify`, `clarify`, `plan`, `tasks`, `implement`,
  `converge` — see your integration's command list). Artifacts land in `specs/<slug>/`;
  see [`CONTRIBUTING.md`](CONTRIBUTING.md) § Spec-driven workflow.
  `specs/000-example/` shows a completed run.
- **A feature with UI starts with an HTML mockup, before the `specify` command.** Build
  it with the `nota-design` skill (§ Mockups), show it to the user and iterate until they
  agree; only then specify. Save it as `specs/<slug>/mockup.html` and link it from
  `spec.md`.
- **Never a stock text or number field.** Every `TextBox` and `NumericUpDown` carries a Nota
  field class (`field`, `search` or `value`), and a value shown on a canvas is typed in place
  through `ValueEntry`, not in a popup. See [`DESIGN.md`](DESIGN.md) § Fields. The unit test
  `FieldStyleTests` fails on a field without a class.
- **Run a task end to end when nothing in it needs the user.** If the issue settles what to
  build and `clarify` would have no question to ask, go through every phase, the checks and
  the pull request without stopping between them. A UI feature still waits for its mockup to
  be agreed, and merging always waits for the user. Stop and ask as soon as a real choice
  comes up. The conditions: [Running a task end to end](CONTRIBUTING.md#running-a-task-end-to-end).
- **After the last phase, take the work to a pull request.** When `converge` reports
  **Converged** (or the bug test passes), offer to open the PR with the `nota-pr` skill; in
  an end-to-end run, open it. Once it is open, turn on auto-fix: watch CI, failed tests and
  review comments, and fix what they find. When everything is green and answered, offer to
  merge (`nota-pr` skill § 7–8). Never merge without the user's yes.
- Very small changes (a colour, a label, a typo, a minor bug with an obvious local fix)
  need no issue and no spec. Ordinary fixes and doc edits go straight from the issue to
  the change.
- Risky or hard bugs (regression risk, unclear cause, several areas) go through the
  speckit `bug-assess` → `bug-fix` → `bug-test` commands, or the full `specify` path when
  the fix changes behaviour.
- The `nota-*` skills (design, docs, features, instrument, shortcuts, release, pr)
  encode project-specific workflows — prefer them over improvising. Every agent finds
  them in its own skill directory (`.agents/skills/`, `.github/skills/`,
  `.cursor/skills/`, `.gemini/skills/`); those are copies. The source is
  `.claude/skills/`: edit a skill there, then run `scripts/sync-agent-skills.sh`.
- Before any pull request: `scripts/build.sh` (or the Linux/Windows siblings) must pass;
  it runs the smoke test that drives the engine end-to-end.
- **Do not run the pixel comparisons** (`--pixels` of `tests/Nota.ModularUiTest`) before a
  pull request, and do not add them to the build scripts or CI: they are slow and manual,
  for when the user asks.
- **Every pull request whose change can be shown on screen carries screenshots** — new or
  changed UI, a visual fix, behaviour with a visible result, however small: before/after
  (for new UI, after beside the agreed mockup), each state the change touches, attached
  through the `pr-assets` branch (`nota-pr` skill § 2–3). If it cannot be shown, say
  `No screenshots: <why>` in the description.
- **Managed engine interop** follows [the C ABI boundary](ARCHITECTURE.md#the-c-abi-boundary)
  and [the `Nota.Engine` migration](specs/129-managed-engine-library/plan.md).
  Declare managed `nota_*` imports only in `Nota.Engine/Interop`. Keep P/Invoke, native
  layouts and handle ownership internal to the library. Pass focused public capabilities
  or engine entities to app features. The desktop composition root owns the live engine.
  Only the composition root and the multi-capability workflows named by the smoke
  boundary check take the `Engine` root. Bind device edits through `DeviceEditTarget`
  and keep saved schemas and workflow policy with their owning features.
- Use [`<nota/math/Constants.h>`](src/native/nota.engine/modules/math/include/nota/math/Constants.h)
  for mathematical constants in native C++. Match the precision of the surrounding DSP
  expression and preserve existing rounding when replacing a literal.
- For managed changes follow the [desktop architecture checks](ARCHITECTURE.md#desktop-architecture-checks)
  for responsibility boundaries, required tests, limit reductions and exception review.
- **Native engine readability & architecture gates** ([`ARCHITECTURE.md`](ARCHITECTURE.md),
  [`.specify/memory/constitution.md`](.specify/memory/constitution.md), [`.clangd`](.clangd)):
  keep strict `PUBLIC include/` vs `PRIVATE src/` module boundaries (`test_headers_compile`
  green, zero leaked third-party/OS headers in `include/`, JUCE confined to `plugins/src/` +
  `pluginscanner/src/worker/probes/JuceProbe.cpp` with `0` dynamic exports, Objective-C++ in `*_mac.mm` only);
  keep public `Engine::*` domain headers `< 180` lines and split `> 400`-line built-in devices
  into focused `Params`/`Dsp`/`Device` files (no `> 1,000`-line monoliths); use OOP registries
  rather than `switch` factories and RAII without raw `new`/`delete` in `modules/*` domain/API
  code; pass `NOTA_STRICT_WARNINGS_AS_ERRORS=ON` across `dev`/`dev-cpp`/`dev-asan`/`release`
  with zero `clangd` missing/unused-include diagnostics.
- **Mandatory `clang-format` gate**: before finishing any edit to native engine, perf, or
  benchmark code (`src/native/nota.engine/`, `tests/perf/`, `scripts/bench/`), unconditionally
  run `clang-format -i` (using root [`.clang-format`](.clang-format)) on all modified
  C/C++/ObjC++ files.
