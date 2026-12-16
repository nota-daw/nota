// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The process-wide bank cache and the loader. The cache mutex is taken only by acquireBank
// (message thread); loader threads never touch the cache, and the audio thread never sees it.

#include "instruments/soundfont/SoundFontBank.h"

#include "nota/core/Utf8Path.h"

#include <filesystem>
#include <map>
#include <mutex>
#include <system_error>
#include <thread>
#include <utility>

namespace nota::soundfont {

namespace {

std::mutex& cacheMx() {
    static std::mutex m;
    return m;
}
std::map<std::string, std::weak_ptr<SoundFontBank>>& cache() {
    static std::map<std::string, std::weak_ptr<SoundFontBank>> c;
    return c;
}

// One key per file however it was spelled (relative parts, case on Windows).
std::string keyOf(const std::string& path) {
    std::error_code ec;
    auto p = std::filesystem::weakly_canonical(core::utf8ToPath(path), ec);
    std::string k = ec ? path : core::pathToUtf8(p);
#ifdef _WIN32
    for (auto& c : k)
        if (c >= 'A' && c <= 'Z') c = static_cast<char>(c - 'A' + 'a');
#endif
    return k;
}

} // namespace

int32_t SoundFontBank::findPreset(int32_t bank, int32_t program, bool* found) const noexcept {
    if (found) *found = false;
    if (presets.empty()) return -1;
    if (bank >= 0 && program >= 0)
        for (size_t i = 0; i < presets.size(); ++i)
            if (presets[i].bank == bank && presets[i].program == program) {
                if (found) *found = true;
                return static_cast<int32_t>(i);
            }
    if (found && bank < 0 && program < 0) *found = true; // "the first preset" was asked for
    return 0;
}

void loadBank(SoundFontBank& b) {
    std::error_code ec;
    const auto fsPath = core::utf8ToPath(b.path);
    if (!std::filesystem::is_regular_file(fsPath, ec)) {
        b.reason.store(static_cast<int32_t>(Sf2Error::Missing), std::memory_order_relaxed);
        b.state.store(static_cast<int32_t>(BankState::Missing), std::memory_order_release);
        return;
    }
    const auto size = std::filesystem::file_size(fsPath, ec);
    b.fileBytes.store(ec ? 0 : static_cast<int64_t>(size), std::memory_order_relaxed);

    auto fail = [&b](Sf2Error e) {
        b.reason.store(static_cast<int32_t>(e), std::memory_order_relaxed);
        b.state.store(static_cast<int32_t>(e == Sf2Error::Missing ? BankState::Missing : BankState::Unplayable),
            std::memory_order_release);
    };
    auto read = readSf2(b.path, false, &b.bytesRead, &b.cancel);
    if (read.error != Sf2Error::None) return fail(read.error);
    auto presets = buildPresets(read.file);
    if (presets.empty()) return fail(Sf2Error::Inconsistent);

    b.smpl = std::move(read.file.smpl);
    b.sm24 = std::move(read.file.sm24);
    b.bankName = std::move(read.file.bankName);
    b.presets = std::move(presets);
    b.bytesRead.store(b.fileBytes.load(std::memory_order_relaxed), std::memory_order_relaxed);
    b.state.store(static_cast<int32_t>(BankState::Ready), std::memory_order_release);
}

std::shared_ptr<SoundFontBank> acquireBank(const std::string& path) {
    if (path.empty()) return nullptr;
    const std::string key = keyOf(path);
    std::shared_ptr<SoundFontBank> b;
    {
        std::lock_guard<std::mutex> lk(cacheMx());
        auto& c = cache();
        for (auto it = c.begin(); it != c.end();) // drop banks nobody holds any more
            it = it->second.expired() ? c.erase(it) : std::next(it);
        if (auto it = c.find(key); it != c.end()) {
            b = it->second.lock();
            const int32_t s = b ? b->state.load(std::memory_order_acquire) : 0;
            if (b && s != static_cast<int32_t>(BankState::Missing) && s != static_cast<int32_t>(BankState::Unplayable))
                return b;
        }
        b = std::make_shared<SoundFontBank>();
        b->path = path;
        c[key] = b;
    }
    // The thread holds the bank alive however long the read takes; a bank nobody wants any
    // more is still finished (reads are bounded by the file size).
    std::thread([b] { loadBank(*b); }).detach();
    return b;
}

} // namespace nota::soundfont
