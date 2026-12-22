// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include <cstdint>

namespace nota::io::audio {

// How the miniaudio driver negotiates the device block (#1385).
//
// miniaudio's PulseAudio/PipeWire backend maps `periods` into the stream's tlength
// and fragsize: tlength = periodSizeInFrames * periods. The server rounds the result
// to its own fragment quantum, and with a period count of 3 (miniaudio's
// MA_DEFAULT_PERIODS) the rounded target lands right where the callback cadence and
// the server's quantum fight, which shows up as periodic crackle and dropouts on
// interfaces such as the PreSonus AudioBox 1818VSL. One period asks the server for a
// single continuous target instead, which it rounds cleanly.
//
// The count is fixed per platform: changing it between device restarts is not safe,
// because the driver reports the resulting block size to the engine and the render
// buffers are sized once from it.
struct MiniaudioBufferPolicy {
#if defined(_WIN32)
    // WASAPI's shared-mode event-driven endpoint rounds a 1-period buffer to the
    // driver's own granularity anyway, and 3 periods is the long-standing Windows
    // behaviour: leave it alone.
    static constexpr uint32_t periods = 3;
#else
    // Linux (PulseAudio/PipeWire and ALSA): a single period per device.
    static constexpr uint32_t periods = 1;
#endif
};

} // namespace nota::io::audio