// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// MacroTargets — the value a rack macro last gave each mapped parameter of a rack's child.

#pragma once

#include "nota/dsp/Export.h"

#include <atomic>
#include <cstdint>
#include <memory>
#include <utility>
#include <vector>

namespace nota::dsp {

// Undo swaps a rack but keeps its children, so what a macro last wrote has to live with the
// child: the edit being undone may have dropped the mapping, the chain or the rack that wrote
// it (#1378). NaN until a macro has driven the parameter.
class NOTA_DSP_API MacroTargets {
  public:
    using Value = std::shared_ptr<std::atomic<float>>;

    MacroTargets() = default;
    // A copied device is another target: nothing has driven it yet.
    MacroTargets(const MacroTargets&) noexcept {}
    MacroTargets& operator=(const MacroTargets&) noexcept { return *this; }
    ~MacroTargets() = default;

    // Control thread only; the returned value may be written from any thread.
    Value value(int32_t paramIndex);

  private:
    std::vector<std::pair<int32_t, Value>> values_;
};

} // namespace nota::dsp
