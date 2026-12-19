<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug Assessment — AutomationContextMenu (#144)

## Report and symptom
PR #1315, Linux job 155188429875, b7599e867. B2 found controllerSubmenu and showArrangement after MainWindow closed.
## Reproduction
Run Nota.ModularUiTest with --detail-selection and inspect B2.
## Suspected Code Paths
AutomationUi stores the menu in AutomationContextMenu.Current. ArrangementView reads it for lane actions.
## Root Cause Hypothesis
Confirmed, medium severity. The static menu roots the window through both callbacks.
## Proposed Remediation
Move the reference to the owning ArrangementView and wire it in AutomationUi. Remove Current from AutomationContextMenu.
## Risks & Considerations
Keep lane commands available and tolerate a view without a menu. Reuse B2 and automation-discoverability coverage.
## Open Questions
None.
