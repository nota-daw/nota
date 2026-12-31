// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/plugins/Export.h"

#include <memory>

namespace nota::dsp {
class IPluginHost;
}

namespace nota::plugins {
// Evaluated by callers using the default Engine constructor, outside the runtime binary.
NOTA_PLUGINS_API std::shared_ptr<dsp::IPluginHost> defaultPluginHost();
} // namespace nota::plugins
