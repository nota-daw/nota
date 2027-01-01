<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug Assessment: Missing media blocks template insertion

- **Slug**: template-missing-media
- **Created**: 2026-12-17
- **Source**: pasted text, #1290
- **Verdict**: valid
- **Severity**: medium

## Report
A missing referenced recording prevents a musician from using the track setup.

## Symptom
The whole insertion fails without a choice.

## Reproduction
Save a template with external samples, move the originals and drag the template. The existing missing-originals test reproduced rejection for both content settings.

## Suspected Code Paths
TrackTemplateStore.Read and TemplateMedia.Verify reject absent paths before restoration.

## Root Cause Hypothesis
The original requirement explicitly disallowed recovery. The musician now requests confirmation.

## Proposed Remediation
Prompt once with missing references. Cancel before editing or continue with only the affected media omitted from a detached document.
- **Files likely to change**: template store and port, media validation, desktop controller, localization, tests and feature spec.
- **Tests to add or update**: cancel, continue, partial loss, unchanged saved template and undo.

## Risks & Considerations
Keep invalid bundles, altered hashes and missing device state fatal. Recheck project and revision after prompting.

## Open Questions
None.
