<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Decisions

- The scanner catalogue is also the lookup used for restoration. Filtering it globally
  would mark an installed plug-in missing. Availability belongs at new-device selection.
- Structured metadata comes from one native descriptor read. The existing human-readable
  description uses delimiters that can occur in scanned metadata, so it is unsuitable
  for reliable matching or joining a description and ID during a scan.
- Cross-format vendor/name/kind equality is conservative and independent of native format
  IDs. Group before filtering disabled entries to catch same-format alternatives.
- Follow the existing Settings storage, including the enabled default for older settings.
  Use an explicit preview because changing the priority is a separate user action.
