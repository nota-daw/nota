# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
# Nota plugin scanner module: JUCE-free out-of-process scan coordinator and
# wire codec (`nota_pluginscanner`), plus the isolated `nota-scanworker`
# executable carrying private per-format probes.

set(NOTA_PLUGINSCANNER_PUBLIC_HEADERS
    include/nota/pluginscanner/Export.h
    include/nota/pluginscanner/OutOfProcessScanner.h
    include/nota/pluginscanner/IPluginScanner.h
    include/nota/pluginscanner/PluginScannerImpl.h
    include/nota/pluginscanner/PluginScannerModule.h
    include/nota/pluginscanner/wire/ScanWireCodec.h
)

# Coordinator library: pure C++20, zero JUCE, zero plugin-probing SDKs.
nota_add_shared_module(nota_pluginscanner
    ALIAS pluginscanner
    EXPORT_MACRO NOTA_PLUGINSCANNER
    PUBLIC_HEADERS ${NOTA_PLUGINSCANNER_PUBLIC_HEADERS}
    SOURCES
        src/wire/ScanWireCodec.cpp
        src/OutOfProcessScanner.cpp
        src/PluginScannerImpl.cpp
        src/PluginScannerModule.cpp
)
target_link_libraries(nota_pluginscanner
    PUBLIC nota::plugins
    PRIVATE nota::core nota_plugin_xml
)

# --- Isolated worker probes (linked EXCLUSIVELY into nota-scanworker) --------
set(NOTA_WORKER_JUCE_DEFS
    JUCE_STANDALONE_APPLICATION=0
    JUCE_USE_CURL=0
    JUCE_WEB_BROWSER=0
    JUCE_MODAL_LOOPS_PERMITTED=0
    JUCE_PLUGINHOST_VST3=1
    JUCE_PLUGINHOST_ARA=1
)
if(APPLE)
    list(APPEND NOTA_WORKER_JUCE_DEFS JUCE_PLUGINHOST_AU=1)
endif()

add_library(nota_scanworker_juce STATIC)
nota_apply_common_target_settings(nota_scanworker_juce)
target_compile_definitions(nota_scanworker_juce PRIVATE ${NOTA_WORKER_JUCE_DEFS})
target_link_libraries(nota_scanworker_juce PRIVATE
    juce::juce_audio_processors juce::juce_recommended_config_flags)
if(APPLE)
    target_link_libraries(nota_scanworker_juce PRIVATE "-framework CoreAudioKit")
endif()
if(NOTA_ENABLE_SANITIZERS)
    if(MSVC)
        target_compile_options(nota_scanworker_juce PRIVATE /fsanitize=address)
    elseif(CMAKE_CXX_COMPILER_ID MATCHES "Clang|GNU")
        target_compile_options(nota_scanworker_juce PRIVATE -fsanitize=address,undefined -fno-omit-frame-pointer)
    endif()
endif()

add_library(nota_probe_juce STATIC src/worker/probes/JuceProbe.cpp)
nota_apply_common_target_settings(nota_probe_juce)
nota_enable_strict_cxx(nota_probe_juce)
target_include_directories(nota_probe_juce PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}/src")
target_include_directories(nota_probe_juce SYSTEM PRIVATE
    $<TARGET_PROPERTY:juce::juce_audio_processors,INTERFACE_INCLUDE_DIRECTORIES>)
target_compile_definitions(nota_probe_juce PRIVATE ${NOTA_WORKER_JUCE_DEFS}
    $<TARGET_PROPERTY:juce::juce_audio_processors,INTERFACE_COMPILE_DEFINITIONS>)
target_link_libraries(nota_probe_juce PRIVATE nota::plugin_contracts nota_scanworker_juce)

function(nota_worker_probe target source)
    add_library(${target} STATIC "${source}")
    nota_apply_common_target_settings(${target})
    nota_enable_strict_cxx(${target})
    target_include_directories(${target} PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}/src")
    target_link_libraries(${target} PRIVATE nota::core nota::plugin_contracts)
endfunction()

nota_worker_probe(nota_probe_vst2 src/worker/probes/Vst2Probe.cpp)
target_include_directories(nota_probe_vst2 SYSTEM PRIVATE "${vst2sdk_SOURCE_DIR}/include")
target_link_libraries(nota_probe_vst2 PRIVATE nota_plugin_xml)

nota_worker_probe(nota_probe_clap src/worker/probes/ClapProbe.cpp)
target_link_libraries(nota_probe_clap PRIVATE nota_clap_headers)

nota_worker_probe(nota_probe_lv2 src/worker/probes/Lv2Probe.cpp)
target_link_libraries(nota_probe_lv2 PRIVATE nota_lv2_model)

# Loading candidates belongs exclusively to this process. Do not link either
# application library here, even indirectly through an adapter.
add_executable(nota-scanworker src/worker/main.cpp src/wire/ScanWireCodec.cpp)
nota_apply_common_target_settings(nota-scanworker)
nota_enable_strict_cxx(nota-scanworker)
target_include_directories(nota-scanworker PRIVATE include src)
target_compile_definitions(nota-scanworker PRIVATE NOTA_SCANWORKER)
target_link_libraries(nota-scanworker PRIVATE
    nota_probe_juce nota_probe_vst2 nota_probe_clap nota_probe_lv2 nota_plugin_xml)
if(WIN32)
    target_link_libraries(nota-scanworker PRIVATE shell32)
endif()

# --- Out-of-process scanner resilience self-test ----------------------------
add_executable(nota-scanner-selftest
    tests/ScannerSelfTest.cpp
)
nota_apply_common_target_settings(nota-scanner-selftest)
nota_enable_strict_cxx(nota-scanner-selftest)
target_link_libraries(nota-scanner-selftest PRIVATE nota::pluginscanner nota::core)
