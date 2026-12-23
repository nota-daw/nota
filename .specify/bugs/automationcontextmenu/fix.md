<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug Fix — AutomationContextMenu (#144)

## Summary
Removed the global reference to the main window's automation menu.
## Changes
AutomationUi supplies the same menu to the window and its ArrangementView. The lane picker reads the view's optional menu. The lane count stays cached in the loop initializer to keep the view within its size limit.
## Tests Added or Updated
Existing B2 checks both retained delegates. Existing automation tests exercise the commands.
## Local Verification
The Release solution built successfully. See [verification](test.md) for the final checks.
## Deviations from Assessment
None.
## Follow-ups
None.
