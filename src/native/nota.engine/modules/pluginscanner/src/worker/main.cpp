// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/pluginscanner/wire/ScanWireCodec.h"
#include "worker/Probes.h"

#include <cstdio>
#include <cstdlib>
#include <iostream>
#include <string>
#include <string_view>

#if defined(_WIN32)
#ifndef NOMINMAX
#define NOMINMAX
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>
#include <shellapi.h>
#endif

namespace {
using namespace nota::pluginscanner::worker;

struct Backend {
    std::string_view id;
    Probe* probe;
};

// Looking up a non-JUCE format must never initialize JUCE or a host registry.
constexpr Backend backends[] = {
    {"CLAP", probeClap},
    {"LV2", probeLv2},
    {"VST2", probeVst2},
    {"VST3", probeVst3},
#if defined(__APPLE__)
    {"AudioUnit", probeAudioUnit},
#endif
};

#if defined(_WIN32)
std::string wideToUtf8(const wchar_t* wide) {
    if (wide == nullptr || *wide == L'\0') return {};
    const int n = ::WideCharToMultiByte(CP_UTF8, 0, wide, -1, nullptr, 0, nullptr, nullptr);
    if (n <= 1) return {};
    std::string out(static_cast<size_t>(n), '\0');
    if (::WideCharToMultiByte(CP_UTF8, 0, wide, -1, out.data(), n, nullptr, nullptr) != n) return {};
    out.pop_back();
    return out;
}
#endif

[[noreturn]] void exitWorkerNow(int code) {
    std::fflush(stdout);
    std::fflush(stderr);
#if defined(_WIN32)
    ::TerminateProcess(::GetCurrentProcess(), static_cast<UINT>(code));
#endif
    std::_Exit(code);
}

} // namespace

int main(int argc, char** argv) {
    std::string formatArg;
    std::string candidateArg;
#if defined(_WIN32)
    // Decode UTF-16 command-line arguments to UTF-8 so non-ASCII plug-in paths survive on Windows.
    int wargc = 0;
    if (LPWSTR* wargv = ::CommandLineToArgvW(::GetCommandLineW(), &wargc); wargv != nullptr) {
        if (wargc >= 3) {
            formatArg = wideToUtf8(wargv[1]);
            candidateArg = wideToUtf8(wargv[2]);
        }
        ::LocalFree(wargv);
    }
    if (formatArg.empty() || candidateArg.empty()) {
        if (argc < 3) {
            std::cerr << "usage: nota-scanworker <formatName> <fileOrIdentifier>\n";
            return 2;
        }
        formatArg = argv[1];
        candidateArg = argv[2];
    }
#else
    if (argc < 3) {
        std::cerr << "usage: nota-scanworker <formatName> <fileOrIdentifier>\n";
        return 2;
    }
    formatArg = argv[1];
    candidateArg = argv[2];
#endif

    for (const auto& backend : backends) {
        if (backend.id != formatArg) continue;
        Products found;
        (void)backend.probe(candidateArg, found);
        std::cout << nota::pluginscanner::encodeScanResults(found) << std::endl;
        // A plug-in can hang in static teardown even after a successful scan.
        exitWorkerNow(0);
    }
    std::cerr << "unknown format: " << formatArg << '\n';
    return 3;
}
