<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# Design decisions

The release-credits script needs GitHub credentials. A local Git log supplies
authors and co-author trailers offline. Package jobs have independent checkouts,
so each needs history. Build outputs live beside the assembly intermediates.
