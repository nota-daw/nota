<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Device reference on demand

Issue [#1171](https://github.com/nota-daw/nota/issues/1171), item 4.

As an MCP client I can look up the text and command IDs for one device
without receiving every built-in device manual during discovery.

- Discover a resource template using the kind from list_device_kinds.
- On a client without resources, read the same guide for an inserted device
  through get_device_text. Unknown kinds report that no guide is available.
- Retain existing nonnegative text IDs, action arguments and safety hints.
  Reading a guide must never execute a command.
- Keep tool count unchanged and reduce the serialized discovery payload.
