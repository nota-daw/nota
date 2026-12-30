<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Identity, catalog and lifetime

## Product and installation

| Value | Representation | Invariant |
| --- | --- | --- |
| Format | `CLAP` and `PluginFormatKind::Clap` | Same key in both registries |
| Product key | `CLAP:` followed by the full descriptor ID | Exact case-sensitive UTF-8. Strip only the prefix when calling the factory |
| Installation | `fileOrIdentifier`, normalized absolute file or bundle path | Location can change without changing the product |
| Metadata | Name, vendor, version, category, role, channel counts, shared container flag | Copy all strings before deinitializing the module |
| Parameter key | Decimal unsigned CLAP parameter ID within the instance | Stable even if enumeration order changes |
| Project | Existing `PluginId`, `State` blob and `PluginParamId` | No new project version or SDK structures |

Reject missing name/ID, invalid encoding, incompatible versions and unsupported required layouts. Preserve punctuation and Unicode in IDs. Verify XML escaping, C ABI string lifetimes, long IDs, rack persistence and managed round trips. Fail explicitly on any storage limit. Never truncate or identify a product by a numeric hash, display name, path or descriptor index.

## Catalog reconciliation

1. Save the explicit identifier in `notaId`. For CLAP, bypass the legacy path/UID duplicate test and name/UID fallback. Preserve old format rules. Two products in one library can both have numeric UID zero.
2. Within each successful probe collect descriptors by full ID. Reject a repeated ID within the same factory as ambiguous. Across installations choose the first configured root, then normalized path in ordinal order. Compare ranks under the catalog lock so worker completion order cannot choose the winner. Log conflicts outside audio.
3. Recheck known CLAP files when the binary stamp changes, including the executable inside a macOS bundle. Store the last successful stamp as optional CLAP catalog metadata. Missing stamp forces a probe. Replace the candidate's previous product set together after success, including removal of retired IDs. Keep failed-candidate caching separate. Treat incomplete scans as incomplete, never clear unrelated roots.
4. Re-evaluate duplicates on a full scan after removal, path priority change or relocation. A previously shadowed path must be eligible to supply the product. A folder-only scan may update that folder without purging other valid roots. Retain the application's usual format priority and hidden-product policy.

## Runtime ownership

A module lease holds the dynamic library, initialized entry and factory per canonical binary path. The scanner owns a worker-local lease. The host shares a lease among live instances in its process. Balance every successful entry init with one deinit after the last instance. Never close a library with pending calls into it.

An instance owns its host context, plug-in handle, active port/parameter generation, event storage, optional editor and outstanding requests. Its state progresses from created to initialized, active, processing, stopped, deactivated and destroyed. A stopped instance may start again. Restart retires the old render generation before reconfiguration. A failed stage unwinds only completed stages, including destruction after a failed plug-in init. Disconnect listeners and invalidate queued callbacks before freeing the host context.

A parameter snapshot stores ID, current index, flags, range, default and name. Cookies and indices expire on full rescan. Bind saved lanes by ID and leave vanished targets inert. State bytes are opaque and belong to one instance. A failed save must be distinguishable internally from an unsupported state extension.
