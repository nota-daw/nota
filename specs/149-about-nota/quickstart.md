<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# Validation

With the [build prerequisites](../../BUILD.md) and full Git history, run
`python3 -B -m unittest discover -s scripts -p test_about_contributors.py`,
`scripts/build.sh`, then
`dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --changed HEAD`.
For the focused UI checks run `dotnet run --project tests/Nota.ModularUiTest -c Release -- --startup`.

Open About in Studio Dark and Light. Verify the team notice, check that the wave
stays still, copy both versions and open each section. Check that GitHub logins
in AUTHORS and their public names share a row, with the configured aliases applied.
Verify descending order of distinct commits. Compare the start screen. Build from a source
archive and confirm the missing-list state. Set `NOTA_ABOUT_SHOTS` to an output
directory outside source control to capture the launcher and each disclosure.

Open Third-party software. Check the five sections against the
[register](../../LICENSES/third-party.md). Verify that Avalonia appears once
under MIT and ANGLE appears separately under BSD-3-Clause. Scroll to xUnit.net.
Both column headings and the attribution reference must stay visible.

## Local verification on macOS

Startup checks passed in both Studio themes, including section titles, grouped
licence pairs, embedded contributor names, switching disclosures and scrolling.
Checked the 51 entries against 69 NuGet packages, 70 npm package names and the
14 CPM dependency declarations. AvaloniaUI.DiagnosticsSupport has no licence
field in the package metadata and shows “Not specified”.

After rebasing onto `714d3c45`, all five generator tests, managed architecture,
localisation, 93 native tests, 408 managed unit tests and the scanner self-test
passed. The generated list covers all 13 people in AUTHORS plus one co-author
from Git. Only display names appear in the embedded credits.

The full smoke run timed out in the isolated VST3 render test. The separate
`--perf` run passed, including VST3 and AudioUnit. All three scanner checks
passed separately. On `2bb8c15f` the Release build, five new Aurora tests,
408 managed unit tests, generator fixtures and startup checks passed again.
The full script was not repeated after the Aurora update.

The Python migration produced the same 14 names in the same order. The
five Python fixtures and the startup checks passed. MSBuild generated credits
with Node off PATH and cleared stale credits when Python was unavailable.
