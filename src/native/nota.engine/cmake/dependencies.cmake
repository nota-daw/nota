# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
#
# CMake dependencies via CPM (general infra, not per-library vendoring).
# Nothing here lands in the repo: CPM fetches each package into the build dir
# (_deps) — or CPM_SOURCE_CACHE when set (CI caches it) — from a pinned
# URL + URL_HASH or a commit SHA below (never a movable tag; the release it
# matches is in the comment). To add a dependency, append one CPMAddPackage
# block and its row in LICENSES/third-party.md.

CPMAddPackage(
    NAME nlohmann_json
    VERSION 3.12.0
    URL "https://github.com/nlohmann/json/releases/download/v3.12.0/json.tar.xz"
    URL_HASH "SHA256=42f6e95cad6ec532fd372391373363b62a14af6d771056dbfc86160e6dfff7aa"
    OPTIONS
        "JSON_BuildTests OFF"
        "JSON_Install OFF"
)
CPMAddPackage(
    NAME dr_libs
    URL "https://github.com/mackron/dr_libs/archive/cd99e2cca5ccb48f8d000f1cd844424dcdbbaf59.tar.gz"
    URL_HASH "SHA256=f65ec7dff6e34e74391f12d322b240d7567acb0c4017f1d47502eb053dffe32a"
    DOWNLOAD_ONLY YES
)
CPMAddPackage(
    NAME miniaudio
    URL "https://github.com/mackron/miniaudio/archive/refs/tags/0.11.25.tar.gz"
    URL_HASH "SHA256=b900edcffe979816e2560a0580b9b1216d674b4f17fbadeca8f777a7f8ab0274"
    DOWNLOAD_ONLY YES
)
CPMAddPackage(
    NAME signalsmith_linear
    URL "https://github.com/Signalsmith-Audio/linear/archive/7f53cdd1ccd52b409dacf2af24e7ff838c5580cd.tar.gz"
    URL_HASH "SHA256=578acaef191a3e7aa0330fc699cc0b8f3b56f0316f45bf553f57d7bdd618f12b"
    DOWNLOAD_ONLY YES
)
if(NOT APPLE)
    CPMAddPackage(
        NAME pffft
        URL "https://github.com/marton78/pffft/archive/v1.3.0.tar.gz"
        URL_HASH "SHA256=055058d886e72b45e797179681b0d8b658688a37c1dc6fdbff2094074d9515ac"
        DOWNLOAD_ONLY YES
    )
endif()
CPMAddPackage(
    NAME signalsmith_stretch
    URL "https://github.com/Signalsmith-Audio/signalsmith-stretch/archive/57b93f4e9206a089a45387eaa39bdc9f310d3308.tar.gz"
    URL_HASH "SHA256=ad02e24334438b203e81d44f6c9906f3c6773e90a4ea923bb3e73d15697187d6"
    DOWNLOAD_ONLY YES
)
CPMAddPackage(
    NAME hiir
    URL "https://ldesoras.fr/src/hiir-1.50.zip"
    URL_HASH "SHA256=8a13724e8d698a40f53687d40466443879f6250abd2229097f3990b76e6855a6"
    DOWNLOAD_ONLY YES
)
CPMAddPackage(
    NAME flac
    URL "https://github.com/xiph/flac/archive/refs/tags/1.5.0.tar.gz"
    URL_HASH "SHA256=aea54ed186ad07a34750399cb27fc216a2b62d0ffcd6dc2e3064a3518c3146f8"
    OPTIONS
        "WITH_OGG OFF"
        "BUILD_PROGRAMS OFF"
        "BUILD_TESTING OFF"
        "BUILD_EXAMPLES OFF"
        "BUILD_DOCS OFF"
        "BUILD_CXXLIBS OFF"
        "INSTALL_MANPAGES OFF"
)
CPMAddPackage(
    NAME rtmidi
    URL "https://github.com/thestk/rtmidi/archive/518f8f1168afe745ea9660e11eeee044e74eeaa1.tar.gz"
    URL_HASH "SHA256=a8379f8fdf8f65407b2b4e17d695192f539fe159681e1bcfadf2dd190e2c353c"
    DOWNLOAD_ONLY YES
)
CPMAddPackage(
    NAME lame
    URL "https://sourceforge.net/projects/lame/files/lame/3.100/lame-3.100.tar.gz/download"
    URL_HASH "SHA256=ddfe36cab873794038ae2c1210557ad34857a4b6bdc515785d1da9e175b1da1e"
    DOWNLOAD_ONLY YES
)
CPMAddPackage(
    NAME JUCE
    URL "https://github.com/juce-framework/JUCE/archive/refs/tags/8.0.14.tar.gz"
    URL_HASH "SHA256=ceb18e4ac9ab5ea71f3f20240d5852707767a1789ab43d06656a296da9e62f3e"
)
# Steinberg ASIO SDK 2.3.4 (2025-10-15), used under its GPLv3 option (LICENSES/third-party.md
# note 8). Windows only, headers only: common/asio.h, iasiodrv.h, asiosys.h — no SDK .cpp
# is built (src/audio_io/windows/ talks to drivers through IASIO itself).
if(WIN32)
    CPMAddPackage(
        NAME asiosdk
        URL "https://download.steinberg.net/sdk_downloads/ASIO-SDK_2.3.4_2025-10-15.zip"
        URL_HASH "SHA256=d5ebf0c20dd2c5f43771fd0c1418f4b361bf52434ee670097cfa6b3a335e2eca"
        DOWNLOAD_ONLY YES
    )
endif()

# CLAP 1.2.11 (MIT), headers only. Keep the SDK private to the two backends.
CPMAddPackage(
    NAME clap
    VERSION 1.2.11
    URL "https://github.com/free-audio/clap/archive/refs/tags/1.2.11.tar.gz"
    URL_HASH "SHA256=a107b95a7a3e2f5aed661f2774cd0d49e4e7f8e340c33819606a1101aa700a14"
    DOWNLOAD_ONLY YES
)

add_library(nota_clap_headers INTERFACE)
target_include_directories(nota_clap_headers SYSTEM INTERFACE "${clap_SOURCE_DIR}/include")

# Xaymar clean-room VST 2.x SDK v0.4.0 (commit 339d4f31590bf77c0d0d248e09a380ac6285e069,
# BSD-3-Clause, LICENSES/third-party.md note 9). Header-only (include/vst.h); consumed
# privately by modules/pluginscanner/src/backends/vst2 and modules/pluginhost/src/backends/vst2.
CPMAddPackage(
    NAME vst2sdk
    VERSION 0.4.0
    URL "https://github.com/Xaymar/vst2sdk/archive/refs/tags/v0.4.0.tar.gz"
    URL_HASH "SHA256=3a665e2899bc19eda90b72b062dcdb419c83784cc9d339a18400fd93881b0ced"
    DOWNLOAD_ONLY YES
)

# Celemony ARA SDK 2.3.0 (Apache-2.0, LICENSES/third-party.md note 11): the interface headers and
# the small dispatch library JUCE's ARA hosting classes are written on. JUCE looks for the folders
# ARA_API and ARA_Library side by side, so both are laid out under the build directory.
CPMAddPackage(
    NAME ara_api
    VERSION 2.3.0
    URL "https://github.com/Celemony/ARA_API/archive/65ec5c43b943a48cb5446f448a0492db6af8534b.tar.gz"
    URL_HASH "SHA256=cb4b2af9899095180186383bb1ca564e303bc51d5791b707c575282f263e796e"
    DOWNLOAD_ONLY YES
)
CPMAddPackage(
    NAME ara_library
    VERSION 2.3.0
    URL "https://github.com/Celemony/ARA_Library/archive/d18a6a5e489816316be84a9de0eaf7307bc1abe4.tar.gz"
    URL_HASH "SHA256=691b673d02db79d749b1032125bce1d15200cf76ff180b0541bf1df4830c81cf"
    DOWNLOAD_ONLY YES
)
set(NOTA_ARA_SDK_DIR "${CMAKE_BINARY_DIR}/ara_sdk")
file(COPY "${ara_api_SOURCE_DIR}/" DESTINATION "${NOTA_ARA_SDK_DIR}/ARA_API"
    FILES_MATCHING PATTERN "*.h" PATTERN "LICENSE.txt")
file(COPY "${ara_library_SOURCE_DIR}/" DESTINATION "${NOTA_ARA_SDK_DIR}/ARA_Library"
    FILES_MATCHING PATTERN "*.h" PATTERN "*.c" PATTERN "*.cpp" PATTERN "LICENSE.txt")
juce_set_ara_sdk_path("${NOTA_ARA_SDK_DIR}")

if(NOTA_BUILD_TESTS)
    CPMAddPackage(
        NAME Catch2
        VERSION 3.16.1
        URL "https://github.com/catchorg/Catch2/archive/refs/tags/v3.16.1.tar.gz"
        URL_HASH "SHA256=d16bd1b8b2364918bd472cb216394acb93bde6784890df0d91bccfb3f28d777d"
    )
endif()

include("${CMAKE_CURRENT_LIST_DIR}/lv2.cmake")
