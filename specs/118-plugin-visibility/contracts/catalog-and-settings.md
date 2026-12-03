<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Catalogue and Settings contracts

The scanner ABI returns typed, read-only UTF-8 metadata for one index. Borrowed string
pointers are valid until the next metadata call on that thread. Managed code copies
the fields immediately. Existing description and index lookups retain their contracts.

The Settings table exposes Enabled, Name, Vendor, Format and Type. Format orders are
editable immediately and do not change Enabled states. Review duplicates shows proposed
losing and preferred variants. Applying disables the reviewed IDs as one operation.

MCP listing and new additions use enabled entries with their original catalogue indices.
The ID lookup still reports whether the requested plug-in is installed.
