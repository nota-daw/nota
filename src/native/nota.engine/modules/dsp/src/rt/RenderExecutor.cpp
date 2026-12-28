// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/dsp/rt/RenderExecutor.h"

namespace nota::dsp {

RenderExecutor::ThreadState& RenderExecutor::state() noexcept {
    static thread_local ThreadState st{};
    return st;
}

} // namespace nota::dsp
