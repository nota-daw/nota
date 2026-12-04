<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Data model

- **Catalogue entry:** stable ID, ephemeral index, name, format ID, vendor, category
  and instrument flag from one scanner descriptor.
- **Availability settings:** disabled IDs and ordered format IDs. Unknown IDs in the
  disabled set remain saved. Formats newly available to the app enter after saved
  priorities. An empty set enables all entries.
- **Duplicate proposal:** ID and display fields of the variant to deactivate and the
  preferred variant. Applying a proposal validates the current pairings first.
