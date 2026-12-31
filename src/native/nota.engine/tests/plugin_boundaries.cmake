# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

# Traverse direct, static/private and interface links. Build-order dependencies
# (e.g. on a test fixture) deliberately do not participate.
function(nota_check_plugin_links root forbidden)
    set(pending "${root}")
    set(visited "")
    while(pending)
        list(POP_FRONT pending item)
        get_target_property(target "${item}" NAME)
        if(target IN_LIST visited)
            continue()
        endif()
        list(APPEND visited "${target}")
        if(target MATCHES "${forbidden}")
            message(FATAL_ERROR "${root} must not link ${target}")
        endif()
        foreach(property LINK_LIBRARIES INTERFACE_LINK_LIBRARIES)
            get_target_property(edges "${target}" "${property}")
            foreach(edge IN LISTS edges)
                # Resolve aliases and names inside LINK_ONLY and conditional expressions.
                string(REGEX MATCHALL "nota(::|_|-)[A-Za-z0-9_-]+" names "${edge}")
                foreach(name IN LISTS names)
                    if(TARGET "${name}")
                        list(APPEND pending "${name}")
                    endif()
                endforeach()
            endforeach()
        endforeach()
    endwhile()
endfunction()

if(CMAKE_SOURCE_DIR STREQUAL CMAKE_CURRENT_SOURCE_DIR)
    add_library(nota_probe_bad INTERFACE)
    add_library(nota_fake_scanner INTERFACE)
    if(EDGE STREQUAL "direct")
        target_link_libraries(nota_fake_scanner INTERFACE nota_probe_bad)
    elseif(EDGE STREQUAL "static")
        add_library(nota_indirect STATIC IMPORTED)
        set_property(TARGET nota_indirect PROPERTY INTERFACE_LINK_LIBRARIES "$<LINK_ONLY:nota_probe_bad>")
        target_link_libraries(nota_fake_scanner INTERFACE nota_indirect)
    else()
        add_library(nota_indirect INTERFACE)
        target_link_libraries(nota_indirect INTERFACE nota_probe_bad)
        target_link_libraries(nota_fake_scanner INTERFACE nota_indirect)
    endif()
    nota_check_plugin_links(nota_fake_scanner "^nota_probe_")
    return()
endif()

nota_check_plugin_links(nota_engine_core "^nota_(plugins$|plugins_|pluginscanner|probe_|scanworker_)")
nota_check_plugin_links(nota_plugins "^nota_(pluginscanner|probe_|scanworker_|engine)")
nota_check_plugin_links(nota_pluginscanner "^nota_(probe_|scanworker_)")
nota_check_plugin_links(nota-scanworker "^nota_(plugins$|plugins_|pluginscanner$|engine)")
foreach(edge direct indirect static)
    add_test(NAME plugin_boundaries.reject_${edge}_probe
        COMMAND "${CMAKE_COMMAND}" -S "${CMAKE_CURRENT_SOURCE_DIR}/plugin_boundaries"
            -B "${CMAKE_CURRENT_BINARY_DIR}/invalid-plugin-graph-${edge}" -DEDGE=${edge})
    set_tests_properties(plugin_boundaries.reject_${edge}_probe PROPERTIES
        PASS_REGULAR_EXPRESSION "nota_fake_scanner must not link nota_probe_bad")
endforeach()

# A shared dependency on the catalog must not become a call into the live host.
add_test(NAME plugin_boundaries.includes COMMAND "${CMAKE_COMMAND}"
    -P "${CMAKE_CURRENT_SOURCE_DIR}/plugin_boundaries/includes.cmake")
