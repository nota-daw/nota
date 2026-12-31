# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
# Nota plug-in domain module: contracts, shared format rules, catalog, format
# registries, and in-process hosting (VST3/AU via JUCE, clean-room VST2, CLAP,
# LV2, background loader, editors, ARA). Never depends on pluginscanner.

# Value types and lookup contracts shared by engine_runtime and nota-scanworker
# without linking application services.
add_library(nota_plugin_contracts INTERFACE)
add_library(nota::plugin_contracts ALIAS nota_plugin_contracts)
target_include_directories(nota_plugin_contracts INTERFACE "${CMAKE_CURRENT_SOURCE_DIR}/include")

# Private format support shared by plugins and scanworker adapters.
# Neither target exposes vendor headers to public consumers.
add_library(nota_lv2_model INTERFACE)
target_include_directories(nota_lv2_model INTERFACE "${CMAKE_CURRENT_SOURCE_DIR}/src/backends/lv2")
target_link_libraries(nota_lv2_model INTERFACE nota_lilv)

add_library(nota_plugin_xml STATIC src/catalog/SimpleXml.cpp)
nota_apply_common_target_settings(nota_plugin_xml)
nota_enable_strict_cxx(nota_plugin_xml)
target_link_libraries(nota_plugin_xml PUBLIC nota::plugin_contracts PRIVATE nota::core)
target_include_directories(nota_plugin_xml PUBLIC "${CMAKE_CURRENT_SOURCE_DIR}/src/catalog")

# Unified JUCE-free filesystem discovery for CLAP, LV2, and VST2.
add_library(nota_plugins_discovery STATIC
    src/discovery/FileFormatDiscovery.cpp
    src/discovery/ClapDiscovery.cpp
    src/discovery/Lv2Discovery.cpp
    src/discovery/Vst2Discovery.cpp
)
nota_apply_common_target_settings(nota_plugins_discovery)
nota_enable_strict_cxx(nota_plugins_discovery)
set_target_properties(nota_plugins_discovery PROPERTIES POSITION_INDEPENDENT_CODE ON)
target_compile_definitions(nota_plugins_discovery PRIVATE NOTA_PLUGINS_EXPORTS)
target_include_directories(nota_plugins_discovery PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}/src")
target_link_libraries(nota_plugins_discovery PRIVATE nota::plugin_contracts nota::core)
if(WIN32)
    target_link_libraries(nota_plugins_discovery PRIVATE advapi32)
endif()

set(NOTA_PLUGINS_PUBLIC_HEADERS
    include/nota/plugins/DefaultPluginHost.h
    include/nota/plugins/Export.h
    include/nota/plugins/IHostedPluginInstance.h
    include/nota/plugins/IPluginCatalog.h
    include/nota/plugins/IPluginFormatBackend.h
    include/nota/plugins/IPluginHostBackend.h
    include/nota/plugins/IPluginLookup.h
    include/nota/plugins/PluginCatalogImpl.h
    include/nota/plugins/PluginDescriptor.h
    include/nota/plugins/PluginFormatRegistry.h
    include/nota/plugins/PluginHostBackendRegistry.h
    include/nota/plugins/PluginHostImpl.h
    include/nota/plugins/PluginSystem.h
)

set(NOTA_HOST_JUCE_DEFS
    JUCE_STANDALONE_APPLICATION=0
    JUCE_USE_CURL=0
    JUCE_WEB_BROWSER=0
    JUCE_MODAL_LOOPS_PERMITTED=0
    JUCE_PLUGINHOST_VST3=1
    JUCE_PLUGINHOST_ARA=1
)
if(APPLE)
    list(APPEND NOTA_HOST_JUCE_DEFS JUCE_PLUGINHOST_AU=1)
endif()

# Private JUCE backend compilation unit holder so third-party JUCE sources build
# without Nota's strict -Werror flags while our own C++ sources stay strictly checked.
add_library(nota_plugins_juce STATIC
    src/backends/juce/JuceFormatDiscovery.cpp
    src/backends/juce/JuceHostBackend.cpp
    src/hosting/NotaPlayHead.cpp
    src/ara/AraDocument.cpp
)
nota_apply_common_target_settings(nota_plugins_juce)
set_target_properties(nota_plugins_juce PROPERTIES POSITION_INDEPENDENT_CODE ON)
target_compile_definitions(nota_plugins_juce PRIVATE ${NOTA_HOST_JUCE_DEFS} $<$<PLATFORM_ID:Windows>:NOTA_PLUGINS_EXPORTS>)
target_include_directories(nota_plugins_juce
    PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src"
)
target_link_libraries(nota_plugins_juce
    PRIVATE
        nota::plugin_contracts
        nota::core
        nota::dsp
        juce::juce_audio_processors
        juce::juce_gui_basics
        juce::juce_gui_extra
        juce::juce_recommended_config_flags
)
if(APPLE)
    target_link_libraries(nota_plugins_juce PRIVATE "-framework CoreAudioKit")
endif()
if(NOTA_ENABLE_SANITIZERS)
    if(MSVC)
        target_compile_options(nota_plugins_juce PRIVATE /fsanitize=address)
    elseif(CMAKE_CXX_COMPILER_ID MATCHES "Clang|GNU")
        target_compile_options(nota_plugins_juce PRIVATE -fsanitize=address,undefined -fno-omit-frame-pointer)
    endif()
endif()
if(NOT MSVC)
    # The ARA adapter includes the VST3 SDK directly. Diagnose our wrapper, treating
    # the bundled vendor headers as system headers just like the other SDKs.
    set_source_files_properties(src/backends/juce/JuceFormatDiscovery.cpp src/backends/juce/JuceHostBackend.cpp
        src/hosting/NotaPlayHead.cpp src/ara/AraDocument.cpp PROPERTIES
        COMPILE_OPTIONS "-Wall;-Wextra;-Wshadow;-Wnon-virtual-dtor;-Woverloaded-virtual;-Wnull-dereference;-Wformat=2;$<$<BOOL:${NOTA_STRICT_WARNINGS_AS_ERRORS}>:-Werror>")
    set_property(SOURCE src/ara/AraDocument.cpp APPEND PROPERTY COMPILE_OPTIONS
        "-isystem${JUCE_MODULES_DIR}/juce_audio_processors_headless/format_types/VST3_SDK")
endif()

# Private JUCE-free VST2 backend built over clean-room Xaymar/vst2sdk v0.4.0.
add_library(nota_plugins_vst2 STATIC
    src/backends/vst2/Vst2HostBackend.cpp
    src/backends/vst2/Vst2PluginInstance.cpp
    src/backends/vst2/Vst2StateCodec.cpp
)
nota_apply_common_target_settings(nota_plugins_vst2)
nota_enable_strict_cxx(nota_plugins_vst2)
set_target_properties(nota_plugins_vst2 PROPERTIES POSITION_INDEPENDENT_CODE ON)
target_compile_definitions(nota_plugins_vst2 PRIVATE NOTA_PLUGINS_EXPORTS)
target_include_directories(nota_plugins_vst2
    PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src"
)
target_include_directories(nota_plugins_vst2 SYSTEM PRIVATE "${vst2sdk_SOURCE_DIR}/include")
target_link_libraries(nota_plugins_vst2 PRIVATE nota::plugin_contracts nota::core nota::dsp)

# Private JUCE-free CLAP backend.
add_library(nota_plugins_clap STATIC
    src/backends/clap/ClapHostBackend.cpp
    src/backends/clap/ClapPluginInstance.cpp
    src/backends/clap/ClapHostExtensions.cpp
    src/backends/clap/ClapParams.cpp
    src/backends/clap/ClapProcess.cpp
    src/backends/clap/ClapState.cpp
    src/backends/clap/ClapEditor.cpp
)
if(APPLE)
    target_sources(nota_plugins_clap PRIVATE src/backends/clap/ClapEditor_mac.mm)
    set_source_files_properties(src/backends/clap/ClapEditor_mac.mm PROPERTIES COMPILE_OPTIONS "-fobjc-arc")
    target_link_libraries(nota_plugins_clap PRIVATE "-framework AppKit")
elseif(WIN32)
    target_sources(nota_plugins_clap PRIVATE src/backends/clap/ClapEditor_win.cpp)
    target_link_libraries(nota_plugins_clap PRIVATE user32)
else()
    find_package(X11 REQUIRED)
    target_sources(nota_plugins_clap PRIVATE src/backends/clap/ClapEditor_linux.cpp)
    target_link_libraries(nota_plugins_clap PRIVATE X11::X11)
endif()
nota_apply_common_target_settings(nota_plugins_clap)
nota_enable_strict_cxx(nota_plugins_clap)
set_target_properties(nota_plugins_clap PROPERTIES
    POSITION_INDEPENDENT_CODE ON
    CXX_VISIBILITY_PRESET hidden
    VISIBILITY_INLINES_HIDDEN ON
)
target_compile_definitions(nota_plugins_clap PRIVATE NOTA_PLUGINS_EXPORTS)
target_include_directories(nota_plugins_clap
    PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src"
)
target_link_libraries(nota_plugins_clap PRIVATE nota::plugin_contracts nota::core nota::dsp nota_clap_headers)

# Private JUCE-free LV2 backend.
if(APPLE)
    set(NOTA_LV2_EDITOR_VIEW src/backends/lv2/Lv2EditorView_mac.mm)
    set(NOTA_LV2_VIEW_LIBS "-framework AppKit")
    set_source_files_properties(src/backends/lv2/Lv2EditorView_mac.mm PROPERTIES COMPILE_OPTIONS "-fobjc-arc")
elseif(WIN32)
    set(NOTA_LV2_EDITOR_VIEW src/backends/lv2/Lv2EditorView_win.cpp)
    set(NOTA_LV2_VIEW_LIBS user32)
else()
    find_package(X11 REQUIRED)
    set(NOTA_LV2_EDITOR_VIEW src/backends/lv2/Lv2EditorView_x11.cpp)
    set(NOTA_LV2_VIEW_LIBS X11::X11)
endif()
add_library(nota_plugins_lv2 STATIC
    src/backends/lv2/Lv2HostBackend.cpp
    src/backends/lv2/Lv2PluginInstance.cpp
    src/backends/lv2/Lv2Process.cpp
    src/backends/lv2/Lv2Editor.cpp
    ${NOTA_LV2_EDITOR_VIEW}
)
nota_apply_common_target_settings(nota_plugins_lv2)
nota_enable_strict_cxx(nota_plugins_lv2)
set_target_properties(nota_plugins_lv2 PROPERTIES
    POSITION_INDEPENDENT_CODE ON
    CXX_VISIBILITY_PRESET hidden
    VISIBILITY_INLINES_HIDDEN ON
)
target_compile_definitions(nota_plugins_lv2 PRIVATE NOTA_PLUGINS_EXPORTS)
target_include_directories(nota_plugins_lv2
    PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src"
)
target_link_libraries(nota_plugins_lv2 PRIVATE nota::plugin_contracts nota::core nota::dsp nota_lv2_model ${NOTA_LV2_VIEW_LIBS})

set(NOTA_PLUGINS_SOURCES
    src/PluginCatalogImpl.cpp
    src/PluginFormatRegistry.cpp
    src/PluginHostBackendRegistry.cpp
    src/PluginHostImpl.cpp
    src/PluginSystem.cpp
    src/hosting/PluginCommon.cpp
    src/hosting/EditorSnapshot.cpp
    src/hosting/EmbeddedEditor.cpp
    src/hosting/PluginEditorWindow.cpp
    src/hosting/SharedEditorGui.cpp
    src/hosting/PluginLoader.cpp
    src/hosting/PluginInstrument.cpp
    src/hosting/PluginEffect.cpp
    src/ara/AraArchive.cpp
    src/ara/AraClipPlayer.cpp
)
if(APPLE)
    list(APPEND NOTA_PLUGINS_SOURCES
        src/hosting/PluginHost_mac.mm
        src/hosting/PluginEditorWindow_mac.mm
        src/hosting/EditorSnapshot_mac.mm
    )
    set_source_files_properties(
        src/hosting/PluginHost_mac.mm
        src/hosting/PluginEditorWindow_mac.mm
        src/hosting/EditorSnapshot_mac.mm
        PROPERTIES
            COMPILE_OPTIONS "-Wno-old-style-cast;-Wno-unused-parameter"
    )
endif()

nota_add_shared_module(nota_plugins
    ALIAS plugins
    EXPORT_MACRO NOTA_PLUGINS
    EXPORT_NAMESPACES nota::plugins
    PUBLIC_HEADERS ${NOTA_PLUGINS_PUBLIC_HEADERS}
    SOURCES ${NOTA_PLUGINS_SOURCES}
)
target_compile_definitions(nota_plugins PRIVATE
    NOTA_HAS_LV2
    ${NOTA_HOST_JUCE_DEFS}
    $<TARGET_PROPERTY:juce::juce_audio_processors,INTERFACE_COMPILE_DEFINITIONS>
    $<TARGET_PROPERTY:juce::juce_gui_basics,INTERFACE_COMPILE_DEFINITIONS>
    $<TARGET_PROPERTY:juce::juce_gui_extra,INTERFACE_COMPILE_DEFINITIONS>
)
target_include_directories(nota_plugins SYSTEM PRIVATE
    $<TARGET_PROPERTY:juce::juce_audio_processors,INTERFACE_INCLUDE_DIRECTORIES>
    $<TARGET_PROPERTY:juce::juce_gui_basics,INTERFACE_INCLUDE_DIRECTORIES>
    $<TARGET_PROPERTY:juce::juce_gui_extra,INTERFACE_INCLUDE_DIRECTORIES>
)
target_link_libraries(nota_plugins
    PUBLIC
        nota::plugin_contracts
        nota::dsp
        nota::math
    PRIVATE
        nota::core
        nota_plugin_xml
        nota_plugins_discovery
        nota_plugins_juce
        nota_plugins_vst2
        nota_plugins_clap
        nota_plugins_lv2
)
if(APPLE)
    target_link_libraries(nota_plugins PRIVATE
        "-framework CoreAudioKit"
        "-framework AppKit"
        "-framework AudioToolbox"
        "-framework CoreFoundation"
        "-framework CoreGraphics"
    )
endif()

# --- Deterministic VST3/AU/VST2/CLAP render test fixtures --------------------
option(NOTA_BUILD_RENDER_PROBE "Build the hosted render-pool test plugin" ON)
if(NOTA_BUILD_RENDER_PROBE)
    set(NOTA_RENDER_PROBE_FORMATS VST3)
    if(APPLE)
        list(APPEND NOTA_RENDER_PROBE_FORMATS AU)
    endif()
    juce_add_plugin(nota-render-probe
        COMPANY_NAME Nota
        PLUGIN_MANUFACTURER_CODE Nota
        PLUGIN_CODE Nrpr
        PRODUCT_NAME "Nota Render Probe"
        FORMATS ${NOTA_RENDER_PROBE_FORMATS}
        IS_SYNTH TRUE
        NEEDS_MIDI_INPUT TRUE
        COPY_PLUGIN_AFTER_BUILD FALSE
        VST3_AUTO_MANIFEST FALSE)
    target_sources(nota-render-probe PRIVATE tests/RenderProbe.cpp)
    target_include_directories(nota-render-probe PRIVATE $<TARGET_PROPERTY:nota::math,INTERFACE_INCLUDE_DIRECTORIES>)
    target_link_libraries(nota-render-probe PRIVATE juce::juce_audio_processors
        juce::juce_recommended_config_flags)
    target_compile_definitions(nota-render-probe PRIVATE JUCE_USE_CURL=0
        JUCE_WEB_BROWSER=0 JUCE_VST3_CAN_REPLACE_VST2=0)
    if(TARGET nota-render-probe_VST3)
        add_custom_command(TARGET nota-render-probe_VST3 POST_BUILD
            COMMAND ${CMAKE_COMMAND} -E make_directory "${CMAKE_BINARY_DIR}/nota-render-probe_artefacts/$<CONFIG>"
            COMMAND ${CMAKE_COMMAND} -E remove_directory "${CMAKE_BINARY_DIR}/nota-render-probe_artefacts/$<CONFIG>/VST3"
            COMMAND ${CMAKE_COMMAND} -E copy_directory
                "${CMAKE_CURRENT_BINARY_DIR}/nota-render-probe_artefacts/$<CONFIG>/VST3"
                "${CMAKE_BINARY_DIR}/nota-render-probe_artefacts/$<CONFIG>/VST3"
        )
    endif()
    if(APPLE AND TARGET nota-render-probe_AU)
        add_custom_command(TARGET nota-render-probe_AU POST_BUILD
            COMMAND ${CMAKE_COMMAND} -E make_directory "${CMAKE_BINARY_DIR}/nota-render-probe_artefacts/$<CONFIG>"
            COMMAND ${CMAKE_COMMAND} -E remove_directory "${CMAKE_BINARY_DIR}/nota-render-probe_artefacts/$<CONFIG>/AU"
            COMMAND ${CMAKE_COMMAND} -E copy_directory
                "${CMAKE_CURRENT_BINARY_DIR}/nota-render-probe_artefacts/$<CONFIG>/AU"
                "${CMAKE_BINARY_DIR}/nota-render-probe_artefacts/$<CONFIG>/AU"
        )
    endif()

    # ARA 2 test probe (specs/155).
    juce_add_plugin(nota-ara-probe
        COMPANY_NAME Nota
        PLUGIN_MANUFACTURER_CODE Nota
        PLUGIN_CODE Narp
        PRODUCT_NAME "Nota ARA Probe"
        FORMATS VST3
        IS_SYNTH FALSE
        IS_ARA_EFFECT TRUE
        ARA_ANALYSIS_TYPES kARAContentTypeNotes
        ARA_TRANSFORMATION_FLAGS kARAPlaybackTransformationTimestretch
        COPY_PLUGIN_AFTER_BUILD FALSE
        VST3_AUTO_MANIFEST FALSE)
    target_sources(nota-ara-probe PRIVATE tests/AraProbe.cpp)
    target_link_libraries(nota-ara-probe PRIVATE
        juce::juce_audio_formats juce::juce_audio_processors juce::juce_recommended_config_flags)
    target_compile_definitions(nota-ara-probe PRIVATE JUCE_USE_CURL=0 JUCE_WEB_BROWSER=0 JUCE_VST3_CAN_REPLACE_VST2=0)
    if(TARGET nota-ara-probe_VST3)
        add_custom_command(TARGET nota-ara-probe_VST3 POST_BUILD
            COMMAND ${CMAKE_COMMAND} -E make_directory "${CMAKE_BINARY_DIR}/nota-ara-probe_artefacts/$<CONFIG>"
            COMMAND ${CMAKE_COMMAND} -E remove_directory "${CMAKE_BINARY_DIR}/nota-ara-probe_artefacts/$<CONFIG>/VST3"
            COMMAND ${CMAKE_COMMAND} -E copy_directory
                "${CMAKE_CURRENT_BINARY_DIR}/nota-ara-probe_artefacts/$<CONFIG>/VST3"
                "${CMAKE_BINARY_DIR}/nota-ara-probe_artefacts/$<CONFIG>/VST3"
        )
    endif()

    # Clean-room VST2 test probe (zero JUCE, built directly on Xaymar/vst2sdk v0.4.0).
    add_library(nota-vst2-probe MODULE tests/Vst2Probe.cpp)
    nota_apply_common_target_settings(nota-vst2-probe)
    nota_enable_strict_cxx(nota-vst2-probe)
    target_include_directories(nota-vst2-probe PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/src"
        $<TARGET_PROPERTY:nota::math,INTERFACE_INCLUDE_DIRECTORIES>
    )
    target_include_directories(nota-vst2-probe SYSTEM PRIVATE
        "${vst2sdk_SOURCE_DIR}/include"
    )
    set_target_properties(nota-vst2-probe PROPERTIES
        PREFIX ""
        OUTPUT_NAME "nota-vst2-probe"
    )
    if(APPLE)
        set_target_properties(nota-vst2-probe PROPERTIES
            BUNDLE TRUE
            BUNDLE_EXTENSION "vst"
            MACOSX_BUNDLE_BUNDLE_NAME "Nota VST2 Probe"
            MACOSX_BUNDLE_GUI_IDENTIFIER "com.nota.vst2probe"
            MACOSX_BUNDLE_BUNDLE_VERSION "1.0.0"
            MACOSX_BUNDLE_SHORT_VERSION_STRING "1.0.0"
        )
    endif()
    set(_vst2_probe_out "${CMAKE_BINARY_DIR}/nota-vst2-probe_artefacts/$<CONFIG>/VST2")
    if(APPLE)
        add_custom_command(TARGET nota-vst2-probe POST_BUILD
            COMMAND ${CMAKE_COMMAND} -E make_directory "${_vst2_probe_out}"
            COMMAND ${CMAKE_COMMAND} -E rm -rf "${_vst2_probe_out}/$<TARGET_BUNDLE_DIR_NAME:nota-vst2-probe>"
            COMMAND ${CMAKE_COMMAND} -E copy_directory
                "$<TARGET_BUNDLE_DIR:nota-vst2-probe>"
                "${_vst2_probe_out}/$<TARGET_BUNDLE_DIR_NAME:nota-vst2-probe>"
        )
    else()
        add_custom_command(TARGET nota-vst2-probe POST_BUILD
            COMMAND ${CMAKE_COMMAND} -E make_directory "${_vst2_probe_out}"
            COMMAND ${CMAKE_COMMAND} -E rm -f "${_vst2_probe_out}/$<TARGET_FILE_NAME:nota-vst2-probe>"
            COMMAND ${CMAKE_COMMAND} -E copy_if_different
                "$<TARGET_FILE:nota-vst2-probe>"
                "${_vst2_probe_out}/$<TARGET_FILE_NAME:nota-vst2-probe>"
        )
    endif()

    add_library(nota-clap-probe MODULE tests/ClapProbe.cpp)
    nota_apply_common_target_settings(nota-clap-probe)
    nota_enable_strict_cxx(nota-clap-probe)
    target_link_libraries(nota-clap-probe PRIVATE nota_clap_headers)
    set_target_properties(nota-clap-probe PROPERTIES
        PREFIX ""
        LIBRARY_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/nota-clap-probe_artefacts/$<CONFIG>/CLAP"
    )
    if(APPLE)
        set_target_properties(nota-clap-probe PROPERTIES BUNDLE TRUE BUNDLE_EXTENSION clap
            MACOSX_BUNDLE_GUI_IDENTIFIER "com.nota.clapprobe")
    else()
        set_target_properties(nota-clap-probe PROPERTIES SUFFIX ".clap")
    endif()
endif()
