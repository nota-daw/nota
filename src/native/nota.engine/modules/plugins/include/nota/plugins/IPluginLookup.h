// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/plugins/PluginDescriptor.h"

#include <cstdint>

namespace nota::plugins {

// Hosts copy descriptors on the control thread. A scan may replace the underlying entries.
class IPluginLookup {
  public:
    virtual ~IPluginLookup() = default;
    virtual bool descriptorAt(int32_t index, PluginDescriptor& out) const = 0;
    virtual bool descriptorOfId(const char* identifier, PluginDescriptor& out) const = 0;
};

} // namespace nota::plugins
