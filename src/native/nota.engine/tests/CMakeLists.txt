# SPDX-License-Identifier: AGPL-3.0-only

include(CTest)
list(APPEND CMAKE_MODULE_PATH "${Catch2_SOURCE_DIR}/extras")
include(Catch)

# helper to create target and add them to TEST_TARGETS list
function(nota_add_catch2_test TARGET)
    cmake_parse_arguments(ARG "" "PREFIX" "SOURCE;LIBRARIES" ${ARGN})

    add_executable(${TARGET} ${ARG_SOURCE})
    nota_apply_common_target_settings(${TARGET})
    nota_enable_strict_cxx(${TARGET})
    target_link_libraries(${TARGET} PRIVATE ${ARG_LIBRARIES} Catch2::Catch2WithMain)
    catch_discover_tests(${TARGET} TEST_PREFIX "${ARG_PREFIX}.")
    set_property(GLOBAL APPEND PROPERTY TEST_TARGETS ${TARGET})
endfunction()

add_subdirectory("core")
add_subdirectory("math")
add_subdirectory("media")
add_subdirectory("io")
add_subdirectory("dsp")
add_subdirectory("engine_cpp")
add_subdirectory("devices")
add_subdirectory("meter_map")
add_subdirectory("c_abi")
add_subdirectory("pluginscanner")
add_subdirectory("pluginhost")

get_property(TEST_TARGETS GLOBAL PROPERTY TEST_TARGETS)
add_custom_target(run_tests ALL
    COMMAND ${CMAKE_CTEST_COMMAND} --output-on-failure
    WORKING_DIRECTORY ${CMAKE_BINARY_DIR})
# DEPENDS in add_custom_target orders files, not targets: Ninja resolves the names anyway, the
# Visual Studio generator doesn't and runs the tests before they are built (#1404).
add_dependencies(run_tests ${TEST_TARGETS})

include("headers_check.cmake")
add_dependencies(run_tests test_headers_compile)
