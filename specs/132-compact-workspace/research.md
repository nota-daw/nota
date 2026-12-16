<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# Decisions

Reuse transport fit and overflow so compact controls remain accessible. Host MIDI commands in the editor to retain detached state. Audition through the native click renderer while stopped to preserve routing and avoid a second output device. Playback takes precedence. Sample thread CPU time by identity and difference cumulative readings off the callback. Do not infer worker load from an aggregate. Use private resident memory where available, with explicit unavailable states.
