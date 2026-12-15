<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# Engine contracts

- `nota_transport_set_click_preview` accepts the zero-based bar of a meter marker. Pass -1 to stop. Playback and count-in take priority over audition. The preview advances a private phase using the current samples per beat and the region length, and reads the current graph each block.
- `nota_transport_click_preview_step` returns the zero-based pad, or -1 while idle. The managed transport exposes SetClickPreview and ClickPreviewStep.
- `nota_engine_audio_thread_cpu_seconds` writes cumulative CPU seconds in callback then worker order. It returns the count written, or zero without writing if capacity is insufficient. Unavailable readings are NaN. EngineDiagnostics.ReadAudioThreadCpuSeconds reads on the control thread. The callback publishes an identity without sampling OS counters.
- `ISystemUsageReader` supplies system counters independently on a background thread. Each window has its own reader. Missing core relationships remain unknown. The memory breakdown subtracts private resident bytes from system usage and never adds shared working sets together.
