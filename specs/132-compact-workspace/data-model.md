<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# Data model

A monitor sample records monotonic time, buffer usage, xruns since the previous reading, device format, process CPU, system counters and audio thread rates. A paused snapshot retains its own timeline. Logical CPU identity includes the physical group. Click preview owns its cursor independently of song position. Existing clip commands and recording mode remain authoritative.
