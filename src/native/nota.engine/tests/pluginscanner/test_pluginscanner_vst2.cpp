// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Tests for the VST2 plugin format: worker probe scan and UTF-8 path handling.

#include "nota/plugins/PluginDescriptor.h"
#include "fixtures/BuiltinFormats.h"
#include "fixtures/TempDir.h"

#include "nota/core/Utf8Path.h"
#include "nota/plugins/PluginFormatRegistry.h"
#include "nota/pluginscanner/OutOfProcessScanner.h"
#include "nota/pluginscanner/PluginScannerModule.h"

#include <chrono>
#include <cstdint>
#include <filesystem>
#include <string>
#include <system_error>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace {

#if defined(NOTA_TEST_VST2_PROBE_DIR) && defined(NOTA_TEST_SCANWORKER)
TEST_CASE("Pluginscanner: VST2 worker probe scan") {
    REQUIRE(nota::test::ensureBuiltinFormatBackendsRegistered());
    const auto tmp = nota::test::makeTempDir("nota-test-pluginscanner-vst2-worker");
    const std::filesystem::path probeDir(NOTA_TEST_VST2_PROBE_DIR);
    if (std::filesystem::exists(probeDir) && std::filesystem::exists(NOTA_TEST_SCANWORKER)) {
        auto scanCat =
            nota::pluginscanner::createCatalog(&nota::plugins::PluginFormatRegistry::instance(), tmp.string());
        auto scanner = nota::pluginscanner::createScanner(
            scanCat, &nota::plugins::PluginFormatRegistry::instance(), NOTA_TEST_SCANWORKER);
        REQUIRE(scanCat != nullptr);
        REQUIRE(scanner != nullptr);
        const int32_t found = scanner->scanDirectory(probeDir.string());
        CHECK(found >= 1);
        nota::plugins::PluginDescriptor d;
        bool foundProbe = false;
        for (int32_t i = 0; i < scanCat->count(); ++i) {
            if (scanCat->descriptorAt(i, d) && d.formatName == "VST2" && d.name == "Nota VST2 Probe") {
                foundProbe = true;
                CHECK(d.format == nota::plugins::PluginFormatKind::Vst2);
                CHECK(d.isInstrument);
                CHECK(!d.identifier.empty());
                break;
            }
        }
        CHECK(foundProbe);
    } else {
        INFO("VST2 probe artifacts not built; worker probe scan skipped");
        SKIP();
    }
    std::filesystem::remove_all(tmp);
}
#endif

#if defined(NOTA_TEST_VST2_PROBE_DIR)
TEST_CASE("Pluginscanner: VST2 UTF-8 discovery with catalog round-trip") {
    REQUIRE(nota::test::ensureBuiltinFormatBackendsRegistered());
    const auto tmp = nota::test::makeTempDir("nota-test-pluginscanner-vst2-utf8");
    const auto probeSrcDir = nota::core::utf8ToPath(NOTA_TEST_VST2_PROBE_DIR);
    std::filesystem::path probeSrc;
    std::error_code ec;
    if (std::filesystem::is_directory(probeSrcDir, ec)) {
        for (const auto& entry : std::filesystem::directory_iterator(probeSrcDir, ec)) {
            const auto ext = nota::core::pathToUtf8(entry.path().extension());
            if (ext == ".vst" || ext == ".dll" || ext == ".so") {
                probeSrc = entry.path();
                break;
            }
        }
    }
    REQUIRE_FALSE(probeSrc.empty());

    const auto utf8Dir = tmp / nota::core::utf8ToPath("VST2_Café_żółć");
    std::filesystem::create_directories(utf8Dir, ec);
    const auto utf8Plugin =
        utf8Dir / nota::core::utf8ToPath("Nota_Café_żółć" + nota::core::pathToUtf8(probeSrc.extension()));
    std::filesystem::copy(probeSrc, utf8Plugin,
        std::filesystem::copy_options::recursive | std::filesystem::copy_options::overwrite_existing, ec);
    CHECK(!ec);

    auto vst2 = nota::plugins::PluginFormatRegistry::instance().find("VST2");
    REQUIRE(vst2 != nullptr);
    const auto found = vst2->discoverCandidates({nota::core::pathToUtf8(utf8Dir)}, "");
    REQUIRE(found.size() == 1);
    CHECK(vst2->candidateExists(found[0]));
    const auto mtime = std::filesystem::last_write_time(utf8Plugin, ec);
    CHECK(!ec);
    const int64_t expectedTs =
        static_cast<int64_t>(std::chrono::duration_cast<std::chrono::milliseconds>(mtime.time_since_epoch()).count());
    const int64_t actualTs = vst2->candidateTimestampMs(found[0]);
    CHECK(actualTs != 0);
    CHECK(actualTs == expectedTs);
    CHECK(vst2->candidateDisplayName(found[0]) == "Nota_Café_żółć");
    const auto descs =
        nota::pluginscanner::OutOfProcessScanner(NOTA_TEST_SCANWORKER).scanDescriptions("VST2", found[0]);
    REQUIRE(!descs.empty());
    CHECK(descs[0].fileOrIdentifier == found[0]);

    SECTION("Catalog round-trip") {
        const auto utf8Cfg = tmp / nota::core::utf8ToPath("cfg_Café_żółć");
        std::filesystem::create_directories(utf8Cfg, ec);
        auto utf8Cat = nota::pluginscanner::createCatalog(
            &nota::plugins::PluginFormatRegistry::instance(), nota::core::pathToUtf8(utf8Cfg));
        REQUIRE(utf8Cat != nullptr);
        utf8Cat->addDescriptor(descs[0]);
        utf8Cat->save();
        CHECK(std::filesystem::exists(utf8Cfg / "plugins.xml", ec));

        auto reloadedUtf8Cat = nota::pluginscanner::createCatalog(
            &nota::plugins::PluginFormatRegistry::instance(), nota::core::pathToUtf8(utf8Cfg));
        REQUIRE(reloadedUtf8Cat != nullptr);
        reloadedUtf8Cat->loadOnce();
        CHECK(reloadedUtf8Cat->count() == 1);
        nota::plugins::PluginDescriptor reloadedDesc;
        CHECK(reloadedUtf8Cat->descriptorAt(0, reloadedDesc));
        CHECK(reloadedDesc.fileOrIdentifier == found[0]);
    }

    std::filesystem::remove_all(tmp);
}
#endif

} // namespace
