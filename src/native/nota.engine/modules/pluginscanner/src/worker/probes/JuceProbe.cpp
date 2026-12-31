// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "worker/Probes.h"
#include "nota/plugins/PluginDescriptor.h"
#include <juce_audio_processors/juce_audio_processors.h>
#include <cstddef>
#include <mutex>
#include <string>
#include <vector>

namespace nota::pluginscanner::worker {
namespace {
juce::AudioPluginFormat* findWorkerJuceFormat(const juce::String& name) {
    static juce::AudioPluginFormatManager manager;
    static std::once_flag once;
    std::call_once(once, [] { juce::addDefaultFormatsToManager(manager); });
    for (auto* format : manager.getFormats()) {
        if (format != nullptr && format->getName() == name) return format;
    }
    return nullptr;
}
void ensureWorkerGuiInit() {
    // AU/VST3 probing inside nota-scanworker touches CoreFoundation / platform run loops.
    static const bool primed = [] {
        struct DeletedAtShutdownPrimer final : juce::DeletedAtShutdown {};
        const DeletedAtShutdownPrimer primer;
        (void)primer;
        return true;
    }();
    (void)primed;
    static juce::ScopedJuceInitialiser_GUI init;
    (void)init;
}

plugins::PluginFormatKind formatKindFromName(const juce::String& name) noexcept {
    if (name == "VST3") return plugins::PluginFormatKind::Vst3;
    if (name == "AudioUnit") return plugins::PluginFormatKind::AudioUnit;
    return plugins::PluginFormatKind::Unknown;
}

plugins::PluginDescriptor toPluginDescriptor(const juce::PluginDescription& jdesc) {
    plugins::PluginDescriptor out;
    out.identifier = jdesc.createIdentifierString().toStdString();
    out.name = jdesc.name.toStdString();
    out.descriptiveName = jdesc.descriptiveName.toStdString();
    out.formatName = jdesc.pluginFormatName.toStdString();
    out.format = formatKindFromName(jdesc.pluginFormatName);
    out.category = jdesc.category.toStdString();
    out.manufacturerName = jdesc.manufacturerName.toStdString();
    out.version = jdesc.version.toStdString();
    out.fileOrIdentifier = jdesc.fileOrIdentifier.toStdString();
    if (auto xml = jdesc.createXml()) {
        out.serializedXml = xml->toString(juce::XmlElement::TextFormat().singleLine()).toStdString();
    }
    out.uniqueId = jdesc.uniqueId;
    out.deprecatedUid = jdesc.deprecatedUid;
    out.isInstrument = jdesc.isInstrument;
    out.numInputChannels = jdesc.numInputChannels;
    out.numOutputChannels = jdesc.numOutputChannels;
    out.hasSharedContainer = jdesc.hasSharedContainer;
    out.hasAra = jdesc.hasARAExtension;
    return out;
}

bool probeJuce(const char* id, const std::string& candidateId, std::vector<plugins::PluginDescriptor>& outDescriptors) {
    ensureWorkerGuiInit();
    auto* format = findWorkerJuceFormat(juce::String::fromUTF8(id));
    if (format == nullptr) return false;

    juce::OwnedArray<juce::PluginDescription> found;
    format->findAllTypesForFile(found, juce::String::fromUTF8(candidateId.c_str()));
    outDescriptors.reserve(outDescriptors.size() + static_cast<size_t>(found.size()));
    for (const auto* jdesc : found) {
        if (jdesc != nullptr) outDescriptors.push_back(toPluginDescriptor(*jdesc));
    }
    return true;
}

} // namespace

bool probeVst3(const std::string& path, Products& out) {
    return probeJuce("VST3", path, out);
}
#if JUCE_MAC
bool probeAudioUnit(const std::string& path, Products& out) {
    return probeJuce("AudioUnit", path, out);
}
#endif
} // namespace nota::pluginscanner::worker
