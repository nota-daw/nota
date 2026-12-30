# SPDX-License-Identifier: AGPL-3.0-only
# Nota in-process plugin hosting module: public backend API, JUCE VST3/AU backend,
# native clean-room VST2 backend (Xaymar/vst2sdk), background loader & editors. Never depends on pluginscanner.

set(NOTA_PLUGINHOST_PUBLIC_HEADERS
    include/nota/pluginhost/Export.h
    include/nota/pluginhost/IHostedPluginInstance.h
    include/nota/pluginhost/IPluginHostBackend.h
    include/nota/pluginhost/PluginHostBackendRegistry.h
    include/nota/pluginhost/PluginHostImpl.h
    include/nota/pluginhost/PluginHostModule.h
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

# Private JUCE backend compilation unit holder so third-party JUCE sources build without Nota's
# strict -Werror flags while our own hosting C++ sources remain strictly checked.
add_library(nota_pluginhost_juce STATIC
    src/backends/juce/JuceHostBackend.cpp
    src/hosting/NotaPlayHead.cpp
    src/ara/AraDocument.cpp
)
nota_apply_common_target_settings(nota_pluginhost_juce)
set_target_properties(nota_pluginhost_juce PROPERTIES POSITION_INDEPENDENT_CODE ON)
target_compile_definitions(nota_pluginhost_juce PRIVATE ${NOTA_HOST_JUCE_DEFS})
target_include_directories(nota_pluginhost_juce
    PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src"
)
target_link_libraries(nota_pluginhost_juce
    PRIVATE
        nota::core
        nota::dsp
        juce::juce_audio_processors
        juce::juce_gui_basics
        juce::juce_gui_extra
        juce::juce_recommended_config_flags
)
if(APPLE)
    target_link_libraries(nota_pluginhost_juce PRIVATE "-framework CoreAudioKit")
endif()
if(NOTA_ENABLE_SANITIZERS)
    if(MSVC)
        target_compile_options(nota_pluginhost_juce PRIVATE /fsanitize=address)
    elseif(CMAKE_CXX_COMPILER_ID MATCHES "Clang|GNU")
        target_compile_options(nota_pluginhost_juce PRIVATE -fsanitize=address,undefined -fno-omit-frame-pointer)
    endif()
endif()
if(NOT MSVC)
    set_source_files_properties(src/backends/juce/JuceHostBackend.cpp src/hosting/NotaPlayHead.cpp
        src/ara/AraDocument.cpp PROPERTIES
        COMPILE_OPTIONS "-Wall;-Wextra;-Wshadow;-Wnon-virtual-dtor;-Woverloaded-virtual;-Wnull-dereference;-Wformat=2;$<$<BOOL:${NOTA_STRICT_WARNINGS_AS_ERRORS}>:-Werror>")
endif()

# Private JUCE-free VST2 backend built over clean-room Xaymar/vst2sdk v0.4.0.
add_library(nota_pluginhost_vst2 STATIC
    src/backends/vst2/Vst2HostBackend.cpp
    src/backends/vst2/Vst2PluginInstance.cpp
    src/backends/vst2/Vst2StateCodec.cpp
)
nota_apply_common_target_settings(nota_pluginhost_vst2)
nota_enable_strict_cxx(nota_pluginhost_vst2)
set_target_properties(nota_pluginhost_vst2 PROPERTIES POSITION_INDEPENDENT_CODE ON)
target_include_directories(nota_pluginhost_vst2
    PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src"
)
target_include_directories(nota_pluginhost_vst2 SYSTEM PRIVATE
    "${vst2sdk_SOURCE_DIR}/include"
)
target_link_libraries(nota_pluginhost_vst2
    PRIVATE
        nota::core
        nota::dsp
)

set(NOTA_PLUGINHOST_SOURCES
    src/PluginHostBackendRegistry.cpp
    src/PluginHostImpl.cpp
    src/PluginHostModule.cpp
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
    list(APPEND NOTA_PLUGINHOST_SOURCES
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

add_library(nota_pluginhost_clap STATIC
    src/backends/clap/ClapHostBackend.cpp
    src/backends/clap/ClapPluginInstance.cpp
    src/backends/clap/ClapHostExtensions.cpp
    src/backends/clap/ClapParams.cpp
    src/backends/clap/ClapProcess.cpp
    src/backends/clap/ClapState.cpp
    src/backends/clap/ClapEditor.cpp
)
if(APPLE)
    target_sources(nota_pluginhost_clap PRIVATE src/backends/clap/ClapEditor_mac.mm)
    set_source_files_properties(src/backends/clap/ClapEditor_mac.mm PROPERTIES COMPILE_OPTIONS "-fobjc-arc")
    target_link_libraries(nota_pluginhost_clap PRIVATE "-framework AppKit")
elseif(WIN32)
    target_sources(nota_pluginhost_clap PRIVATE src/backends/clap/ClapEditor_win.cpp)
    target_link_libraries(nota_pluginhost_clap PRIVATE user32)
else()
    find_package(X11 REQUIRED)
    target_sources(nota_pluginhost_clap PRIVATE src/backends/clap/ClapEditor_linux.cpp)
    target_link_libraries(nota_pluginhost_clap PRIVATE X11::X11)
endif()
nota_apply_common_target_settings(nota_pluginhost_clap)
nota_enable_strict_cxx(nota_pluginhost_clap)
set_target_properties(nota_pluginhost_clap PROPERTIES
    POSITION_INDEPENDENT_CODE ON
    CXX_VISIBILITY_PRESET hidden
    VISIBILITY_INLINES_HIDDEN ON
)
target_include_directories(nota_pluginhost_clap PRIVATE
    "${CMAKE_CURRENT_SOURCE_DIR}/include"
    "${CMAKE_CURRENT_SOURCE_DIR}/src"
)
target_compile_definitions(nota_pluginhost_clap PRIVATE NOTA_PLUGINHOST_EXPORTS)
target_link_libraries(nota_pluginhost_clap PRIVATE nota::core nota::dsp nota_clap_headers)

nota_add_shared_module(nota_pluginhost
    ALIAS         pluginhost
    OUTPUT_NAME   nota_pluginhost
    EXPORT_MACRO  NOTA_PLUGINHOST
    PUBLIC_HEADERS ${NOTA_PLUGINHOST_PUBLIC_HEADERS}
    SOURCES        ${NOTA_PLUGINHOST_SOURCES}
)

target_compile_definitions(nota_pluginhost PRIVATE
    ${NOTA_HOST_JUCE_DEFS}
    $<TARGET_PROPERTY:juce::juce_audio_processors,INTERFACE_COMPILE_DEFINITIONS>
    $<TARGET_PROPERTY:juce::juce_gui_basics,INTERFACE_COMPILE_DEFINITIONS>
    $<TARGET_PROPERTY:juce::juce_gui_extra,INTERFACE_COMPILE_DEFINITIONS>
)

target_include_directories(nota_pluginhost SYSTEM PRIVATE
    $<TARGET_PROPERTY:juce::juce_audio_processors,INTERFACE_INCLUDE_DIRECTORIES>
    $<TARGET_PROPERTY:juce::juce_gui_basics,INTERFACE_INCLUDE_DIRECTORIES>
    $<TARGET_PROPERTY:juce::juce_gui_extra,INTERFACE_INCLUDE_DIRECTORIES>
)

target_link_libraries(nota_pluginhost
    PUBLIC
        nota::dsp
        nota::math
    PRIVATE
        nota::core
        nota_pluginhost_juce
        nota_pluginhost_vst2
        nota_pluginhost_clap
)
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
add_library(nota_pluginhost_lv2 STATIC
    src/backends/lv2/Lv2HostBackend.cpp
    src/backends/lv2/Lv2PluginInstance.cpp
    src/backends/lv2/Lv2Process.cpp
    src/backends/lv2/Lv2Editor.cpp
    ${NOTA_LV2_EDITOR_VIEW}
)
nota_apply_common_target_settings(nota_pluginhost_lv2)
nota_enable_strict_cxx(nota_pluginhost_lv2)
set_target_properties(nota_pluginhost_lv2 PROPERTIES
    POSITION_INDEPENDENT_CODE ON
    CXX_VISIBILITY_PRESET hidden
    VISIBILITY_INLINES_HIDDEN ON
)
target_include_directories(nota_pluginhost_lv2 PRIVATE
    "${CMAKE_CURRENT_SOURCE_DIR}/include"
    "${CMAKE_CURRENT_SOURCE_DIR}/src"
    "${CMAKE_CURRENT_SOURCE_DIR}/../lv2shared"
)
target_compile_definitions(nota_pluginhost_lv2 PRIVATE NOTA_PLUGINHOST_EXPORTS)
target_link_libraries(nota_pluginhost_lv2 PRIVATE nota::core nota::dsp nota_lilv ${NOTA_LV2_VIEW_LIBS})
target_link_libraries(nota_pluginhost PRIVATE nota_pluginhost_lv2)
target_compile_definitions(nota_pluginhost PRIVATE NOTA_HAS_LV2)

if(APPLE)
    target_link_libraries(nota_pluginhost PRIVATE
        "-framework CoreAudioKit"
        "-framework AppKit"
        "-framework AudioToolbox"
        "-framework CoreFoundation"
        "-framework CoreGraphics"
    )
endif()

# --- Deterministic VST3/AU/VST2 render test fixtures -------------------------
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
endif()

if(NOTA_BUILD_RENDER_PROBE)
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
