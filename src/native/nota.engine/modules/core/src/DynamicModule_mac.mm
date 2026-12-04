// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#if defined(__APPLE__)

#import <CoreFoundation/CoreFoundation.h>

#include "nota/core/Utf8Path.h"

#include <cstring>
#include <dlfcn.h>
#include <limits.h>
#include <string>

namespace nota::core::detail {
namespace {

std::string cfStringToUtf8(CFStringRef str) {
    if (str == nullptr) return {};
    const CFIndex len = CFStringGetLength(str);
    const CFIndex maxSize = CFStringGetMaximumSizeForEncoding(len, kCFStringEncodingUTF8) + 1;
    if (maxSize <= 0) return {};
    std::string out(static_cast<size_t>(maxSize), '\0');
    if (CFStringGetCString(str, out.data(), maxSize, kCFStringEncodingUTF8)) {
        out.resize(std::strlen(out.c_str()));
        return out;
    }
    return {};
}

std::string cfErrorToUtf8(CFErrorRef err, const char* fallback) {
    if (err != nullptr) {
        if (CFStringRef why = CFErrorCopyFailureReason(err)) {
            std::string s = cfStringToUtf8(why);
            CFRelease(why);
            if (!s.empty()) return s;
        }
        if (CFStringRef desc = CFErrorCopyDescription(err)) {
            std::string s = cfStringToUtf8(desc);
            CFRelease(desc);
            if (!s.empty()) return s;
        }
    }
    return fallback;
}

bool resolveBundleExecutablePath(const std::string& utf8Path, std::string& outExecPath, CFBundleRef& outBundle) {
    outBundle = nullptr;
    outExecPath.clear();

    CFURLRef url = CFURLCreateFromFileSystemRepresentation(kCFAllocatorDefault,
        reinterpret_cast<const UInt8*>(utf8Path.c_str()), static_cast<CFIndex>(utf8Path.size()), true);
    if (url == nullptr) return false;

    CFBundleRef bundle = CFBundleCreate(kCFAllocatorDefault, url);
    CFRelease(url);
    if (bundle == nullptr) return false;

    if (CFURLRef execUrl = CFBundleCopyExecutableURL(bundle)) {
        CFURLRef absExec = CFURLCopyAbsoluteURL(execUrl);
        CFRelease(execUrl);
        if (absExec != nullptr) {
            UInt8 buf[PATH_MAX]{};
            if (CFURLGetFileSystemRepresentation(absExec, true, buf, static_cast<CFIndex>(sizeof(buf)))) {
                outExecPath.assign(reinterpret_cast<const char*>(buf));
            }
            CFRelease(absExec);
        }
    }

    outBundle = bundle;
    return true;
}

} // namespace

bool macOpenModule(
    const std::string& utf8Path, bool isBundleDir, void*& outHandle, void*& outBundleHandle, std::string& outError) {
    outHandle = nullptr;
    outBundleHandle = nullptr;
    outError.clear();

    if (isBundleDir && nota::core::isDirectoryUtf8(utf8Path)) {
        std::string execPath;
        CFBundleRef bundle = nullptr;
        if (resolveBundleExecutablePath(utf8Path, execPath, bundle) && bundle != nullptr) {
            if (!execPath.empty()) {
                CFRelease(bundle);
                void* dl = ::dlopen(execPath.c_str(), RTLD_LOCAL | RTLD_NOW);
                if (dl != nullptr) {
                    outHandle = dl;
                    return true;
                }
                const char* why = ::dlerror();
                outError = why != nullptr ? why : "dlopen failed for bundle executable";
                return false;
            }

            CFErrorRef err = nullptr;
            const Boolean loaded = CFBundleLoadExecutableAndReturnError(bundle, &err);
            if (loaded) {
                outBundleHandle = const_cast<void*>(static_cast<const void*>(bundle));
                return true;
            }
            outError = cfErrorToUtf8(err, "the bundle's executable didn't load");
            if (err != nullptr) CFRelease(err);
            CFRelease(bundle);
            return false;
        }
    }

    void* dl = ::dlopen(utf8Path.c_str(), RTLD_LOCAL | RTLD_NOW);
    if (dl != nullptr) {
        outHandle = dl;
        return true;
    }
    const char* why = ::dlerror();
    outError = why != nullptr ? why : "dlopen failed";
    return false;
}

void macCloseModule(void* handle, void* bundleHandle) noexcept {
    if (handle != nullptr) ::dlclose(handle);
    if (bundleHandle != nullptr) {
        // CFBundle unload is global rather than ref-counted and unsafe for ObjC bundles;
        // simply drop our CoreFoundation reference.
        CFRelease(static_cast<CFBundleRef>(bundleHandle));
    }
}

void* macModuleSymbol(void* handle, void* bundleHandle, const char* name) noexcept {
    if (handle != nullptr) return ::dlsym(handle, name);
    if (bundleHandle == nullptr || name == nullptr) return nullptr;
    CFStringRef sym = CFStringCreateWithCString(kCFAllocatorDefault, name, kCFStringEncodingUTF8);
    if (sym == nullptr) return nullptr;
    void* fn = CFBundleGetFunctionPointerForName(static_cast<CFBundleRef>(bundleHandle), sym);
    CFRelease(sym);
    return fn;
}

bool macPreloadModule(const std::string& utf8Path, bool isBundleDir, std::string& outError) {
    outError.clear();
    if (isBundleDir && nota::core::isDirectoryUtf8(utf8Path)) {
        CFURLRef url = CFURLCreateFromFileSystemRepresentation(kCFAllocatorDefault,
            reinterpret_cast<const UInt8*>(utf8Path.c_str()), static_cast<CFIndex>(utf8Path.size()), true);
        if (url == nullptr) return true;
        CFBundleRef bundle = CFBundleCreate(kCFAllocatorDefault, url);
        CFRelease(url);
        if (bundle == nullptr) return true;
        CFErrorRef err = nullptr;
        const Boolean ok = CFBundleLoadExecutableAndReturnError(bundle, &err);
        if (ok) {
            CFRelease(bundle);
            return true;
        }
        outError = cfErrorToUtf8(err, "the bundle's executable didn't load");
        if (err != nullptr) CFRelease(err);
        CFRelease(bundle);
        return false;
    }

    if (::dlopen(utf8Path.c_str(), RTLD_LOCAL | RTLD_NOW) != nullptr) return true;
    const char* why = ::dlerror();
    outError = why != nullptr ? why : "dlopen failed";
    return false;
}

} // namespace nota::core::detail

#endif // defined(__APPLE__)
