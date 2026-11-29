// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "backends/vst2/Vst2ScanBackend.h"

#include "nota/core/DynamicModule.h"
#include "nota/core/Utf8Path.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/pluginscanner/IPluginFormatBackend.h"
#include "nota/pluginscanner/PluginFormatRegistry.h"
#include "xml/SimpleXml.h"

#if !defined(_WIN32) && !defined(__clang__) && !defined(__cdecl)
#define __cdecl
#endif
#include <vst.h>

#include <algorithm>
#include <chrono>
#include <cctype>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <filesystem>
#include <memory>
#include <set>
#include <sstream>
#include <string>
#include <string_view>
#include <system_error>
#include <vector>

#if defined(_WIN32)
#ifndef NOMINMAX
#define NOMINMAX
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>
#endif

namespace nota::pluginscanner::detail {
namespace {

constexpr int32_t kVst2MagicNumber = 0x56737450; // 'VstP'
using Vst2EntryPoint = vst_effect_t*(VST_FUNCTION_INTERFACE*)(vst_host_callback_t);

thread_local int32_t g_probeContainerUid = 0;

struct ScopedContainerUid {
    explicit ScopedContainerUid(int32_t uid) noexcept : prev_(g_probeContainerUid) { g_probeContainerUid = uid; }
    ~ScopedContainerUid() { g_probeContainerUid = prev_; }
    ScopedContainerUid(const ScopedContainerUid&) = delete;
    ScopedContainerUid& operator=(const ScopedContainerUid&) = delete;

  private:
    int32_t prev_ = 0;
};

intptr_t VST_FUNCTION_INTERFACE scanHostCallback(
    vst_effect_t*, int32_t opcode, int32_t, int64_t, const char* pStr, float) {
    switch (opcode) {
    case VST_HOST_OPCODE_VST_VERSION: return VST_VERSION_2_4_0_0;
    case VST_HOST_OPCODE_CURRENT_EFFECT_ID: return static_cast<intptr_t>(g_probeContainerUid);
    case VST_HOST_OPCODE_GET_SAMPLE_RATE: return 44100;
    case VST_HOST_OPCODE_GET_BLOCK_SIZE: return 512;
    case VST_HOST_OPCODE_VENDOR_NAME:
    case VST_HOST_OPCODE_PRODUCT_NAME:
        if (pStr != nullptr) {
            std::snprintf(const_cast<char*>(pStr), 32, "%s", "Nota");
            return VST_STATUS_TRUE;
        }
        return VST_STATUS_FALSE;
    case VST_HOST_OPCODE_VENDOR_VERSION: return VST_VERSION_2_4_0_0;
    case VST_HOST_OPCODE_SUPPORTS:
        if (pStr != nullptr && std::strcmp(pStr, "shellCategory") == 0) return VST_STATUS_TRUE;
        return VST_STATUS_FALSE;
    default: return 0;
    }
}

std::string trimCString(const char* buf, size_t maxLen) {
    if (buf == nullptr) return {};
    size_t len = 0;
    while (len < maxLen && buf[len] != '\0') ++len;
    std::string out(buf, len);
    while (!out.empty() && std::isspace(static_cast<unsigned char>(out.front())) != 0) out.erase(out.begin());
    while (!out.empty() && std::isspace(static_cast<unsigned char>(out.back())) != 0) out.pop_back();
    return out;
}

std::string lowerAscii(std::string_view s) {
    std::string out;
    out.reserve(s.size());
    for (char ch : s) out.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(ch))));
    return out;
}

bool hasVst2Extension(const std::filesystem::path& p) {
    const std::string ext = lowerAscii(core::pathToUtf8(p.extension()));
#if defined(__APPLE__)
    return ext == ".vst";
#elif defined(_WIN32)
    return ext == ".dll";
#else
    return ext == ".so";
#endif
}

void appendUnique(std::vector<std::string>& out, const std::string& value) {
    if (value.empty()) return;
    if (std::find(out.begin(), out.end(), value) == out.end()) out.push_back(value);
}

#if defined(_WIN32)
std::string envVarUtf8(const wchar_t* wideName) {
    if (const wchar_t* w = ::_wgetenv(wideName); w != nullptr && *w != L'\0') {
        return core::pathToUtf8(std::filesystem::path(w));
    }
    return {};
}
#endif

void appendVstPathEnv(std::vector<std::string>& out) {
#if defined(_WIN32)
    const std::string envStr = envVarUtf8(L"VST_PATH");
    if (envStr.empty()) return;
    constexpr char kDelim = ';';
#else
    const char* env = std::getenv("VST_PATH");
    if (env == nullptr || *env == '\0') return;
    const std::string envStr(env);
    constexpr char kDelim = ':';
#endif
    std::istringstream ss(envStr);
    std::string token;
    while (std::getline(ss, token, kDelim)) {
        if (!token.empty()) appendUnique(out, token);
    }
}

#if defined(_WIN32)
std::string readWinRegistryVstPath() {
    HKEY key = nullptr;
    if (::RegOpenKeyExW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\VST", 0, KEY_READ, &key) != ERROR_SUCCESS) return {};
    wchar_t buf[1024]{};
    DWORD bytes = sizeof(buf);
    DWORD type = 0;
    const LONG rc = ::RegQueryValueExW(key, L"VSTPluginsPath", nullptr, &type, reinterpret_cast<LPBYTE>(buf), &bytes);
    ::RegCloseKey(key);
    if (rc != ERROR_SUCCESS || (type != REG_SZ && type != REG_EXPAND_SZ)) return {};
    return core::pathToUtf8(std::filesystem::path(buf));
}
#endif

std::string formatVstVersion(int32_t raw) {
    if (raw <= 0) return {};
    if (raw >= 1000) {
        const int32_t major = raw / 1000;
        const int32_t minor = (raw / 100) % 10;
        const int32_t rev = (raw / 10) % 10;
        const int32_t patch = raw % 10;
        return std::to_string(major) + "." + std::to_string(minor) + "." + std::to_string(rev) + "." +
               std::to_string(patch);
    }
    return std::to_string(raw);
}

std::string categoryName(int32_t cat, bool isInstrument) {
    switch (cat) {
    case VST_EFFECT_CATEGORY_EFFECT: return "Effect";
    case VST_EFFECT_CATEGORY_INSTRUMENT: return "Synth";
    case VST_EFFECT_CATEGORY_METERING: return "Analysis";
    case VST_EFFECT_CATEGORY_MASTERING: return "Mastering";
    case VST_EFFECT_CATEGORY_SPATIAL: return "Spacializer";
    case VST_EFFECT_CATEGORY_DELAY_OR_ECHO: return "RoomFx";
    case VST_EFFECT_CATEGORY_EXTERNAL: return "SurroundFx";
    case VST_EFFECT_CATEGORY_RESTORATION: return "Restoration";
    case VST_EFFECT_CATEGORY_OFFLINE: return "OfflineProcess";
    case VST_EFFECT_CATEGORY_CONTAINER: return "Shell";
    case VST_EFFECT_CATEGORY_WAVEGENERATOR: return "Generator";
    default: return isInstrument ? "Synth" : "Effect";
    }
}

dsp::PluginDescriptor buildDescriptor(
    vst_effect_t* effect, const std::string& candidateId, std::string nameOverride, int32_t uidOverride, bool isShell) {
    dsp::PluginDescriptor desc;
    char buf[128]{};
    if (nameOverride.empty()) {
        effect->control(effect, VST_EFFECT_OPCODE_NAME, 0, 0, buf, 0.0f);
        nameOverride = trimCString(buf, sizeof(buf));
    }
    if (nameOverride.empty()) {
        std::memset(buf, 0, sizeof(buf));
        effect->control(effect, VST_EFFECT_OPCODE_PRODUCT_NAME, 0, 0, buf, 0.0f);
        nameOverride = trimCString(buf, sizeof(buf));
    }
    if (nameOverride.empty()) nameOverride = core::pathToUtf8(core::utf8ToPath(candidateId).stem());

    char vendorBuf[128]{};
    effect->control(effect, VST_EFFECT_OPCODE_VENDOR_NAME, 0, 0, vendorBuf, 0.0f);
    std::string vendor = trimCString(vendorBuf, sizeof(vendorBuf));

    const intptr_t catRaw = effect->control(effect, VST_EFFECT_OPCODE_CATEGORY, 0, 0, nullptr, 0.0f);
    const int32_t cat = static_cast<int32_t>(catRaw);
    const bool isInstrument =
        (effect->flags & VST_EFFECT_FLAG_INSTRUMENT) != 0 || cat == VST_EFFECT_CATEGORY_INSTRUMENT;

    const intptr_t vendorVer = effect->control(effect, VST_EFFECT_OPCODE_VENDOR_VERSION, 0, 0, nullptr, 0.0f);
    const int32_t verRaw = vendorVer > 0 ? static_cast<int32_t>(vendorVer) : effect->version;

    desc.name = std::move(nameOverride);
    desc.descriptiveName = desc.name;
    desc.formatName = "VST2";
    desc.format = dsp::PluginFormatKind::Vst2;
    desc.category = categoryName(cat, isInstrument);
    desc.manufacturerName = std::move(vendor);
    desc.version = formatVstVersion(verRaw);
    desc.fileOrIdentifier = candidateId;
    desc.uniqueId = uidOverride != 0 ? uidOverride : effect->unique_id;
    desc.deprecatedUid = desc.uniqueId;
    desc.isInstrument = isInstrument;
    desc.numInputChannels = std::max<int32_t>(0, effect->num_inputs);
    desc.numOutputChannels = std::max<int32_t>(0, effect->num_outputs);
    desc.hasSharedContainer = isShell;
    desc.identifier = computePluginIdentifier(desc);
    return desc;
}

class Vst2ScanBackend final : public IPluginFormatBackend {
  public:
    dsp::PluginFormatDescriptor descriptor() const override { return dsp::vst2FormatDescriptor(); }
    bool isFileBased() const override { return true; }
    bool hasDefaultScanPathBackfill() const override { return true; }

    std::vector<std::string> defaultSearchPaths() const override {
        std::vector<std::string> out;
#if defined(__APPLE__)
        if (const char* home = std::getenv("HOME"); home != nullptr && *home != '\0') {
            appendUnique(out, (std::filesystem::path(home) / "Library" / "Audio" / "Plug-Ins" / "VST").string());
        }
        appendUnique(out, "/Library/Audio/Plug-Ins/VST");
#elif defined(_WIN32)
        appendUnique(out, readWinRegistryVstPath());
        if (const std::string pf = envVarUtf8(L"ProgramFiles"); !pf.empty()) {
            const auto pfPath = core::utf8ToPath(pf);
            appendUnique(out, core::pathToUtf8(pfPath / "Steinberg" / "VstPlugins"));
            appendUnique(out, core::pathToUtf8(pfPath / "VstPlugins"));
        }
        if (const std::string cpf = envVarUtf8(L"CommonProgramFiles"); !cpf.empty()) {
            appendUnique(out, core::pathToUtf8(core::utf8ToPath(cpf) / "VST2"));
        }
#else
        if (const char* home = std::getenv("HOME"); home != nullptr && *home != '\0') {
            appendUnique(out, (std::filesystem::path(home) / ".vst").string());
        }
        appendUnique(out, "/usr/local/lib/vst");
        appendUnique(out, "/usr/lib/vst");
#endif
        appendVstPathEnv(out);
        return out;
    }

    std::vector<std::string> discoverCandidates(
        const std::vector<std::string>& searchPaths, const std::string& onlyDir) const override {
        std::vector<std::string> roots;
        if (!onlyDir.empty()) {
            roots.push_back(onlyDir);
        } else {
            roots = searchPaths;
        }

        std::vector<std::string> out;
        std::set<std::string> seen;
        std::error_code ec;
        for (const auto& root : roots) {
            if (root.empty()) continue;
            const std::filesystem::path rootPath = core::utf8ToPath(root);
            if (!std::filesystem::exists(rootPath, ec)) continue;
            if (!std::filesystem::is_directory(rootPath, ec)) {
                if (hasVst2Extension(rootPath)) {
                    const std::string utf8 = core::pathToUtf8(rootPath);
                    if (seen.insert(utf8).second) out.push_back(utf8);
                }
                continue;
            }

            std::filesystem::recursive_directory_iterator it(
                rootPath, std::filesystem::directory_options::skip_permission_denied, ec);
            for (const std::filesystem::recursive_directory_iterator end; it != end; it.increment(ec)) {
                if (ec) {
                    ec.clear();
                    continue;
                }
                const auto& entryPath = it->path();
                if (!hasVst2Extension(entryPath)) continue;
                const bool isDir = it->is_directory(ec);
                const bool isFile = !isDir && it->is_regular_file(ec);
                if (isDir || isFile) {
                    const std::string utf8 = core::pathToUtf8(entryPath);
                    if (seen.insert(utf8).second) out.push_back(utf8);
                }
                if (isDir) it.disable_recursion_pending();
            }
        }
        return out;
    }

    bool candidateExists(const std::string& candidateId) const override {
        std::error_code ec;
        return !candidateId.empty() && std::filesystem::exists(core::utf8ToPath(candidateId), ec);
    }

    int64_t candidateTimestampMs(const std::string& candidateId) const override {
        if (candidateId.empty()) return 0;
        const std::filesystem::path p = core::utf8ToPath(candidateId);
        if (!p.is_absolute()) return 0;
        std::error_code ec;
        if (!std::filesystem::exists(p, ec)) return 0;
        const auto mtime = std::filesystem::last_write_time(p, ec);
        if (ec) return 0;
        return static_cast<int64_t>(
            std::chrono::duration_cast<std::chrono::milliseconds>(mtime.time_since_epoch()).count());
    }

    std::string candidateDisplayName(const std::string& candidateId) const override {
        if (candidateId.empty()) return {};
        return core::pathToUtf8(core::utf8ToPath(candidateId).stem());
    }

    bool probeInWorker(
        const std::string& candidateId, std::vector<dsp::PluginDescriptor>& outDescriptors) const override {
        if (candidateId.empty()) return false;
        core::DynamicModule mod;
        std::string err;
        const bool isBundle = core::isDirectoryUtf8(candidateId);
        if (!mod.open(candidateId, isBundle, err)) return false;

        void* sym = mod.symbol("VSTPluginMain");
        if (sym == nullptr) sym = mod.symbol("main_macho");
        if (sym == nullptr) sym = mod.symbol("MAIN");
        if (sym == nullptr) sym = mod.symbol("main");
        if (sym == nullptr) return false;

        Vst2EntryPoint entry = nullptr;
        std::memcpy(&entry, &sym, sizeof(entry));
        if (entry == nullptr) return false;

        vst_effect_t* effect = nullptr;
        {
            const ScopedContainerUid guard(0);
            effect = entry(&scanHostCallback);
        }
        if (effect == nullptr || effect->magic_number != kVst2MagicNumber || effect->control == nullptr) return false;

        effect->control(effect, VST_EFFECT_OPCODE_INITIALIZE, 0, 0, nullptr, 0.0f);
        const int32_t cat =
            static_cast<int32_t>(effect->control(effect, VST_EFFECT_OPCODE_CATEGORY, 0, 0, nullptr, 0.0f));

        if (cat == VST_EFFECT_CATEGORY_CONTAINER) {
            bool anySub = false;
            for (int32_t i = 0; i < 512; ++i) {
                char subName[128]{};
                const intptr_t nextIdRaw =
                    effect->control(effect, VST_EFFECT_OPCODE_CONTAINER_NEXT_EFFECT_ID, 0, 0, subName, 0.0f);
                const int32_t subUid = static_cast<int32_t>(nextIdRaw);
                const std::string trimmed = trimCString(subName, sizeof(subName));
                if (subUid == 0 && trimmed.empty()) break;

                core::DynamicModule subMod;
                std::string subErr;
                vst_effect_t* subFx = nullptr;
                if (subMod.open(candidateId, isBundle, subErr)) {
                    const ScopedContainerUid subGuard(subUid);
                    subFx = entry(&scanHostCallback);
                    if (subFx != nullptr && subFx->magic_number == kVst2MagicNumber && subFx->control != nullptr) {
                        subFx->control(subFx, VST_EFFECT_OPCODE_INITIALIZE, 0, 0, nullptr, 0.0f);
                        outDescriptors.push_back(buildDescriptor(subFx, candidateId, trimmed, subUid, true));
                        subFx->control(subFx, VST_EFFECT_OPCODE_DESTROY, 0, 0, nullptr, 0.0f);
                        anySub = true;
                    }
                }
            }
            if (!anySub) outDescriptors.push_back(buildDescriptor(effect, candidateId, {}, 0, true));
        } else {
            outDescriptors.push_back(buildDescriptor(effect, candidateId, {}, 0, false));
        }

        effect->control(effect, VST_EFFECT_OPCODE_DESTROY, 0, 0, nullptr, 0.0f);
        return true;
    }
};

} // namespace

void registerVst2FormatBackend(PluginFormatRegistry& registry) {
    registry.registerBackend(std::make_shared<Vst2ScanBackend>());
}

} // namespace nota::pluginscanner::detail
