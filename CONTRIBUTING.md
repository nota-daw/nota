<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Contributing to Nota

Thanks for wanting to help. This document covers the things that are specific to this
project — the licensing agreement, the architecture rules you must not break, and how to
get a change reviewed.

Start with [`ARCHITECTURE.md`](ARCHITECTURE.md). Nota is a real-time audio application,
and a change that looks harmless in most codebases (allocating in a callback, taking a
lock, logging from the wrong thread) will produce audible dropouts here.

## Start with an issue

**Every change starts with a GitHub issue**, except a very small one: a colour, a label
or other text, a typo, or a minor bug with an obvious, local fix. Those can go straight
to the change; reference an issue if one exists. How much more a change needs — a spec,
an HTML mockup — is set out in [How much process a change needs](#how-much-process-a-change-needs).

1. Find an existing issue or [open one](https://github.com/nota-daw/nota/issues/new/choose):
   what you want to change and why. For a bug, the report itself is enough.
2. Take the issue before you start, so two people don't build the same thing:
   - **Check who has it**: `gh issue view <N> --repo nota-daw/nota --json state,assignees,comments`.
     If it is assigned to someone else, or someone has said they are on it, ask them first.
   - **Assign it to yourself**: `gh issue edit <N> --repo nota-daw/nota --add-assignee "@me"`.
     If GitHub doesn't let you (you need triage access), comment that you are taking it.
   - **Optionally, comment** with what you already know: that you are on it, whether you
     reproduced it (version, system, steps), the cause you found or suspect. Skip it when
     there is nothing to add to the assignment.
3. Stay within the scope of the issue. If the scope needs to change along the way, say
   so in the issue first.
4. Reference the issue in the pull request (`Closes #N` or `Refs #N`) or in the
   commit message for a direct commit (`Refs #N`).

Release pull requests cut by core contributors are exempt from the issue requirement.

## How issues are labelled

Every issue carries:

- **one type**: `bug` or `enhancement`;
- **at least one `area: <domain>`** label, the part of Nota it is about
  (`area: session`, `area: clip-editor`, `area: mcp`, …), usually one or two;
- **`platform: macos|windows|linux`** only when the problem is specific to that system.

The issue forms set the type, and `.github/workflows/issue-labels.yml` turns the form's
Area and "Only on this operating system?" answers into labels. An issue with no area
gets `needs-triage`, and a maintainer labels it by hand. Blank issues are switched off,
so open issues through a form. If you create one with `gh issue create` or the API,
add the labels yourself.

Each minor release has one focus, written in its milestone's description, for example
"Focus: Session view and live performance". A feature goes into the milestone whose
focus matches its area. A bug goes there too, or into the current patch milestone if it
can't wait.

## Licensing your contribution

Nota is licensed under `AGPL-3.0-only` (see [`LICENSES/`](LICENSES/)).

> By submitting a contribution, you agree that your work is licensed under
> **AGPL-3.0-only**.

If you are not comfortable with that, please open an issue to discuss instead of sending
code.

**If you are employed as a programmer**, check your employment agreement before
contributing. Many contracts assign copyright in your code to your employer, in which
case they — not you — must grant the license above.

Every new source file needs the standard two-line header:

```c
// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
```

You keep the copyright in your work; the notice covers everyone listed in
[`AUTHORS`](AUTHORS). With your first contribution, add your public name and GitHub login
there (no email needed).

Commits that only change the whole tree mechanically are listed in `.git-blame-ignore-revs`.
GitHub skips them in blame; locally, run
`git config blame.ignoreRevsFile .git-blame-ignore-revs` once.

## Adding a dependency

Don't add one without checking it first. Every dependency must be AGPL-compatible.

1. Confirm the license qualifies.
2. Add a row to [`LICENSES/third-party.md`](LICENSES/third-party.md).
3. Say so in the pull request.

A copyleft dependency that is not already accounted for will be rejected — the JUCE
situation (which is why this project is AGPL rather than GPL) is the one exception, and
it took a deliberate architectural decision to contain it.

## Rules you must not break

These are described in full in [`ARCHITECTURE.md`](ARCHITECTURE.md#architecture-rules-ar-).
The short version:

- **The audio thread never allocates, locks, or does I/O** (AR-6). No `new`, no `malloc`,
  no `std::string`, no mutex, no file access, no logging. If you need to get data to the
  audio thread, use the lock-free command queue (AR-4).
- **Structural edits publish a new immutable graph snapshot** (AR-5). Do not mutate a
  live graph in place.
- **Only a pure C ABI crosses the managed/native boundary** (AR-7). No C++ types, no
  exceptions. Extend `nota_engine.h` rather than working around it.
- **No JUCE outside `modules/pluginhost/` and `modules/pluginscanner/src/backends/juce/`.** Both
  keep `juce::*` symbols hidden (`0` dynamic JUCE exports); the core engine's JUCE-freedom is
  both an architectural and a licensing constraint.
- **`Transport` is the only source of musical time** (AR-9).
- **Native modular boundaries, readability & formatting gates**: follow the module DAG and file
  conventions in [`ARCHITECTURE.md`](ARCHITECTURE.md#native-module-readability-and-formatting-gates)
  (`PUBLIC include/` vs `PRIVATE src/`, standalone `< 180`-line public `Engine::*` headers,
  split `> 400`-line devices / no `> 1,000`-line monoliths, Objective-C++ in `*_mac.mm`, RAII
  without raw `new`/`delete` in `modules/*` domain code, zero warnings under
  `NOTA_STRICT_WARNINGS_AS_ERRORS=ON` + `dev-asan` + `clangd`). **Unconditionally run
  `clang-format -i` (root [`.clang-format`](.clang-format)) on every modified native C/C++/ObjC++
  file before finishing an engine edit.**

## How much process a change needs

| Change | Issue | HTML mockup | Spec |
|---|---|---|---|
| **Very small**: a colour, a label or other text, a typo, a minor bug with an obvious, local fix | Not needed | — | — |
| **Ordinary fix**: a bug or small change with a clear cause and little regression risk | Yes | — | — |
| **Risky or hard bug**: the fix could break something else, the cause is unclear, or it spans several areas | Yes | — | Yes: `/speckit-bug-assess` → `/speckit-bug-fix` → `/speckit-bug-test`; the full `/speckit-specify` path when the fix changes behaviour |
| **Feature or behaviour change** without UI | Yes | — | Yes: the [spec-driven workflow](#spec-driven-workflow) |
| **Feature with UI**: a new or reworked window, panel, view, device card, dialog or control | Yes | **Yes, first** | Yes, after the mockup is agreed |

When in doubt between two rows, take the one with more process.

**A UI feature starts with an HTML mockup**, before the spec. It is one self-contained
page drawn in the Studio design language — tokens from the theme files, Geist, real
labels and controls, every state the feature adds — that shows the change in place in
the window, not as a detached widget. The `nota-design` skill says how to build one. The
mockup is shown and agreed first; then the spec is written from it. It is committed as
`specs/<slug>/mockup.html` and linked from `spec.md` (a `**Mockup**:` line), so the plan,
the tasks and review all work against the same picture. Examples:
[`specs/072-arrangement-track-sends/`](specs/072-arrangement-track-sends/mockup.html),
[`specs/123-pattern-step-sequencer/`](specs/123-pattern-step-sequencer/mockup.html),
[`specs/127-scripting-visual-programming/`](specs/127-scripting-visual-programming/mockup.html).

## Spec-driven workflow

For anything non-trivial — a feature, a behaviour change, a risky or hard bug — don't
start with code. Start with a spec (and, for UI, [a mockup first](#how-much-process-a-change-needs)). This repository runs [Spec Kit](https://github.com/github/spec-kit),
and the AI agents it supports (Claude Code, Copilot, Cursor, Gemini, Codex) already have
the commands installed. The workflow:

1. `/speckit-specify` — write `spec.md`: what and why, user stories, requirements.
2. `/speckit-clarify` *(optional)* — tighten underspecified areas.
3. `/speckit-plan` — write `plan.md`: technical approach, audio-thread impact.
4. `/speckit-tasks` — break it into dependency-ordered `tasks.md`.
5. `/speckit-implement` — execute the tasks.
6. `/speckit-converge` — verify nothing was missed; repeat until it reports
   **Converged**.
7. Open a [pull request](#pull-requests), see it through CI and review, then merge it. An
   agent offers the pull request and the merge, and handles what comes up in between.

Artifacts live in `specs/<slug>/` and are committed alongside the code. A completed
example is kept at [`specs/000-example/`](specs/000-example/) — read it before your
first run. Bug reports can take the analogous `/speckit-bug-assess` → `/speckit-bug-fix`
→ `/speckit-bug-test` path; the report directory lands in `.specify/bugs/<slug>/`.

Two things govern agents working here: the project constitution at
`.specify/memory/constitution.md` (principles distilled from this document and
[`ARCHITECTURE.md`](ARCHITECTURE.md)), and this document — which remains canonical for
humans. You don't need an AI agent to contribute: writing `spec.md` and `plan.md` by
hand from the templates in `.specify/templates/` is equally welcome.

The project skills (`nota-design`, `nota-docs`, `nota-features`, `nota-instrument`,
`nota-pr`, `nota-shortcuts`, `release`) are written once in `.claude/skills/` and copied
into the directories the other agents read (`.agents/skills/`, `.github/skills/`,
`.cursor/skills/`, `.gemini/skills/`). Edit the source, then run
`scripts/sync-agent-skills.sh`; CI fails if a copy is out of date. Very small changes
go straight to the change; ordinary fixes and doc edits go straight to the change after
[finding or opening an issue](#start-with-an-issue).

**If you work with an AI agent**, the agent instructions in [`AGENTS.md`](AGENTS.md) and
[`CLAUDE.md`](CLAUDE.md) tell it to check for an issue before making changes (unless the
change is very small) and to make a mockup before specifying a UI feature. Give it the
issue number up front.

### Running a task end to end

An agent takes a task from the issue to an open, green pull request without stopping
between the phases when all of these hold:

- the issue, with its comments, says what the result should be, and `/speckit-clarify`
  would have no question whose answer changes the behaviour, the scope or the saved format;
- a UI feature already has its agreed mockup;
- a bug is reproduced, or its cause is shown in the code;
- it needs no new dependency, no break in the C ABI or the project format, and no exception
  to the [rules you must not break](#rules-you-must-not-break).

The agent says at the start that it is running the task this way. It skips no phase and no
check: the artifacts, the build, the tests and the screenshots are the same. Small choices
with an obvious default go into the **Assumptions** section of `spec.md`. If a condition
stops holding along the way, it stops and asks. Merging is always the person's decision.

## Translating Nota

The desktop app's interface is translated through one mechanism (specs
[068](specs/068-ui-language/) and [077](specs/077-key-based-localization/)): every text is asked
for by a **key**, and its English lives in one file, the English reference
`src/managed/Nota.Application/Localization/en.json`. Nota ships English only. Every other
language lives in [nota-daw/nota-translations](https://github.com/nota-daw/nota-translations) —
translating, fixing a translation and adding a language happen there, with its own README —
and Nota downloads it from **Settings → Appearance → Language**.

- **Every new user-visible text goes through `Loc`, by key.** Add the key and its English to
  `en.json`, then write `Loc.T("preferences.language.restart")` for a text,
  `Loc.F("arrangement.delete_clips", n)` for a text with values (`"Delete {0} clips?"` — the whole
  sentence, never a piece of it) and `Loc.Plural("arrangement.clips", n)` for a counted text
  (`{ "one": "{0} clip", "other": "{0} clips" }` in `en.json`); in XAML write
  `{app:T 'main.save_as'}`. The key is always a plain literal.
- **Keys**: lower-case, dot-separated, area first, then what the text says —
  `<area>[.<sub-area>].<what>`, segments of `a-z 0-9 _`, up to 80 characters. The area is the
  window or view the text belongs to (`preferences`, `arrangement`, `main.menu`,
  `device.reverb`); a text used the same way in three or more areas is `common.<what>`
  (`common.cancel`). Two meanings of one English word are two keys (`menu.open`, `clip.open`) —
  there are no contexts.
- **Changing English**: edit the text in `en.json` only; no call site and no translation
  changes, and every translation stays attached. If the *meaning* or the placeholders change,
  make a new key instead and delete the old one, so translators see a new text rather than a
  stale one. Placeholders are `{0}` … `{9}`, and every text must format.
- The smoke test fails on a key used in the code that is not in `en.json`, an `en.json` key
  nothing uses, a key used against its shape (a counted text through `Loc.T`, a pattern with
  `{0}` through `Loc.T`), an English text that does not format, a translation file inside the
  app, and a new plain literal that reads as interface text. Text that is not translated on
  purpose — user content, device and parameter names, proper nouns, units, logs, the Remote web
  page and MCP — is listed with its reason as `# data:` in
  `tests/Nota.SmokeTest/LocalizationAllowList.txt`.
- **New texts reach translators by themselves**: nota-translations pulls `en.json` from
  `develop` and from every release tag, and checks each language against them. A new key shows
  in English until a translation for it is merged there — nothing to do in this repository.
- **Look at it**: `NOTA_UI_LANGUAGE=fr` (an installed language) or
  `NOTA_UI_LANGUAGE=/path/to/fr.json` (any language file) starts Nota in that language for one
  run without touching the saved setting; check that nothing is clipped or overlaps at each
  interface scale. `NOTA_LANGUAGES_URL` points the language list at another copy of
  nota-translations (a URL, or a local folder with its layout). `NOTA_LOC_WRITE_BASELINE=1`
  rewrites the allow-list after you wrap or add text.

## Building

See [`README.md`](README.md) for prerequisites and per-platform build commands, and
[`BUILD.md`](BUILD.md) for details. In short:

```bash
./scripts/build.sh         # macOS or Linux — native + managed + smoke test
pwsh scripts/build-win.ps1  # Windows (Developer PowerShell for VS 2022)
dotnet run --project src/managed/Nota.App
```

Run the managed xUnit tests with `dotnet test tests/Nota.UnitTests` from the repository
root. They run without Avalonia or the native engine. Add a `[Fact]` or `[Theory]` in
that project for a new editing rule or view model. Use `--filter PianoRowMapTests` to
run a single class. An empty selection fails the run.

The build scripts run xUnit before the smoke test (`tests/Nota.SmokeTest`), which drives the engine
end-to-end through the C ABI. **It must pass before you open a pull request.**

The longest interface suites (`--envelope-editing`, `--synth-views`, `--effect-views`) run on
Linux only, in `scripts/build-linux.sh` and CI.

Comparing whole pictures of the interface pixel by pixel is slow, so the build scripts and CI
leave it out, and a pull request does not need it. To run it by hand, add `--pixels` to
`--synth-views`, `--effect-views`, `--themes` or `--meters`:
`dotnet run --project tests/Nota.ModularUiTest -c Release -- --synth-views --pixels`.
Do not add new checks of this kind to the default run.

## Branches

- **`develop`** is where work lands. Maintainers can commit directly when they choose
  that workflow. For a pull request, branch from `develop` and target `develop`.
- **`main`** holds released code only. It moves forward when a release is cut from
  `develop`; pull requests straight into `main` are not accepted.

Name your branch after the change — `feat/stereo-pan-law`, `fix/clip-fade-click` — and
keep it up to date by rebasing on, or merging in, the latest `develop`. Pull requests are
squash-merged, so the pull request title becomes the commit message on `develop`: write
it in the same form as the existing history, `(feat) …`, `(fix) …`, `(docs) …`,
`(chore) …`.

## Continuous integration

Every pull request is built on macOS, Windows and Linux, and the smoke test runs on each
(`.github/workflows/ci.yml`). All three must pass before a pull request can be merged.
If this is your first contribution, a maintainer approves the CI run before it starts.

A pull request that touches the engine also runs the performance gate
(`.github/workflows/perf.yml`, see [BUILD.md](BUILD.md#performance-gate)). It fails when
any engine scenario does more than 1% more work (CPU instructions) or takes more than
15% longer than on the base branch, or when an idle engine uses CPU. If a slowdown is the price of a deliberate change (a better-sounding
default, say), say why in the PR; a maintainer accepts it by adding the
`perf-regression-accepted` label, and the report still lists it.

## Pull requests

- Target `develop`.
- Link the issue it implements (`Closes #N`).
- One logical change per pull request.
- Match the style of the code around you. Comment headers explain *why* a file exists,
  not what each line does — keep that convention.
- For native C++ engine changes (`src/native/nota.engine/`, `tests/perf/`, `scripts/bench/`),
  run `clang-format -i` (using root [`.clang-format`](.clang-format)) on all modified files,
  keep `clangd` missing/unused-include checks clean ([`.clangd`](.clangd)), and verify
  `NOTA_STRICT_WARNINGS_AS_ERRORS=ON` + `test_headers_compile` + `dev-asan`.
- If you change engine behaviour, extend the smoke test to cover it.
- If you change user-visible behaviour, add a `CHANGELOG.md` entry.
- Say which platforms you actually built and tested on.
- **Screenshots are mandatory whenever the change can be shown on screen** — new or
  changed UI, a visual fix, behaviour with a visible result, however small. Add
  before/after screenshots to the description (for new UI: after shots beside the agreed
  mockup), covering each state the change touches (see below). If it cannot be shown,
  write `No screenshots: <why>` instead.

### Screenshots and other images

Images for pull request descriptions and issues live on the **`pr-assets`** branch. It
is an orphan branch with no code that is never merged, so images don't bloat `develop`
and stay available after a branch is deleted. Use that one branch rather than creating a
new branch per pull request.

- Put each pull request's images in their own folder, named after the change or the
  issue, for example `fold/` or `issue-137/`. Images attached to issues from outside
  GitHub go under `issues/`.
- Add images by committing on top of `pr-assets`. Never force-push it or rewrite its
  history, because existing descriptions link to its files.
- Embed with the raw URL:
  `![After](https://raw.githubusercontent.com/nota-daw/nota/pr-assets/<folder>/<file>.png)`

```sh
git fetch origin pr-assets
git worktree add ../nota-assets pr-assets
mkdir -p ../nota-assets/my-change && cp after.png ../nota-assets/my-change/
git -C ../nota-assets add my-change && git -C ../nota-assets commit -m "Images for my change"
git -C ../nota-assets push origin HEAD:pr-assets
```

Any change that can be shown on screen carries before/after screenshots there; a performance change
carries a before/after benchmark — `scripts/bench-engine.sh` measures engine builds through
the C ABI and `scripts/bench-chart.py` turns the results into charts and a table. The
smoke test's render-pool guards (`RenderPoolTests`, `-- --perf` alone) catch the
regressions automatically; a performance fix adds a guard there.

You can also drag images straight into the GitHub description box when you write it by
hand. The branch is for images added by scripts or tools, and for anything you want to
keep alongside the repository.

## Reporting bugs

Include your OS and version, the Nota version (Help -> About), your audio device and
buffer size, and — for audio problems — whether it reproduces with plugins disabled.
Crash and dropout reports are much more useful with a project that reproduces them.
