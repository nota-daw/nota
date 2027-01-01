// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/plugins/IPluginLookup.h"
#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/PluginHostImpl.h"

#include "hosting/PluginCommon.h"
#include "hosting/PluginEffect.h"
#include "hosting/PluginInstrument.h"
#include "hosting/PluginLoader.h"
#include "hosting/SharedEditorGui.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/Instrument.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/plugins/PluginHostBackendRegistry.h"

#include <cstdint>
#include <memory>
#include <string>
#include <utility>

namespace nota::plugins {

PluginHostImpl::PluginHostImpl(
    std::shared_ptr<const plugins::IPluginLookup> catalog, PluginHostBackendRegistry* registry)
    : catalog_(std::move(catalog)), registry_(registry) {
    if (registry_ == nullptr) {
        registerBuiltinHostBackends();
        registry_ = &PluginHostBackendRegistry::instance();
    }
}

PluginHostImpl::PluginHostImpl(
    std::shared_ptr<const plugins::IPluginLookup> catalog, std::shared_ptr<PluginHostBackendRegistry> registry)
    : catalog_(std::move(catalog)), registryOwner_(std::move(registry)), registry_(registryOwner_.get()) {
    if (registry_ == nullptr) {
        registerBuiltinHostBackends();
        registry_ = &PluginHostBackendRegistry::instance();
    }
}

PluginHostImpl::~PluginHostImpl() = default;

namespace {

// A VST or Audio Unit identifier is format-name-file hash-unique id; the name may hold dashes itself.
// A CLAP or LV2 one is format:id and holds no name.
std::string nameInIdentifier(const std::string& identifier) {
    const auto first = identifier.find('-');
    const auto last = identifier.rfind('-');
    if (first == std::string::npos || last == first || identifier.find(':') < first) return identifier;
    const auto hash = identifier.rfind('-', last - 1);
    return hash > first + 1 ? identifier.substr(first + 1, hash - first - 1) : identifier;
}

plugins::PluginDescriptor missingDescriptor(const std::string& identifier, const std::string& name) {
    plugins::PluginDescriptor desc;
    desc.identifier = identifier;
    desc.name = name.empty() ? nameInIdentifier(identifier) : name;
    return desc;
}

} // namespace

std::shared_ptr<const plugins::IPluginLookup> PluginHostImpl::catalog() const {
    return catalog_;
}

PluginHostBackendRegistry& PluginHostImpl::backendRegistry() const noexcept {
    return registry_ != nullptr ? *registry_ : PluginHostBackendRegistry::instance();
}

std::shared_ptr<dsp::Instrument> PluginHostImpl::createInstrument(
    int32_t catalogIndex, double sampleRate, int32_t maxBlock) {
    const auto cat = catalog();
    plugins::PluginDescriptor desc;
    if (!detail::catalogDescriptionByIndex(cat, catalogIndex, true, desc)) return nullptr;
    return std::make_shared<detail::PluginInstrument>(
        desc, sampleRate, maxBlock, backendRegistry(), cat, registryOwner_);
}

std::shared_ptr<dsp::Device> PluginHostImpl::createEffect(int32_t catalogIndex, double sampleRate, int32_t maxBlock) {
    const auto cat = catalog();
    plugins::PluginDescriptor desc;
    if (!detail::catalogDescriptionByIndex(cat, catalogIndex, false, desc)) return nullptr;
    return std::make_shared<detail::PluginEffect>(desc, sampleRate, maxBlock, backendRegistry(), cat, registryOwner_);
}

std::shared_ptr<dsp::Instrument> PluginHostImpl::createInstrumentById(
    const std::string& identifier, double sampleRate, int32_t maxBlock) {
    const auto cat = catalog();
    plugins::PluginDescriptor desc;
    if (!detail::catalogDescriptionById(cat, identifier, true, desc)) return nullptr;
    return std::make_shared<detail::PluginInstrument>(
        desc, sampleRate, maxBlock, backendRegistry(), cat, registryOwner_);
}

std::shared_ptr<dsp::Device> PluginHostImpl::createEffectById(
    const std::string& identifier, double sampleRate, int32_t maxBlock) {
    const auto cat = catalog();
    plugins::PluginDescriptor desc;
    if (!detail::catalogDescriptionById(cat, identifier, false, desc)) return nullptr;
    return std::make_shared<detail::PluginEffect>(desc, sampleRate, maxBlock, backendRegistry(), cat, registryOwner_);
}

std::shared_ptr<dsp::Device> PluginHostImpl::createMissingEffect(
    const std::string& identifier, const std::string& name, double sampleRate, int32_t maxBlock) {
    if (identifier.empty()) return nullptr;
    return std::make_shared<detail::PluginEffect>(
        missingDescriptor(identifier, name), sampleRate, maxBlock, backendRegistry(), catalog(), registryOwner_);
}

std::shared_ptr<dsp::Instrument> PluginHostImpl::createMissingInstrument(
    const std::string& identifier, const std::string& name, double sampleRate, int32_t maxBlock) {
    if (identifier.empty()) return nullptr;
    return std::make_shared<detail::PluginInstrument>(
        missingDescriptor(identifier, name), sampleRate, maxBlock, backendRegistry(), catalog(), registryOwner_);
}

dsp::PluginLoadsServiced PluginHostImpl::servicePluginLoads() {
    const auto s = detail::PluginLoader::instance().service();
    bool latencyChanged = false;
    for (const auto& backend : backendRegistry().orderedBackends()) { latencyChanged |= backend->serviceMainThread(); }
    return dsp::PluginLoadsServiced{s.changed, s.attached, latencyChanged};
}

int32_t PluginHostImpl::pendingPluginLoads() const {
    return detail::PluginLoader::instance().pending();
}

void PluginHostImpl::setPluginAutoloadScope(bool enabled) {
    detail::PluginLoader::instance().setAutoloadScope(enabled);
}

std::string PluginHostImpl::takeFrozenPluginNotice() {
    return detail::PluginLoader::instance().takeFrozenNotice();
}

void PluginHostImpl::setAudioWorkgroup(void* workgroup) {
    for (const auto& backend : backendRegistry().orderedBackends()) backend->updateAudioWorkgroup(workgroup);
}

void PluginHostImpl::pumpMessageThreadIfNeeded() {
    (void)pumpMessages();
}

bool PluginHostImpl::openTestWindow() {
    return detail::openEditorTestWindow();
}

int32_t PluginHostImpl::pumpMessages() {
    return detail::pumpEditorMessages();
}

} // namespace nota::plugins
