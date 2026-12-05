// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "nota/core/ConfigFile.h"
#include "nota/core/DynamicModule.h"
#include "nota/core/EditorKeys.h"
#include "nota/core/Utf8Path.h"

#include <array>
#include <cstdint>
#include <cstdio>
#include <filesystem>
#include <string>

namespace {

int gFail = 0;

#define CHECK(cond)                                                                                                    \
    do {                                                                                                               \
        if (!(cond)) {                                                                                                 \
            std::fprintf(stderr, "FAIL %s:%d: %s\n", __FILE__, __LINE__, #cond);                                       \
            ++gFail;                                                                                                   \
        }                                                                                                              \
    } while (false)

void testConfigFile() {
    const auto tmpDir = std::filesystem::temp_directory_path() / "nota_core_test_cfg";
    std::filesystem::remove_all(tmpDir);
    const std::string prev = nota::core::cfgfile::dataDirOverride();
    nota::core::cfgfile::setDataDirOverride(tmpDir.string());
    CHECK(nota::core::cfgfile::dataDir() == tmpDir.string());
    const std::string file = (tmpDir / "test.json").string();
    CHECK(nota::core::cfgfile::writeFileAtomic(file, "{\"ok\":true}\n"));
    CHECK(nota::core::cfgfile::readFile(file) == "{\"ok\":true}\n");
    nota::core::cfgfile::setDataDirOverride(prev);
    std::filesystem::remove_all(tmpDir);
}

void testEditorKeys() {
    const std::array<int32_t, 2> keys = {' ', 'a'};
    nota::core::editorkeys::setClaimed(keys.data(), static_cast<int32_t>(keys.size()));
    CHECK(nota::core::editorkeys::claims(' '));
    CHECK(nota::core::editorkeys::claims('a'));
    CHECK(nota::core::editorkeys::claims('A'));
    CHECK(!nota::core::editorkeys::claims('b'));
    CHECK(!nota::core::editorkeys::claims(0));

    nota::core::editorkeys::push('a', true);
    nota::core::editorkeys::push(' ', false);

    std::array<int32_t, 4> outChars{};
    std::array<uint8_t, 4> outDown{};
    const int32_t n =
        nota::core::editorkeys::drain(outChars.data(), outDown.data(), static_cast<int32_t>(outChars.size()));
    CHECK(n == 2);
    CHECK(outChars[0] == 'A' && outDown[0] == 1);
    CHECK(outChars[1] == ' ' && outDown[1] == 0);
    CHECK(nota::core::editorkeys::drain(outChars.data(), outDown.data(), static_cast<int32_t>(outChars.size())) == 0);

    nota::core::editorkeys::setClaimed(nullptr, 0);
    CHECK(!nota::core::editorkeys::claims('a'));
}

void testDynamicModule() {
    nota::core::DynamicModule mod;
    CHECK(!mod.isLoaded());
    std::string err;
    CHECK(!mod.open("", false, err));
    CHECK(!err.empty());
    CHECK(!mod.open("/nonexistent/nota_missing_plugin.vst", true, err));
    CHECK(!err.empty());
    CHECK(!nota::core::DynamicModule::preload("/nonexistent/nota_missing_plugin.vst", false, err));
    CHECK(!err.empty());
    CHECK(mod.symbol("VSTPluginMain") == nullptr);

#if defined(NOTA_TEST_VST2_PROBE_DIR)
    std::error_code ec;
    const std::filesystem::path probeDir(NOTA_TEST_VST2_PROBE_DIR);
    if (std::filesystem::exists(probeDir, ec)) {
        for (const auto& entry : std::filesystem::directory_iterator(probeDir, ec)) {
            const std::filesystem::path p = entry.path();
            const bool isDir = entry.is_directory(ec);
            if (!nota::core::DynamicModule::preload(p.string(), isDir, err)) {
                CHECK(false);
                continue;
            }
            nota::core::DynamicModule loaded;
            CHECK(loaded.open(p.string(), isDir, err));
            CHECK(loaded.isLoaded());
            CHECK(loaded.symbol("VSTPluginMain") != nullptr);
            nota::core::DynamicModule moved(std::move(loaded));
            CHECK(!loaded.isLoaded());
            CHECK(moved.isLoaded());
            CHECK(moved.symbol("VSTPluginMain") != nullptr);
            moved.close();
            CHECK(!moved.isLoaded());
            break;
        }
    }
#endif
}

void testUtf8Path() {
    const auto base = std::filesystem::temp_directory_path() / nota::core::utf8ToPath("nota_core_test_utf8_Café_żółć");
    std::filesystem::remove_all(base);

    const std::string baseUtf8 = nota::core::pathToUtf8(base);
    CHECK(!nota::core::isDirectoryUtf8(baseUtf8));
    CHECK(!nota::core::isDirectoryUtf8(""));

    const auto nested = nota::core::utf8ToPath(baseUtf8 + "/sub_é_łódź");
    std::filesystem::create_directories(nested);
    const std::string nestedUtf8 = nota::core::pathToUtf8(nested);
    CHECK(nota::core::isDirectoryUtf8(baseUtf8));
    CHECK(nota::core::isDirectoryUtf8(nestedUtf8));

    const std::string cfgUtf8 = nestedUtf8 + "/plügïn_é.json";
    CHECK(nota::core::cfgfile::writeFileAtomic(cfgUtf8, "{\"utf8\":true}\n"));
    CHECK(nota::core::cfgfile::readFile(cfgUtf8) == "{\"utf8\":true}\n");
    CHECK(!nota::core::isDirectoryUtf8(cfgUtf8));
    CHECK(nota::core::pathToUtf8(nota::core::utf8ToPath("Café/plügïn_é_żółć.dll")) == "Café/plügïn_é_żółć.dll");

    std::filesystem::remove_all(base);
}

} // namespace

int main() {
    testConfigFile();
    testEditorKeys();
    testUtf8Path();
    testDynamicModule();
    return gFail == 0 ? 0 : 1;
}
