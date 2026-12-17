# SPDX-License-Identifier: AGPL-3.0-only

if(NOTA_BUILD_C_ABI)
    nota_add_catch2_test(catch2_test_c_abi
        PREFIX
            c_abi
        SOURCE
            test_c_abi.cpp
        LIBRARIES
            nota::c_abi)
    target_include_directories(catch2_test_c_abi
        PRIVATE $<TARGET_PROPERTY:nota::math,INTERFACE_INCLUDE_DIRECTORIES>)
endif()
