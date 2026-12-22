// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "nota/dsp/MacroTargets.h"

#include <atomic>
#include <cstdint>
#include <limits>
#include <memory>

namespace nota::dsp {

MacroTargets::Value MacroTargets::value(int32_t paramIndex) {
    for (const auto& [param, value] : values_)
        if (param == paramIndex) return value;
    values_.emplace_back(paramIndex, std::make_shared<std::atomic<float>>(std::numeric_limits<float>::quiet_NaN()));
    return values_.back().second;
}

} // namespace nota::dsp
