# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

set(_pluginhost_libs nota::plugins nota::dsp nota::math nota::core)

nota_add_catch2_test(catch2_test_pluginhost
    PREFIX
        pluginhost
    SOURCE
        test_pluginhost.cpp
    LIBRARIES
        ${_pluginhost_libs})

if(APPLE)
    target_link_libraries(catch2_test_pluginhost PRIVATE "-framework AudioToolbox" "-framework CoreFoundation")
endif()

nota_add_catch2_test(catch2_test_pluginhost_clap
    PREFIX
        pluginhost_clap
    SOURCE
        test_pluginhost_clap.cpp
    LIBRARIES
        ${_pluginhost_libs} nota::devices)

# Built in: the module keeps the format to itself.
nota_add_catch2_test(catch2_test_ara_archive
    PREFIX
        ara_archive
    SOURCE
        test_ara_archive.cpp
        "${CMAKE_SOURCE_DIR}/modules/plugins/src/ara/AraArchive.cpp"
    LIBRARIES
        nota::core)
target_include_directories(catch2_test_ara_archive PRIVATE "${CMAKE_SOURCE_DIR}/modules/plugins/src")

nota_add_catch2_test(catch2_test_pluginhost_vst2
    PREFIX
        pluginhost_vst2
    SOURCE
        test_pluginhost_vst2.cpp
    LIBRARIES
        ${_pluginhost_libs})

# X11 is needed by the native editor attach/detach checks (hasDesktopDisplay and X11 verification).
if(CMAKE_SYSTEM_NAME MATCHES "^(Linux|FreeBSD)$")
    find_package(X11 REQUIRED)
    target_link_libraries(catch2_test_pluginhost_clap PRIVATE X11::X11)
    target_link_libraries(catch2_test_pluginhost_vst2 PRIVATE X11::X11)
endif()

set(_test_vst2_probe_dir "${CMAKE_BINARY_DIR}/nota-vst2-probe_artefacts/$<CONFIG>/VST2")
target_compile_definitions(catch2_test_pluginhost_vst2 PRIVATE
    NOTA_TEST_VST2_PROBE_DIR="${_test_vst2_probe_dir}"
)

if(NOTA_BUILD_RENDER_PROBE)
    add_dependencies(catch2_test_pluginhost_clap nota-clap-probe)
    target_compile_definitions(catch2_test_pluginhost_clap PRIVATE
        NOTA_TEST_CLAP_DIR="${CMAKE_BINARY_DIR}/nota-clap-probe_artefacts/$<CONFIG>/CLAP"
    )

    nota_add_catch2_test(catch2_test_pluginhost_clap_nojuce
        PREFIX
            pluginhost_clap_nojuce
        SOURCE
            test_pluginhost_clap_nojuce.cpp
        LIBRARIES
            nota_plugins_clap nota::plugin_contracts nota::dsp nota::core nota_clap_headers)
    add_dependencies(catch2_test_pluginhost_clap_nojuce nota-clap-probe)
    target_include_directories(catch2_test_pluginhost_clap_nojuce PRIVATE
        "${CMAKE_SOURCE_DIR}/modules/plugins/include"
        "${CMAKE_SOURCE_DIR}/modules/plugins/src"
    )
    target_compile_definitions(catch2_test_pluginhost_clap_nojuce PRIVATE
        NOTA_PLUGINS_EXPORTS
        NOTA_TEST_CLAP_DIR="${CMAKE_BINARY_DIR}/nota-clap-probe_artefacts/$<CONFIG>/CLAP"
    )
endif()

if(APPLE)
    set(NOTA_LV2_PLATFORM mac.mm)
    set(NOTA_LV2_UI_CLASS CocoaUI)
    set(NOTA_LV2_TEST_LIBS "-framework AppKit")
    set_source_files_properties(Lv2ProbeUi_mac.mm Lv2TestWindow_mac.mm PROPERTIES COMPILE_OPTIONS "-fobjc-arc")
elseif(WIN32)
    set(NOTA_LV2_PLATFORM win.cpp)
    set(NOTA_LV2_UI_CLASS WindowsUI)
    set(NOTA_LV2_TEST_LIBS user32)
else()
    set(NOTA_LV2_PLATFORM x11.cpp)
    set(NOTA_LV2_UI_CLASS X11UI)
    set(NOTA_LV2_TEST_LIBS X11::X11)
endif()
configure_file(fixtures/lv2/manifest.ttl.in lv2-fixture/manifest.ttl @ONLY)
set(NOTA_LV2_PROBE_DIR "${CMAKE_BINARY_DIR}/nota-lv2-probe/$<CONFIG>")
add_library(nota-lv2-probe MODULE Lv2Probe.cpp Lv2ProbeUi_${NOTA_LV2_PLATFORM})
nota_apply_common_target_settings(nota-lv2-probe)
target_link_libraries(nota-lv2-probe PRIVATE nota_lv2_headers ${NOTA_LV2_TEST_LIBS})
set_target_properties(nota-lv2-probe PROPERTIES
    PREFIX "" OUTPUT_NAME probe
    LIBRARY_OUTPUT_DIRECTORY "${NOTA_LV2_PROBE_DIR}/nota-probe.lv2"
    # A changed description is copied with the next link.
    LINK_DEPENDS "${CMAKE_CURRENT_BINARY_DIR}/lv2-fixture/manifest.ttl;${CMAKE_CURRENT_SOURCE_DIR}/fixtures/lv2/probe.ttl")
add_custom_command(TARGET nota-lv2-probe POST_BUILD COMMAND ${CMAKE_COMMAND} -E copy_if_different
    "${CMAKE_CURRENT_BINARY_DIR}/lv2-fixture/manifest.ttl" "${CMAKE_CURRENT_SOURCE_DIR}/fixtures/lv2/probe.ttl"
    "$<TARGET_FILE_DIR:nota-lv2-probe>")

nota_add_catch2_test(catch2_test_pluginhost_lv2
    PREFIX
        pluginhost_lv2
    SOURCE
        test_pluginhost_lv2.cpp
        "${CMAKE_SOURCE_DIR}/modules/pluginscanner/src/OutOfProcessScanner.cpp"
        "${CMAKE_SOURCE_DIR}/modules/pluginscanner/src/wire/ScanWireCodec.cpp"
        Lv2TestWindow_${NOTA_LV2_PLATFORM}
    LIBRARIES
        nota_plugins_lv2 nota_plugins_discovery nota_plugin_xml nota::dsp nota::core ${NOTA_LV2_TEST_LIBS})
add_dependencies(catch2_test_pluginhost_lv2 nota-lv2-probe nota-scanworker)
target_include_directories(catch2_test_pluginhost_lv2 PRIVATE
    "${CMAKE_SOURCE_DIR}/modules/plugins/include"
    "${CMAKE_SOURCE_DIR}/modules/plugins/src"
    "${CMAKE_SOURCE_DIR}/modules/pluginscanner/include"
    "${CMAKE_SOURCE_DIR}/modules/pluginscanner/src")
target_compile_definitions(catch2_test_pluginhost_lv2 PRIVATE
    NOTA_PLUGINS_EXPORTS NOTA_PLUGINSCANNER_EXPORTS
    NOTA_TEST_SCANWORKER="$<TARGET_FILE:nota-scanworker>"
    NOTA_TEST_LV2_DIR="${NOTA_LV2_PROBE_DIR}")
