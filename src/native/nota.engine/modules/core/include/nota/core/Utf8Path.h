// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Utf8Path — explicit UTF-8 <-> std::filesystem::path conversions (avoids ANSI code-page loss on Windows).

#pragma once

#include <filesystem>
#include <string>
#include <string_view>
#include <system_error>

namespace nota::core {

/// Decodes a UTF-8 string into std::filesystem::path without ANSI code-page conversion on Windows.
[[nodiscard]] inline std::filesystem::path utf8ToPath(std::string_view utf8) {
    std::u8string u8;
    u8.reserve(utf8.size());
    for (const char ch : utf8) u8.push_back(static_cast<char8_t>(static_cast<unsigned char>(ch)));
    return std::filesystem::path(u8);
}

/// Encodes a std::filesystem::path into UTF-8 across all platforms.
[[nodiscard]] inline std::string pathToUtf8(const std::filesystem::path& p) {
    const std::u8string u8 = p.u8string();
    std::string out;
    out.reserve(u8.size());
    for (const char8_t ch : u8) out.push_back(static_cast<char>(ch));
    return out;
}

/// Returns true if utf8Path resolves to an existing directory (using explicit UTF-8 decoding).
[[nodiscard]] inline bool isDirectoryUtf8(std::string_view utf8Path) {
    if (utf8Path.empty()) return false;
    std::error_code ec;
    return std::filesystem::is_directory(utf8ToPath(utf8Path), ec);
}

} // namespace nota::core
