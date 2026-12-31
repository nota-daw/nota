// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "worker/Probes.h"
#include "nota/pluginscanner/wire/ScanWireCodec.h"

#include <cstdio>
#include <cstdlib>
#include <iostream>
#include <string_view>

#if defined(_WIN32)
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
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
    if (argc < 3) {
        std::cerr << "usage: nota-scanworker <formatName> <fileOrIdentifier>\n";
        return 2;
    }
    for (const auto& backend : backends) {
        if (backend.id != argv[1]) continue;
        Products found;
        (void)backend.probe(argv[2], found);
        std::cout << nota::pluginscanner::encodeScanResults(found) << std::endl;
        // A plug-in can hang in static teardown even after a successful scan.
        exitWorkerNow(0);
    }
    std::cerr << "unknown format: " << argv[1] << '\n';
    return 3;
}
