// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "worker/Probes.h"
#include "nota/plugins/PluginDescriptor.h"
#include <string>
#include <vector>
#include "nota/core/DynamicModule.h"
#include "nota/core/Utf8Path.h"
#include "SimpleXml.h"
#if !defined(_WIN32) && !defined(__clang__) && !defined(__cdecl)
#define __cdecl
#endif
#include <vst.h>
#include <algorithm>
#include <cctype>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <utility>

namespace nota::pluginscanner::worker {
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

plugins::PluginDescriptor buildDescriptor(
    vst_effect_t* effect, const std::string& candidateId, std::string nameOverride, int32_t uidOverride, bool isShell) {
    plugins::PluginDescriptor desc;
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
    desc.format = plugins::PluginFormatKind::Vst2;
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
    desc.identifier = plugins::detail::computePluginIdentifier(desc);
    return desc;
}

} // namespace
bool probeVst2(const std::string& candidateId, std::vector<plugins::PluginDescriptor>& outDescriptors) {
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
    const int32_t cat = static_cast<int32_t>(effect->control(effect, VST_EFFECT_OPCODE_CATEGORY, 0, 0, nullptr, 0.0f));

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
} // namespace nota::pluginscanner::worker
