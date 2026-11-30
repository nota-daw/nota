// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Vst2ScanBackend — JUCE-free VST2 format discovery & out-of-process worker probing via Xaymar/vst2sdk.

#pragma once

namespace nota::pluginscanner {
class PluginFormatRegistry;
} // namespace nota::pluginscanner

namespace nota::pluginscanner::detail {

void registerVst2FormatBackend(PluginFormatRegistry& registry);

} // namespace nota::pluginscanner::detail
