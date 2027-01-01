# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

if(NOTA_BUILD_C_ABI)
    nota_add_catch2_test(catch2_test_c_abi
        PREFIX
            c_abi
        SOURCE
            test_c_abi.cpp
            test_modulation.cpp
        LIBRARIES
            nota::c_abi)
    target_include_directories(catch2_test_c_abi
        PRIVATE $<TARGET_PROPERTY:nota::math,INTERFACE_INCLUDE_DIRECTORIES>)
endif()

if(NOTA_BUILD_C_ABI AND TARGET nota-clap-probe)
    add_dependencies(catch2_test_c_abi nota-clap-probe nota-scanworker)
    target_compile_definitions(catch2_test_c_abi PRIVATE
        NOTA_TEST_SCANWORKER="$<TARGET_FILE:nota-scanworker>"
        NOTA_TEST_CLAP_DIR="${CMAKE_BINARY_DIR}/nota-clap-probe_artefacts/$<CONFIG>/CLAP")
endif()
