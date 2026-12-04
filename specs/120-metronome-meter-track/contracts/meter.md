<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Meter geometry contract

Bar indices are zero-based internally and quarter notes define timeline positions. The region starting at a boundary owns that boundary. An editor can look up the region by bar or beat, convert a bar to its physical timeline offset and snap a timeline point to the nearest bar boundary. The initial meter defines a project with no changes.

Engine publication carries only validated regions and fully decoded click data. Authoring changes update the next snapshot together, including the region assignments needed by the click scheduler.
