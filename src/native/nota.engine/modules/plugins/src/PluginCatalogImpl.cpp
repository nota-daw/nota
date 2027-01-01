// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/plugins/IPluginFormatBackend.h"
#include "nota/plugins/IPluginCatalog.h"
#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/PluginCatalogImpl.h"

#include "nota/core/ConfigFile.h"
#include "nota/core/Utf8Path.h"
#include "nota/plugins/PluginFormatRegistry.h"
#include "SimpleXml.h"

#include <algorithm>
#include <cctype>
#include <charconv>
#include <chrono>
#include <cstdint>
#include <cstdlib>
#include <filesystem>
#include <mutex>
#include <shared_mutex>
#include <sstream>
#include <string>
#include <string_view>
#include <system_error>
#include <utility>
#include <vector>

namespace nota::plugins {
IPluginCatalog::~IPluginCatalog() = default;
namespace {
std::string supportDirPath() {
    if (const std::string over = core::cfgfile::dataDirOverride(); !over.empty()) {
        std::error_code ec;
        std::filesystem::create_directories(core::utf8ToPath(over), ec);
        return over;
    }
#if defined(_WIN32)
    if (const wchar_t* w = ::_wgetenv(L"NOTA_DATA_DIR"); w != nullptr && *w != L'\0') {
        const std::filesystem::path p(w);
        std::error_code ec;
        std::filesystem::create_directories(p, ec);
        return core::pathToUtf8(p);
    }
#else
    if (const char* env = std::getenv("NOTA_DATA_DIR"); env != nullptr && *env != '\0') {
        std::error_code ec;
        std::filesystem::create_directories(core::utf8ToPath(env), ec);
        return std::string(env);
    }
#endif
#if defined(__APPLE__)
    if (const char* home = std::getenv("HOME"); home != nullptr && *home != '\0') {
        const auto dir = std::filesystem::path(home) / "Library" / "Application Support" / "Nota";
        std::error_code ec;
        std::filesystem::create_directories(dir, ec);
        return core::pathToUtf8(dir);
    }
#endif
    return core::cfgfile::dataDir();
}

bool isAbsolutePluginPath(const std::string& path) {
    if (path.empty()) return false;
    return core::utf8ToPath(path).is_absolute();
}

int64_t filesystemStampMs(const std::string& path) {
    if (!isAbsolutePluginPath(path)) return 0;
    std::error_code ec;
    const std::filesystem::path p = core::utf8ToPath(path);
    if (!std::filesystem::exists(p, ec)) return 0;
    const auto ftime = std::filesystem::last_write_time(p, ec);
    if (ec) return 0;
    const auto ms = std::chrono::duration_cast<std::chrono::milliseconds>(ftime.time_since_epoch());
    return static_cast<int64_t>(ms.count());
}

std::filesystem::path childIfDirNonEmpty(const std::string& dir, const char* name) {
    if (dir.empty()) return {};
    return core::utf8ToPath(dir) / name;
}

std::string lowerAscii(std::string_view s) {
    std::string out;
    out.reserve(s.size());
    for (char ch : s) out.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(ch))));
    return out;
}

std::string scanPathsFileName(std::string_view formatId) {
    // Preserve scanpaths.txt for VST3 (specs/099 upgrade compatibility); scope all others per format.
    if (formatId.empty() || formatId == "VST3") return "scanpaths.txt";
    return "scanpaths-" + lowerAscii(formatId) + ".txt";
}

std::string removedScanPathsFileName(std::string_view formatId) {
    if (formatId.empty() || formatId == "VST3") return "scanpaths-removed.txt";
    return "scanpaths-" + lowerAscii(formatId) + "-removed.txt";
}

bool pathIsInsideDir(std::string_view filePath, std::string_view dir) {
    if (dir.empty() || filePath.size() < dir.size()) return false;
    if (filePath.compare(0, dir.size(), dir) != 0) return false;
    if (filePath.size() == dir.size()) return true;
    const char sep = filePath[dir.size()];
    return dir.back() == '/' || dir.back() == '\\' || sep == '/' || sep == '\\';
}

// Formats whose products carry their own persistent ID, several of which can share one bundle.
bool identifiedByProduct(std::string_view format) noexcept {
    return format == "CLAP" || format == "LV2";
}

bool descriptorsMatchDuplicate(const plugins::PluginDescriptor& a, const plugins::PluginDescriptor& b) noexcept {
    if (identifiedByProduct(a.formatName) || identifiedByProduct(b.formatName))
        return a.formatName == b.formatName && a.identifier == b.identifier;
    return a.fileOrIdentifier == b.fileOrIdentifier && a.deprecatedUid == b.deprecatedUid && a.uniqueId == b.uniqueId;
}

std::vector<std::string> splitLines(const std::string& text, bool skipEmpty) {
    std::vector<std::string> lines;
    std::istringstream ss(text);
    std::string line;
    while (std::getline(ss, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (skipEmpty && line.empty()) continue;
        lines.push_back(std::move(line));
    }
    return lines;
}

std::string joinLines(const std::vector<std::string>& lines) {
    std::string out;
    for (size_t i = 0; i < lines.size(); ++i) {
        if (i > 0) out.push_back('\n');
        out += lines[i];
    }
    return out;
}

void writeLinesFile(const std::filesystem::path& filePath, const std::vector<std::string>& lines) {
    if (filePath.empty()) return;
    std::error_code ec;
    if (filePath.has_parent_path()) { std::filesystem::create_directories(filePath.parent_path(), ec); }
    (void)core::cfgfile::writeFileAtomic(core::pathToUtf8(filePath), joinLines(lines));
}

bool containsString(const std::vector<std::string>& vec, const std::string& val) {
    return std::find(vec.begin(), vec.end(), val) != vec.end();
}

} // namespace

PluginCatalogImpl::PluginCatalogImpl(
    const PluginFormatRegistry* registry, std::string supportDirOverride, bool autoLoadOnRead)
    : registry_(registry != nullptr ? registry : &PluginFormatRegistry::instance()),
      supportDirOverride_(std::move(supportDirOverride)), autoLoadOnRead_(autoLoadOnRead) {}

PluginCatalogImpl::PluginCatalogImpl(
    std::shared_ptr<const PluginFormatRegistry> registry, std::string supportDirOverride, bool autoLoadOnRead)
    : registryOwner_(std::move(registry)),
      registry_(registryOwner_ ? registryOwner_.get() : &PluginFormatRegistry::instance()),
      supportDirOverride_(std::move(supportDirOverride)), autoLoadOnRead_(autoLoadOnRead) {}

PluginCatalogImpl::~PluginCatalogImpl() = default;

bool PluginCatalogImpl::isSupportedFileBasedFormat(const std::string& formatId) const {
    if (formatId.empty()) return false;
    const auto backend = registry_->find(formatId);
    return backend && backend->isFileBased();
}

std::string PluginCatalogImpl::effectiveSupportDir() const {
    if (!supportDirOverride_.empty()) {
        std::error_code ec;
        std::filesystem::create_directories(core::utf8ToPath(supportDirOverride_), ec);
        return supportDirOverride_;
    }
    return supportDirPath();
}

std::string PluginCatalogImpl::scanLogPath() const {
    const std::string dir = effectiveSupportDir();
    if (dir.empty()) return {};
    return core::pathToUtf8(core::utf8ToPath(dir) / "logs" / "plugin-scan.log");
}

void PluginCatalogImpl::ensureCatalogLoadedIfAuto() const {
    if (!autoLoadOnRead_) return;
    {
        std::shared_lock<std::shared_mutex> readLock(mutex_);
        if (catalogLoaded_) return;
    }
    const_cast<PluginCatalogImpl*>(this)->loadOnce();
}

void PluginCatalogImpl::ensureScanPathsLoadedIfAuto() const {
    if (!autoLoadOnRead_) return;
    {
        std::shared_lock<std::shared_mutex> readLock(mutex_);
        if (scanPathsLoaded_) return;
    }
    const_cast<PluginCatalogImpl*>(this)->loadScanPathsOnce();
}

void PluginCatalogImpl::ensureFailedLoadedIfAuto() const {
    if (!autoLoadOnRead_) return;
    {
        std::shared_lock<std::shared_mutex> readLock(mutex_);
        if (failedLoaded_) return;
    }
    const_cast<PluginCatalogImpl*>(this)->loadFailedOnce();
}

int32_t PluginCatalogImpl::count() const {
    ensureCatalogLoadedIfAuto();
    std::shared_lock<std::shared_mutex> lock(mutex_);
    return static_cast<int32_t>(entries_.size());
}

int32_t PluginCatalogImpl::indexOfIdLocked(const char* identifier) const {
    if (identifier == nullptr) return -1;
    const std::string_view want(identifier);
    const size_t n = entries_.size();
    for (size_t i = 0; i < n; ++i) {
        if (entries_[i].identifier == want) return static_cast<int32_t>(i);
    }

    if (want.starts_with("CLAP:") || want.starts_with("LV2:")) return -1;
    const size_t uidDash = want.rfind('-');
    if (uidDash == std::string_view::npos || uidDash == 0) return -1;
    const size_t hashDash = want.substr(0, uidDash).rfind('-');
    if (hashDash == std::string_view::npos || hashDash == 0) return -1;

    const std::string_view prefix = want.substr(0, hashDash);
    const std::string_view uid = want.substr(uidDash + 1);
    for (size_t i = 0; i < n; ++i) {
        const auto& e = entries_[i];
        if (e.formatName.size() + 1 + e.name.size() == prefix.size() && prefix.starts_with(e.formatName) &&
            prefix[e.formatName.size()] == '-' && prefix.ends_with(e.name)) {
            if (detail::toHexString32(e.uniqueId) == uid || detail::toHexString32(e.deprecatedUid) == uid) {
                return static_cast<int32_t>(i);
            }
        }
    }
    return -1;
}

int32_t PluginCatalogImpl::indexOfId(const char* identifier) const {
    ensureCatalogLoadedIfAuto();
    std::shared_lock<std::shared_mutex> lock(mutex_);
    return indexOfIdLocked(identifier);
}

std::string PluginCatalogImpl::idAt(int32_t index) const {
    ensureCatalogLoadedIfAuto();
    std::shared_lock<std::shared_mutex> lock(mutex_);
    if (index < 0 || index >= static_cast<int32_t>(entries_.size())) return {};
    return entries_[static_cast<size_t>(index)].identifier;
}

std::string PluginCatalogImpl::descLine(int32_t index) const {
    ensureCatalogLoadedIfAuto();
    std::shared_lock<std::shared_mutex> lock(mutex_);
    if (index < 0 || index >= static_cast<int32_t>(entries_.size())) return {};
    const auto& d = entries_[static_cast<size_t>(index)];
    std::string category = d.category;
    std::replace(category.begin(), category.end(), '|', '/');
    return d.name + " | " + d.formatName + " | " + (d.isInstrument ? "inst" : "fx") + " | " +
           (d.manufacturerName.empty() ? std::string("?") : d.manufacturerName) + " | " + category;
}

bool PluginCatalogImpl::descriptorAt(int32_t index, plugins::PluginDescriptor& out) const {
    ensureCatalogLoadedIfAuto();
    std::shared_lock<std::shared_mutex> lock(mutex_);
    if (index < 0 || index >= static_cast<int32_t>(entries_.size())) return false;
    out = entries_[static_cast<size_t>(index)];
    return true;
}

bool PluginCatalogImpl::descriptorOfId(const char* identifier, plugins::PluginDescriptor& out) const {
    ensureCatalogLoadedIfAuto();
    std::shared_lock<std::shared_mutex> lock(mutex_);
    const int32_t idx = indexOfIdLocked(identifier);
    if (idx < 0) return false;
    out = entries_[static_cast<size_t>(idx)];
    return true;
}

std::vector<plugins::PluginFormatDescriptor> PluginCatalogImpl::supportedFormats() const {
    return registry_->listFormats();
}

std::vector<std::string> PluginCatalogImpl::scanPathsFor(const std::string& formatId) const {
    if (!isSupportedFileBasedFormat(formatId)) return {};
    ensureScanPathsLoadedIfAuto();
    std::shared_lock<std::shared_mutex> lock(mutex_);
    if (const auto it = scanStates_.find(formatId); it != scanStates_.end()) return it->second.scanPaths;
    return {};
}

bool PluginCatalogImpl::addScanPathFor(const std::string& formatId, const std::string& dir) {
    if (dir.empty() || !isSupportedFileBasedFormat(formatId)) return false;
    ensureScanPathsLoadedIfAuto();
    bool unblocked = false;
    bool appended = false;
    {
        std::unique_lock<std::shared_mutex> lock(mutex_);
        auto& st = scanStates_[formatId];
        const auto remIt = std::find(st.removedScanPaths.begin(), st.removedScanPaths.end(), dir);
        if (remIt != st.removedScanPaths.end()) {
            st.removedScanPaths.erase(remIt);
            unblocked = true;
        }
        if (!containsString(st.scanPaths, dir)) {
            st.scanPaths.push_back(dir);
            appended = true;
        }
    }
    if (unblocked) saveRemovedFor(formatId);
    if (appended) saveScanPathsFor(formatId);
    return true;
}

bool PluginCatalogImpl::removeScanPathFor(const std::string& formatId, int32_t index) {
    if (!isSupportedFileBasedFormat(formatId)) return false;
    ensureScanPathsLoadedIfAuto();
    std::string gone;
    {
        std::unique_lock<std::shared_mutex> lock(mutex_);
        auto it = scanStates_.find(formatId);
        if (it == scanStates_.end()) return false;
        auto& paths = it->second.scanPaths;
        if (index < 0 || index >= static_cast<int32_t>(paths.size())) return false;
        gone = paths[static_cast<size_t>(index)];
        paths.erase(paths.begin() + index);
    }
    saveScanPathsFor(formatId);
    if (!gone.empty()) {
        bool fresh = false;
        {
            std::unique_lock<std::shared_mutex> lock(mutex_);
            auto& rem = scanStates_[formatId].removedScanPaths;
            if (!containsString(rem, gone)) {
                rem.push_back(gone);
                fresh = true;
            }
        }
        if (fresh) saveRemovedFor(formatId);
    }
    return true;
}

int32_t PluginCatalogImpl::scanPathCountFor(const std::string& formatId) const {
    if (!isSupportedFileBasedFormat(formatId)) return 0;
    ensureScanPathsLoadedIfAuto();
    std::shared_lock<std::shared_mutex> lock(mutex_);
    if (const auto it = scanStates_.find(formatId); it != scanStates_.end()) {
        return static_cast<int32_t>(it->second.scanPaths.size());
    }
    return 0;
}

std::string PluginCatalogImpl::scanPathAtFor(const std::string& formatId, int32_t index) const {
    if (!isSupportedFileBasedFormat(formatId)) return {};
    ensureScanPathsLoadedIfAuto();
    std::shared_lock<std::shared_mutex> lock(mutex_);
    const auto it = scanStates_.find(formatId);
    if (it == scanStates_.end()) return {};
    const auto& paths = it->second.scanPaths;
    if (index < 0 || index >= static_cast<int32_t>(paths.size())) return {};
    return paths[static_cast<size_t>(index)];
}

bool PluginCatalogImpl::isScanPathRemovedFor(const std::string& formatId, const std::string& dir) const {
    if (dir.empty() || !isSupportedFileBasedFormat(formatId)) return false;
    ensureScanPathsLoadedIfAuto();
    std::shared_lock<std::shared_mutex> lock(mutex_);
    if (const auto it = scanStates_.find(formatId); it != scanStates_.end()) {
        return containsString(it->second.removedScanPaths, dir);
    }
    return false;
}

std::vector<std::string> PluginCatalogImpl::defaultScanPathsFor(const char* format) const {
    if (format == nullptr || *format == '\0') return {};
    const auto backend = registry_->find(format);
    if (!backend) return {};
    std::vector<std::string> out;
    for (const auto& path : backend->defaultSearchPaths()) {
        if (!path.empty() && !containsString(out, path)) out.push_back(path);
    }
    return out;
}

int32_t PluginCatalogImpl::restoreDefaultScanPaths(const char* format) {
    if (format == nullptr || *format == '\0') return 0;
    const std::string formatId(format);
    if (!isSupportedFileBasedFormat(formatId)) return 0;
    ensureScanPathsLoadedIfAuto();
    const auto defaults = defaultScanPathsFor(format);
    if (defaults.empty()) return 0;

    int32_t added = 0;
    bool unblocked = false;
    {
        std::unique_lock<std::shared_mutex> lock(mutex_);
        auto& st = scanStates_[formatId];
        for (const auto& p : defaults) {
            const auto remIt = std::find(st.removedScanPaths.begin(), st.removedScanPaths.end(), p);
            if (remIt != st.removedScanPaths.end()) {
                st.removedScanPaths.erase(remIt);
                unblocked = true;
            }
            if (!containsString(st.scanPaths, p)) {
                st.scanPaths.push_back(p);
                ++added;
            }
        }
    }
    if (unblocked) saveRemovedFor(formatId);
    if (added > 0) saveScanPathsFor(formatId);
    return added;
}

void PluginCatalogImpl::addDescriptor(const plugins::PluginDescriptor& desc) {
    plugins::PluginDescriptor normalized = desc;
    if (normalized.format == plugins::PluginFormatKind::Unknown) {
        normalized.format = detail::inferFormatKind(normalized.formatName);
    }
    if (normalized.identifier.empty()) { normalized.identifier = detail::computePluginIdentifier(normalized); }
    if (normalized.serializedXml.empty()) {
        normalized.serializedXml = detail::pluginDescriptorToXmlNode(normalized).toString(0);
    }

    std::unique_lock<std::shared_mutex> lock(mutex_);
    for (auto& existing : entries_) {
        if (descriptorsMatchDuplicate(existing, normalized) || existing.identifier == normalized.identifier) {
            existing = std::move(normalized);
            return;
        }
    }
    entries_.push_back(std::move(normalized));
}

// A shared binary can lose products on an update. Reconcile updated CLAP and LV2 bundles
// together under one lock so worker completion order cannot hide a surviving copy.
void PluginCatalogImpl::replaceProducts(
    const std::string& path, const std::vector<plugins::PluginDescriptor>& products, int64_t stamp) {
    reconcileClapProducts({ClapBundleUpdate{path, products, stamp}});
}

void PluginCatalogImpl::reconcileClapProducts(const std::vector<ClapBundleUpdate>& updates) {
    if (updates.empty()) return;
    std::unique_lock lock(mutex_);
    auto rank = [&](const std::string& format, const std::string& file) {
        const auto& roots = scanStates_[format].scanPaths;
        return std::find_if(roots.begin(), roots.end(), [&](const auto& dir) { return pathIsInsideDir(file, dir); }) -
               roots.begin();
    };
    for (const auto& update : updates) {
        std::erase_if(entries_, [&](const auto& entry) {
            return identifiedByProduct(entry.formatName) && entry.fileOrIdentifier == update.path;
        });
    }
    for (const auto& update : updates) {
        for (auto product : update.products) {
            if (!identifiedByProduct(product.formatName) || product.fileOrIdentifier != update.path) continue;
            const auto priority = rank(product.formatName, update.path);
            product.scanStampMs = update.stamp;
            product.serializedXml.clear();
            auto it = std::find_if(
                entries_.begin(), entries_.end(), [&](const auto& d) { return descriptorsMatchDuplicate(d, product); });
            if (it == entries_.end()) entries_.push_back(std::move(product));
            else {
                const auto prior = rank(it->formatName, it->fileOrIdentifier);
                if (priority < prior || (priority == prior && update.path <= it->fileOrIdentifier))
                    *it = std::move(product);
            }
        }
    }
}

void PluginCatalogImpl::removeMissingByBackends() {
    std::unique_lock<std::shared_mutex> lock(mutex_);
    for (auto it = entries_.begin(); it != entries_.end();) {
        const auto backend = registry_->find(it->formatName);
        if (backend && !backend->candidateExists(it->fileOrIdentifier)) {
            it = entries_.erase(it);
            continue;
        }
        bool inRemovedFolder = false;
        if (backend && backend->isFileBased()) {
            if (const auto stIt = scanStates_.find(it->formatName); stIt != scanStates_.end()) {
                const auto& rem = stIt->second.removedScanPaths;
                const auto& active = stIt->second.scanPaths;
                const bool matchesRemoved = std::any_of(rem.begin(), rem.end(),
                    [&](const std::string& d) { return pathIsInsideDir(it->fileOrIdentifier, d); });
                const bool matchesActive = std::any_of(active.begin(), active.end(),
                    [&](const std::string& d) { return pathIsInsideDir(it->fileOrIdentifier, d); });
                inRemovedFolder = matchesRemoved && !matchesActive;
            }
        }
        if (inRemovedFolder) {
            it = entries_.erase(it);
        } else {
            ++it;
        }
    }

    for (auto it = failed_.begin(); it != failed_.end();) {
        std::error_code ec;
        if (isAbsolutePluginPath(it->first) && !std::filesystem::exists(it->first, ec)) {
            it = failed_.erase(it);
        } else {
            ++it;
        }
    }
}

std::vector<std::string> PluginCatalogImpl::unknownCandidates(
    const std::string& formatId, const std::vector<std::string>& discovered) const {
    const auto backend = registry_->find(formatId);
    std::shared_lock<std::shared_mutex> lock(mutex_);
    std::vector<std::string> out;
    for (const auto& candidate : discovered) {
        bool known = false;
        for (const auto& entry : entries_) {
            if (entry.formatName == formatId && entry.fileOrIdentifier == candidate) {
                known = !identifiedByProduct(formatId) || !backend ||
                        (entry.scanStampMs != 0 && entry.scanStampMs == backend->candidateTimestampMs(candidate));
                break;
            }
        }
        if (known) continue;

        if (const auto f = failed_.find(candidate); f != failed_.end()) {
            const int64_t stamp = backend ? backend->candidateTimestampMs(candidate) : filesystemStampMs(candidate);
            if (f->second == stamp) continue;
        }
        out.push_back(candidate);
    }
    return out;
}

void PluginCatalogImpl::markFailed(const std::string& formatId, const std::string& candidateId) {
    const auto backend = registry_->find(formatId);
    const int64_t stamp = backend ? backend->candidateTimestampMs(candidateId) : filesystemStampMs(candidateId);
    std::unique_lock<std::shared_mutex> lock(mutex_);
    failed_[candidateId] = stamp;
}

void PluginCatalogImpl::forgetFailed(const std::string& candidateId) {
    std::unique_lock<std::shared_mutex> lock(mutex_);
    failed_.erase(candidateId);
}

void PluginCatalogImpl::clearFailed() {
    std::unique_lock<std::shared_mutex> lock(mutex_);
    failed_.clear();
}

int32_t PluginCatalogImpl::failedCount() const {
    ensureFailedLoadedIfAuto();
    std::shared_lock<std::shared_mutex> lock(mutex_);
    return static_cast<int32_t>(failed_.size());
}

void PluginCatalogImpl::loadOnce() {
    const std::string dir = effectiveSupportDir();
    std::unique_lock<std::shared_mutex> lock(mutex_);
    if (catalogLoaded_) return;
    catalogLoaded_ = true;

    const auto file = childIfDirNonEmpty(dir, "plugins.xml");
    if (file.empty()) return;
    const std::string content = core::cfgfile::readFile(core::pathToUtf8(file));
    if (content.empty()) return;

    detail::XmlNode root;
    if (!detail::parseXmlDocument(content, root)) return;

    entries_.clear();
    for (const auto& child : root.children) {
        plugins::PluginDescriptor desc;
        if (detail::pluginDescriptorFromXmlNode(child, desc)) {
            bool duplicate = false;
            for (auto& existing : entries_) {
                if (descriptorsMatchDuplicate(existing, desc)) {
                    existing = desc;
                    duplicate = true;
                    break;
                }
            }
            if (!duplicate) entries_.push_back(std::move(desc));
        }
    }
}

void PluginCatalogImpl::save() const {
    const std::string dir = effectiveSupportDir();
    const auto file = childIfDirNonEmpty(dir, "plugins.xml");
    if (file.empty()) return;

    detail::XmlNode root;
    root.tag = "KNOWNPLUGINS";
    {
        std::shared_lock<std::shared_mutex> lock(mutex_);
        root.children.reserve(entries_.size());
        for (const auto& entry : entries_) { root.children.push_back(detail::pluginDescriptorToXmlNode(entry)); }
    }

    std::string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n\n";
    xml += root.toString(0);
    xml.push_back('\n');
    (void)core::cfgfile::writeFileAtomic(core::pathToUtf8(file), xml);
}

void PluginCatalogImpl::loadFailedOnce() {
    const std::string dir = effectiveSupportDir();
    std::unique_lock<std::shared_mutex> lock(mutex_);
    if (failedLoaded_) return;
    failedLoaded_ = true;

    const auto file = childIfDirNonEmpty(dir, "scan-failed.txt");
    if (file.empty()) return;
    const std::string content = core::cfgfile::readFile(core::pathToUtf8(file));
    if (content.empty()) return;

    for (const auto& line : splitLines(content, false)) {
        const size_t tab = line.find('\t');
        if (tab == std::string::npos || tab == 0) continue;
        int64_t stamp = 0;
        const auto res = std::from_chars(line.data(), line.data() + tab, stamp, 10);
        if (res.ec != std::errc{}) continue;
        failed_[line.substr(tab + 1)] = stamp;
    }
}

void PluginCatalogImpl::saveFailed() const {
    const std::string dir = effectiveSupportDir();
    const auto file = childIfDirNonEmpty(dir, "scan-failed.txt");
    if (file.empty()) return;

    std::vector<std::string> lines;
    {
        std::shared_lock<std::shared_mutex> lock(mutex_);
        lines.reserve(failed_.size());
        for (const auto& [id, stamp] : failed_) { lines.push_back(std::to_string(stamp) + "\t" + id); }
    }
    writeLinesFile(file, lines);
}

void PluginCatalogImpl::loadFormatScanStateLocked(
    const std::string& dir, const IPluginFormatBackend& backend, bool& outChanged) {
    const std::string formatId = backend.descriptor().id;
    auto& st = scanStates_[formatId];
    if (st.loaded) return;
    st.loaded = true;

    if (!dir.empty()) {
        const std::string pathsName = scanPathsFileName(formatId);
        const auto pathsFile = childIfDirNonEmpty(dir, pathsName.c_str());
        if (const std::string content = core::cfgfile::readFile(core::pathToUtf8(pathsFile)); !content.empty()) {
            for (auto& line : splitLines(content, true)) {
                if (!containsString(st.scanPaths, line)) st.scanPaths.push_back(std::move(line));
            }
        }
        const std::string removedName = removedScanPathsFileName(formatId);
        const auto removedFile = childIfDirNonEmpty(dir, removedName.c_str());
        if (const std::string content = core::cfgfile::readFile(core::pathToUtf8(removedFile)); !content.empty()) {
            for (auto& line : splitLines(content, true)) {
                if (!containsString(st.removedScanPaths, line)) st.removedScanPaths.push_back(std::move(line));
            }
        }
    }

    if (!backend.hasDefaultScanPathBackfill()) return;
    for (const auto& path : backend.defaultSearchPaths()) {
        if (path.empty()) continue;
        if (containsString(st.removedScanPaths, path)) continue;
        if (!containsString(st.scanPaths, path)) {
            st.scanPaths.push_back(path);
            outChanged = true;
        }
    }
}

void PluginCatalogImpl::loadScanPathsOnce() {
    const std::string dir = effectiveSupportDir();
    std::vector<std::string> changedFormats;
    {
        std::unique_lock<std::shared_mutex> lock(mutex_);
        if (scanPathsLoaded_) return;
        scanPathsLoaded_ = true;

        for (const auto& backend : registry_->orderedBackends()) {
            if (!backend || !backend->isFileBased()) continue;
            bool changed = false;
            loadFormatScanStateLocked(dir, *backend, changed);
            if (changed) changedFormats.push_back(backend->descriptor().id);
        }
    }
    for (const auto& fmt : changedFormats) saveScanPathsFor(fmt);
}

void PluginCatalogImpl::saveScanPathsFor(const std::string& formatId) const {
    const std::string fileName = scanPathsFileName(formatId);
    const auto file = childIfDirNonEmpty(effectiveSupportDir(), fileName.c_str());
    if (file.empty()) return;
    std::vector<std::string> copy;
    {
        std::shared_lock<std::shared_mutex> lock(mutex_);
        if (const auto it = scanStates_.find(formatId); it != scanStates_.end()) copy = it->second.scanPaths;
    }
    writeLinesFile(file, copy);
}

void PluginCatalogImpl::saveRemovedFor(const std::string& formatId) const {
    const std::string fileName = removedScanPathsFileName(formatId);
    const auto file = childIfDirNonEmpty(effectiveSupportDir(), fileName.c_str());
    if (file.empty()) return;
    std::vector<std::string> copy;
    {
        std::shared_lock<std::shared_mutex> lock(mutex_);
        if (const auto it = scanStates_.find(formatId); it != scanStates_.end()) copy = it->second.removedScanPaths;
    }
    writeLinesFile(file, copy);
}

void PluginCatalogImpl::saveScanPaths() const {
    std::vector<std::string> formats;
    {
        std::shared_lock<std::shared_mutex> lock(mutex_);
        for (const auto& [fmt, _] : scanStates_) formats.push_back(fmt);
    }
    for (const auto& fmt : formats) saveScanPathsFor(fmt);
}

void PluginCatalogImpl::saveRemoved() const {
    std::vector<std::string> formats;
    {
        std::shared_lock<std::shared_mutex> lock(mutex_);
        for (const auto& [fmt, _] : scanStates_) formats.push_back(fmt);
    }
    for (const auto& fmt : formats) saveRemovedFor(fmt);
}

} // namespace nota::plugins
