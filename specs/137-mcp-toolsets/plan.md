<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Implementation and verification

The desktop composition root passes an optional parsed selection to
NotaMcpServer. Use declaring types for ordinary groups and explicit names
for shared track and transport controls. Intersect the published collection
with the enabled groups before applying user tools. No audio-thread work,
native changes, additional dependencies or persistent settings.

Exercise the existing HTTP transport with default, core, mixed and complete
selections. Compare the union to the enabled catalog, inspect safety hints,
call allowed and excluded tools, and measure compact protocol result bytes.
Test invalid arguments and dynamic user tool changes. Run Windows smoke tests.

## Windows Release results

On develop 22622ff6 with scripting enabled in the smoke harness, the SDK
serialized the following tools/list result pages before adding a test user
tool. This measurement excludes transport framing and model tokenization.

| Selection | Tools | UTF-8 bytes |
| --- | ---: | ---: |
| All named groups | 405 | 261,661 |
| Mixer and plug-ins | 48 | 17,327 |
| Core | 13 | 4,538 |
