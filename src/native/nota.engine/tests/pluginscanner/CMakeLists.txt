# SPDX-License-Identifier: AGPL-3.0-only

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
