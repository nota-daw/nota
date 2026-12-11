# SPDX-License-Identifier: AGPL-3.0-only

# header checks

set(_header_check_dir "${CMAKE_CURRENT_BINARY_DIR}/header_checks")
file(MAKE_DIRECTORY "${_header_check_dir}")

set(_header_targets "")
foreach(_spec IN LISTS NOTA_PUBLIC_HEADER_SPECS)
    string(REPLACE "|" ";" _parts "${_spec}")
    list(GET _parts 0 _tgt)
    list(GET _parts 1 _inc_root)
    list(GET _parts 2 _abs_hdr)

    if(NOT TARGET "${_tgt}")
        continue()
    endif()

    file(RELATIVE_PATH _rel_hdr "${_inc_root}" "${_abs_hdr}")
    string(MAKE_C_IDENTIFIER "${_tgt}_${_rel_hdr}" _id)
    set(_gen_cpp "${_header_check_dir}/${_id}.cpp")
    file(WRITE "${_gen_cpp}" "// Generated standalone public-header compile check\n#include \"${_rel_hdr}\"\n")

    list(APPEND "_hdr_srcs_${_tgt}" "${_gen_cpp}")
    list(APPEND _header_targets "${_tgt}")
endforeach()

list(REMOVE_DUPLICATES _header_targets)

set(_header_main "${_header_check_dir}/main.cpp")
file(WRITE "${_header_main}" "// Generated standalone header check entry point\nint main() { return 0; }\n")

set(_header_objs "")
foreach(_tgt IN LISTS _header_targets)
    set(_obj_tgt "nota_header_check_${_tgt}")
    add_library(${_obj_tgt} OBJECT ${_hdr_srcs_${_tgt}})
    nota_apply_common_target_settings(${_obj_tgt})
    nota_enable_strict_cxx(${_obj_tgt})
    target_link_libraries(${_obj_tgt} PRIVATE ${_tgt})
    list(APPEND _header_objs "$<TARGET_OBJECTS:${_obj_tgt}>")
endforeach()

add_executable(test_headers_compile "${_header_main}" ${_header_objs})
nota_apply_common_target_settings(test_headers_compile)
nota_enable_strict_cxx(test_headers_compile)
add_test(NAME headers_compile COMMAND test_headers_compile)

if(NOTA_BUILD_RENDER_PROBE)
    set(_test_vst2_probe_dir "${CMAKE_BINARY_DIR}/nota-vst2-probe_artefacts/$<CONFIG>/VST2")
    set(_test_vst3_probe_dir "${CMAKE_BINARY_DIR}/nota-render-probe_artefacts/$<CONFIG>/VST3")

    foreach(_probe_test IN ITEMS
    catch2_test_core
    catch2_test_pluginscanner
    catch2_test_pluginscanner_vst2
    catch2_test_pluginscanner_vst3
    catch2_test_pluginscanner_clap
    catch2_test_pluginhost_clap
    catch2_test_pluginhost_vst2
    catch2_test_pluginhost_vst3)
        if(TARGET ${_probe_test})
            target_compile_definitions(${_probe_test} PRIVATE
            NOTA_TEST_SCANWORKER="$<TARGET_FILE:nota-scanworker>"
            NOTA_TEST_VST2_PROBE_DIR="${_test_vst2_probe_dir}"
            NOTA_TEST_VST3_PROBE_DIR="${_test_vst3_probe_dir}"
        )
            if(TARGET nota-vst2-probe)
                add_dependencies(${_probe_test} nota-vst2-probe)
            endif()
        endif()
    endforeach()
    if(TARGET catch2_test_pluginscanner AND TARGET nota-scanworker)
        add_dependencies(catch2_test_pluginscanner nota-scanworker)
    endif()
endif()
