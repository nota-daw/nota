// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "discovery/FileFormatDiscovery.h"

#include "nota/core/Utf8Path.h"
#include "nota/plugins/IPluginFormatBackend.h"
#include "nota/plugins/PluginDescriptor.h"

#include <algorithm>
#include <cctype>
#include <chrono>
#include <cstdint>
#include <cstdlib>
#include <filesystem>
#include <memory>
#include <optional>
#include <set>
#include <sstream>
#include <string>
#include <string_view>
#include <system_error>
#include <vector>

namespace nota::plugins::detail {
namespace {

namespace fs = std::filesystem;

class FileFormatDiscovery final : public IPluginFormatBackend {
  public:
    explicit FileFormatDiscovery(FileFormatSpec spec) : spec_(spec) {}

    PluginFormatDescriptor descriptor() const override { return spec_.descriptor(); }
    bool isFileBased() const override { return true; }
    bool hasDefaultScanPathBackfill() const override { return true; }

    DiscoveryPaths defaultSearchPaths() const override { return spec_.defaultPaths(); }

    DiscoveryPaths discoverCandidates(const DiscoveryPaths& searchPaths, const std::string& onlyDir) const override {
        const DiscoveryPaths& roots = onlyDir.empty() ? searchPaths : DiscoveryPaths{onlyDir};
        DiscoveryPaths out;
        std::set<std::string> seen;

        for (const auto& root : roots) {
            if (root.empty()) continue;
            std::error_code ec;
            const fs::path rootPath = core::utf8ToPath(root);
            if (!fs::exists(rootPath, ec)) continue;

            const bool rootIsDir = fs::is_directory(rootPath, ec);
            if (spec_.allowRootCandidate && spec_.matchesEntry(rootPath, rootIsDir, !rootIsDir)) {
                recordCandidate(out, seen, rootPath);
                continue;
            }
            if (!rootIsDir) continue;

            fs::recursive_directory_iterator it(rootPath, fs::directory_options::skip_permission_denied, ec);
            for (const fs::recursive_directory_iterator end; it != end; it.increment(ec)) {
                if (ec) {
                    ec.clear();
                    continue;
                }
                const auto& entryPath = it->path();
                std::error_code status;
                const bool isDir = it->is_directory(status);
                const bool isFile = !isDir && it->is_regular_file(status);
                if (!spec_.matchesEntry(entryPath, isDir, isFile)) continue;
                if (isDir) it.disable_recursion_pending();
                recordCandidate(out, seen, entryPath);
            }
        }
        return out;
    }

    bool candidateExists(const std::string& candidateId) const override {
        if (candidateId.empty()) return false;
        return spec_.exists(core::utf8ToPath(candidateId));
    }

    int64_t candidateTimestampMs(const std::string& candidateId) const override {
        if (candidateId.empty()) return 0;
        const fs::path p = core::utf8ToPath(candidateId);
        std::error_code ec;

        if (spec_.timestampMode == DiscoveryTimestampMode::RecursiveBundle) {
            // File clocks may count from a later epoch, so current files can have negative stamps.
            std::optional<int64_t> newest;
            fs::recursive_directory_iterator it(p, fs::directory_options::skip_permission_denied, ec);
            for (const fs::recursive_directory_iterator end; !ec && it != end; it.increment(ec)) {
                std::error_code status;
                const auto stamp = it->last_write_time(status);
                if (status) continue;
                const int64_t ms =
                    std::chrono::duration_cast<std::chrono::milliseconds>(stamp.time_since_epoch()).count();
                newest = newest ? std::max(*newest, ms) : ms;
            }
            return newest.value_or(0);
        }

        if (spec_.timestampMode == DiscoveryTimestampMode::PathOnly && (!p.is_absolute() || !fs::exists(p, ec))) {
            return 0;
        }
        auto stamp = fs::last_write_time(p, ec);
        if (ec) return 0;
#ifdef __APPLE__
        if (spec_.timestampMode == DiscoveryTimestampMode::FileOrMacBundle && fs::is_directory(p, ec)) {
            for (fs::directory_iterator it(p / "Contents/MacOS", ec), end; !ec && it != end; it.increment(ec)) {
                const auto t = it->last_write_time(ec);
                if (!ec) stamp = std::max(stamp, t);
            }
        }
#endif
        return static_cast<int64_t>(
            std::chrono::duration_cast<std::chrono::milliseconds>(stamp.time_since_epoch()).count());
    }

    std::string candidateDisplayName(const std::string& candidateId) const override {
        if (candidateId.empty()) return {};
        return core::pathToUtf8(core::utf8ToPath(candidateId).stem());
    }

  private:
    void recordCandidate(DiscoveryPaths& out, std::set<std::string>& seen, const fs::path& path) const {
        if (spec_.normalizeDiscovered) {
            appendNormalized(out, path, spec_.trimTrailingSlash);
            return;
        }
        const std::string utf8 = core::pathToUtf8(path);
        if (seen.insert(utf8).second) out.push_back(utf8);
    }

    FileFormatSpec spec_;
};

} // namespace

std::string lowerAscii(std::string_view text) {
    std::string out;
    out.reserve(text.size());
    for (const char ch : text) out.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(ch))));
    return out;
}

void appendUnique(DiscoveryPaths& paths, const std::string& value) {
    if (value.empty()) return;
    if (std::find(paths.begin(), paths.end(), value) == paths.end()) paths.push_back(value);
}

void appendNormalized(DiscoveryPaths& paths, const fs::path& path, bool trimTrailingSlash) {
    if (path.empty()) return;
    std::error_code ec;
    const auto abs = fs::absolute(path, ec);
    if (ec) return;
    auto text = core::pathToUtf8(abs.lexically_normal());
    if (trimTrailingSlash) {
        while (text.size() > 1 && text.back() == '/') text.pop_back();
    }
    appendUnique(paths, text);
}

void appendEnvPaths(
    DiscoveryPaths& out, const char* unixVar, const wchar_t* winVar, bool normalize, bool trimTrailingSlash) {
#if defined(_WIN32)
    (void)unixVar;
    std::string envStr;
    if (const wchar_t* w = ::_wgetenv(winVar); w != nullptr && *w != L'\0') { envStr = core::pathToUtf8(fs::path(w)); }
    constexpr char kDelim = ';';
#else
    (void)winVar;
    const char* raw = std::getenv(unixVar);
    const std::string envStr = (raw != nullptr) ? std::string(raw) : std::string{};
    constexpr char kDelim = ':';
#endif
    if (envStr.empty()) return;
    std::istringstream ss(envStr);
    for (std::string token; std::getline(ss, token, kDelim);) {
        if (token.empty()) continue;
        if (normalize) appendNormalized(out, core::utf8ToPath(token), trimTrailingSlash);
        else
            appendUnique(out, token);
    }
}

bool pathExists(const fs::path& path) {
    std::error_code ec;
    return fs::exists(path, ec);
}

std::shared_ptr<IPluginFormatBackend> makeFileFormatDiscovery(FileFormatSpec spec) {
    return std::make_shared<FileFormatDiscovery>(spec);
}

void registerFileFormatBackends(PluginFormatRegistry& registry) {
    registerClapFormatBackend(registry);
    registerLv2FormatBackend(registry);
    registerVst2FormatBackend(registry);
}

} // namespace nota::plugins::detail
