// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "nota/core/DynamicModule.h"

#include "nota/core/Utf8Path.h"

#include <filesystem>
#include <string>
#include <system_error>
#include <utility>

#if defined(_WIN32)
#ifndef NOMINMAX
#define NOMINMAX
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>
#elif !defined(__APPLE__)
#include <dlfcn.h>
#include <sys/utsname.h>
#endif

namespace nota::core {

#if defined(__APPLE__)
namespace detail {
bool macOpenModule(
    const std::string& utf8Path, bool isBundleDir, void*& outHandle, void*& outBundleHandle, std::string& outError);
void macCloseModule(void* handle, void* bundleHandle) noexcept;
void* macModuleSymbol(void* handle, void* bundleHandle, const char* name) noexcept;
bool macPreloadModule(const std::string& utf8Path, bool isBundleDir, std::string& outError);
} // namespace detail
#elif defined(_WIN32)
namespace {

std::filesystem::path resolveWindowsTarget(const std::string& utf8Path, bool isBundleDir) {
    const std::filesystem::path p = utf8ToPath(utf8Path);
    std::error_code ec;
    if (isBundleDir && std::filesystem::is_directory(p, ec)) {
#if defined(_M_ARM64) || defined(_M_ARM64EC)
        constexpr const char* kArchDir = "arm64-win";
#else
        constexpr const char* kArchDir = "x86_64-win";
#endif
        const std::filesystem::path vst3Bin = p / "Contents" / kArchDir / p.filename();
        if (std::filesystem::exists(vst3Bin, ec)) return vst3Bin;
        const std::string dllName = pathToUtf8(p.stem()) + ".dll";
        const std::filesystem::path dllBin = p / "Contents" / kArchDir / utf8ToPath(dllName);
        if (std::filesystem::exists(dllBin, ec)) return dllBin;
    }
    return p;
}

} // namespace
#else
namespace {

std::filesystem::path resolveLinuxTarget(const std::string& utf8Path, bool isBundleDir) {
    const std::filesystem::path p = utf8ToPath(utf8Path);
    std::error_code ec;
    if (isBundleDir && std::filesystem::is_directory(p, ec)) {
        struct utsname u{};
        if (::uname(&u) == 0) {
            const std::string soName = pathToUtf8(p.stem()) + ".so";
            const std::filesystem::path soBin =
                p / "Contents" / (std::string(u.machine) + "-linux") / utf8ToPath(soName);
            if (std::filesystem::exists(soBin, ec)) return soBin;
        }
    }
    return p;
}

} // namespace
#endif

DynamicModule::~DynamicModule() {
    close();
}

DynamicModule::DynamicModule(DynamicModule&& other) noexcept
    : handle_(std::exchange(other.handle_, nullptr)), bundleHandle_(std::exchange(other.bundleHandle_, nullptr)),
      path_(std::move(other.path_)) {}

DynamicModule& DynamicModule::operator=(DynamicModule&& other) noexcept {
    if (this != &other) {
        close();
        handle_ = std::exchange(other.handle_, nullptr);
        bundleHandle_ = std::exchange(other.bundleHandle_, nullptr);
        path_ = std::move(other.path_);
    }
    return *this;
}

bool DynamicModule::open(const std::string& utf8Path, bool isBundleDir, std::string& outError) {
    close();
    outError.clear();
    if (utf8Path.empty()) {
        outError = "empty module path";
        return false;
    }

#if defined(__APPLE__)
    if (!detail::macOpenModule(utf8Path, isBundleDir, handle_, bundleHandle_, outError)) return false;
#elif defined(_WIN32)
    const std::filesystem::path target = resolveWindowsTarget(utf8Path, isBundleDir);
    HMODULE mod = ::LoadLibraryW(target.c_str());
    if (mod == nullptr) {
        outError = "LoadLibrary failed (" + std::to_string(::GetLastError()) + ")";
        return false;
    }
    handle_ = mod;
#else
    const std::filesystem::path target = resolveLinuxTarget(utf8Path, isBundleDir);
    void* dl = ::dlopen(target.c_str(), RTLD_LOCAL | RTLD_NOW);
    if (dl == nullptr) {
        const char* why = ::dlerror();
        outError = why != nullptr ? why : "dlopen failed";
        return false;
    }
    handle_ = dl;
#endif

    path_ = utf8Path;
    return true;
}

void DynamicModule::close() noexcept {
    if (handle_ == nullptr && bundleHandle_ == nullptr) return;
#if defined(__APPLE__)
    detail::macCloseModule(handle_, bundleHandle_);
#elif defined(_WIN32)
    if (handle_ != nullptr) ::FreeLibrary(static_cast<HMODULE>(handle_));
#else
    if (handle_ != nullptr) ::dlclose(handle_);
#endif
    handle_ = nullptr;
    bundleHandle_ = nullptr;
    path_.clear();
}

void* DynamicModule::symbol(const char* name) const noexcept {
    if (name == nullptr || *name == '\0') return nullptr;
#if defined(__APPLE__)
    return detail::macModuleSymbol(handle_, bundleHandle_, name);
#elif defined(_WIN32)
    return handle_ != nullptr ? reinterpret_cast<void*>(::GetProcAddress(static_cast<HMODULE>(handle_), name))
                              : nullptr;
#else
    return handle_ != nullptr ? ::dlsym(handle_, name) : nullptr;
#endif
}

bool DynamicModule::preload(const std::string& utf8Path, bool isBundleDir, std::string& outError) {
    outError.clear();
    if (utf8Path.empty()) {
        outError = "empty module path";
        return false;
    }

#if defined(__APPLE__)
    return detail::macPreloadModule(utf8Path, isBundleDir, outError);
#elif defined(_WIN32)
    const std::filesystem::path target = resolveWindowsTarget(utf8Path, isBundleDir);
    if (::LoadLibraryW(target.c_str()) != nullptr) return true;
    outError = "LoadLibrary failed (" + std::to_string(::GetLastError()) + ")";
    return false;
#else
    const std::filesystem::path target = resolveLinuxTarget(utf8Path, isBundleDir);
    if (::dlopen(target.c_str(), RTLD_LOCAL | RTLD_NOW) != nullptr) return true;
    const char* why = ::dlerror();
    outError = why != nullptr ? why : "dlopen failed";
    return false;
#endif
}

} // namespace nota::core
