// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Proves the CLAP scan backend compiles, links, and probes a real CLAP bundle
// without JUCE or nota_pluginscanner.

#include "nota/plugins/PluginDescriptor.h"
#include "discovery/FileFormatDiscovery.h"
#include "worker/Probes.h"
#include "nota/plugins/PluginFormatRegistry.h"

#include <string>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace {

TEST_CASE("CLAP scan backend probes a two-product bundle without JUCE") {
    nota::plugins::PluginFormatRegistry registry;
    nota::plugins::detail::registerClapFormatBackend(registry);

    const auto backend = registry.find("CLAP");
    REQUIRE(backend != nullptr);
    CHECK(backend->descriptor().kind == nota::plugins::PluginFormatKind::Clap);
    CHECK(backend->descriptor().isFileBased);
    CHECK(backend->descriptor().supportsOutOfProcessScan);
    CHECK_FALSE(backend->descriptor().supportsInProcessScan);

    const std::string probe = NOTA_TEST_CLAP_DIR "/nota-clap-probe.clap";
    REQUIRE(backend->candidateExists(probe));
    CHECK(backend->candidateTimestampMs(probe) != 0);

    std::vector<nota::plugins::PluginDescriptor> found;
    REQUIRE(nota::pluginscanner::worker::probeClap(probe, found));
    REQUIRE(found.size() == 2);
    CHECK(found[0].identifier == "CLAP:org.nota.probe.synth");
    CHECK(found[0].isInstrument);
    CHECK(found[0].numOutputChannels == 2);
    CHECK(found[1].identifier == "CLAP:org.nota.probe.gain");
    CHECK_FALSE(found[1].isInstrument);
    CHECK(found[1].numInputChannels == 2);
    CHECK(found[1].numOutputChannels == 2);
}

} // namespace
