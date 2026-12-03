// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// DynamicModule — RAII OS shared-library / bundle loader shared across plugin backends.

#pragma once

#include "nota/core/Export.h"

#include <string>

namespace nota::core {

/// RAII wrapper around an OS dynamic library (.dll, .so, .dylib) or macOS plug-in bundle (.vst, .vst3).
class NOTA_CORE_API DynamicModule final {
  public:
    DynamicModule() noexcept = default;
    ~DynamicModule();

    DynamicModule(const DynamicModule&) = delete;
    DynamicModule& operator=(const DynamicModule&) = delete;
    DynamicModule(DynamicModule&& other) noexcept;
    DynamicModule& operator=(DynamicModule&& other) noexcept;

    /// Opens the binary or bundle at utf8Path. On macOS, directory bundles are opened cleanly
    /// via CoreFoundation/dlopen without colliding refcounts across multiple tracks.
    bool open(const std::string& utf8Path, bool isBundleDir, std::string& outError);

    /// Closes this handle (decrements OS dynamic-library refcount when applicable).
    void close() noexcept;

    [[nodiscard]] bool isLoaded() const noexcept { return handle_ != nullptr || bundleHandle_ != nullptr; }
    [[nodiscard]] void* symbol(const char* name) const noexcept;
    [[nodiscard]] const std::string& path() const noexcept { return path_; }

    /// Verifies and pre-maps a plug-in binary or bundle off the audio thread before instantiation.
    static bool preload(const std::string& utf8Path, bool isBundleDir, std::string& outError);

  private:
    void* handle_ = nullptr;
    void* bundleHandle_ = nullptr;
    std::string path_;
};

} // namespace nota::core
