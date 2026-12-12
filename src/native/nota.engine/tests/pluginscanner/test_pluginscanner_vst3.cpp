// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Tests for the VST3 plugin format: removed default scan paths must not be rediscovered.

#include "fixtures/TempDir.h"

#include "nota/dsp/PluginContracts.h"
#include "nota/pluginscanner/PluginFormatRegistry.h"
#include "nota/pluginscanner/PluginScannerModule.h"

#include <cstdint>
#include <filesystem>
#include <string>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace {

TEST_CASE("Pluginscanner: VST3 removed default paths excluded from discovery") {
    const auto tmp = nota::test::makeTempDir("nota-test-pluginscanner-vst3-removed");
    nota::pluginscanner::registerBuiltinFormatBackends();
    auto cat = nota::pluginscanner::createCatalog(&nota::pluginscanner::PluginFormatRegistry::instance(), tmp.string());
    REQUIRE(cat != nullptr);

    cat->loadScanPathsOnce();
    const int32_t vst3Before = cat->scanPathCountFor("VST3");

    // Legacy behaviour kept: the block only runs when the platform exposes default VST3 paths.
    if (vst3Before > 0) {
        // Verify removed defaults are NOT discovered by the VST3 backend (bug fix).
        const std::string def0 = cat->scanPathAtFor("VST3", 0);
        CHECK(cat->removeScanPathFor("VST3", 0));
        CHECK(cat->isScanPathRemovedFor("VST3", def0));
        CHECK(!cat->isScanPathRemovedFor("VST2", def0));
        const auto vst3Backend = nota::pluginscanner::PluginFormatRegistry::instance().find("VST3");
        REQUIRE(vst3Backend != nullptr);
        const auto candidates = vst3Backend->discoverCandidates(cat->scanPathsFor("VST3"), {});
        for (const auto& c : candidates) {
            INFO("candidate " << c << " starts with removed default " << def0);
            CHECK(c.rfind(def0, 0) != 0);
        }
        CHECK(cat->restoreDefaultScanPaths("VST3") == 1);
    } else {
        INFO("no default VST3 scan paths on this platform; removal check skipped");
        SKIP();
    }

    std::filesystem::remove_all(tmp);
}

} // namespace
