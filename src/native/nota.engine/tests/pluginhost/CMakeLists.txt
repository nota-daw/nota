# SPDX-License-Identifier: AGPL-3.0-only

set(_pluginhost_libs nota::pluginhost nota::dsp nota::math nota::core)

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
        "${CMAKE_SOURCE_DIR}/modules/pluginhost/src/ara/AraArchive.cpp"
    LIBRARIES
        nota::core)
target_include_directories(catch2_test_ara_archive PRIVATE "${CMAKE_SOURCE_DIR}/modules/pluginhost/src")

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
            nota_pluginhost_clap nota::dsp nota::core nota_clap_headers)
    add_dependencies(catch2_test_pluginhost_clap_nojuce nota-clap-probe)
    target_include_directories(catch2_test_pluginhost_clap_nojuce PRIVATE
        "${CMAKE_SOURCE_DIR}/modules/pluginhost/include"
        "${CMAKE_SOURCE_DIR}/modules/pluginhost/src"
    )
    target_compile_definitions(catch2_test_pluginhost_clap_nojuce PRIVATE
        NOTA_PLUGINHOST_EXPORTS
        NOTA_TEST_CLAP_DIR="${CMAKE_BINARY_DIR}/nota-clap-probe_artefacts/$<CONFIG>/CLAP"
    )
endif()
