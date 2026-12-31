# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

set(_scanner_libs nota::pluginscanner nota::dsp nota::core)

nota_add_catch2_test(catch2_test_pluginscanner
    PREFIX
        pluginscanner
    SOURCE
        test_pluginscanner.cpp
    LIBRARIES
        ${_scanner_libs})

nota_add_catch2_test(catch2_test_pluginscanner_clap
    PREFIX
        pluginscanner_clap
    SOURCE
        test_pluginscanner_clap.cpp
    LIBRARIES
        ${_scanner_libs})

nota_add_catch2_test(catch2_test_pluginscanner_vst3
    PREFIX
        pluginscanner_vst3
    SOURCE
        test_pluginscanner_vst3.cpp
    LIBRARIES
        ${_scanner_libs})
nota_add_catch2_test(catch2_test_pluginscanner_vst2
    PREFIX
        pluginscanner_vst2
    SOURCE
        test_pluginscanner_vst2.cpp
    LIBRARIES
        ${_scanner_libs})

if(NOTA_BUILD_RENDER_PROBE)
    set(_test_vst2_probe_dir "${CMAKE_BINARY_DIR}/nota-vst2-probe_artefacts/$<CONFIG>/VST2")
    target_compile_definitions(catch2_test_pluginscanner_vst2 PRIVATE
    NOTA_TEST_SCANWORKER="$<TARGET_FILE:nota-scanworker>"
    NOTA_TEST_VST2_PROBE_DIR="${_test_vst2_probe_dir}"
)
    add_dependencies(catch2_test_pluginscanner_vst2 nota-scanworker)
endif()

if(NOTA_BUILD_RENDER_PROBE)
    add_dependencies(catch2_test_pluginscanner_clap nota-clap-probe nota-scanworker)
    target_compile_definitions(catch2_test_pluginscanner_clap PRIVATE
        NOTA_TEST_SCANWORKER="$<TARGET_FILE:nota-scanworker>"
        NOTA_TEST_CLAP_DIR="${CMAKE_BINARY_DIR}/nota-clap-probe_artefacts/$<CONFIG>/CLAP"
    )

    nota_add_catch2_test(catch2_test_pluginscanner_clap_nojuce
        PREFIX
            pluginscanner_clap_nojuce
        SOURCE
            test_pluginscanner_clap_nojuce.cpp
            "${CMAKE_SOURCE_DIR}/modules/plugins/src/PluginFormatRegistry.cpp"
        LIBRARIES
            nota_plugins_discovery nota_probe_clap nota::plugin_contracts nota::dsp nota::core nota_clap_headers)
    add_dependencies(catch2_test_pluginscanner_clap_nojuce nota-clap-probe)
    target_include_directories(catch2_test_pluginscanner_clap_nojuce PRIVATE
        "${CMAKE_SOURCE_DIR}/modules/plugins/src"
        "${CMAKE_SOURCE_DIR}/modules/pluginscanner/include"
        "${CMAKE_SOURCE_DIR}/modules/pluginscanner/src"
    )
    target_compile_definitions(catch2_test_pluginscanner_clap_nojuce PRIVATE
        NOTA_PLUGINS_EXPORTS NOTA_PLUGINSCANNER_EXPORTS
        NOTA_TEST_CLAP_DIR="${CMAKE_BINARY_DIR}/nota-clap-probe_artefacts/$<CONFIG>/CLAP"
    )
endif()
