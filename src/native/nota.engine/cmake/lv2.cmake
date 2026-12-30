# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
#
# LV2 hosting stack (ISC, specs/156-lv2-backend): the LV2 headers plus lilv and the libraries it is
# built on. Upstream builds with Meson, so the few C sources are compiled here as static, hidden
# targets; consumed privately by the two LV2 backends.

enable_language(C)

function(nota_lv2_package name version url sha)
    CPMAddPackage(NAME ${name} VERSION ${version} URL "${url}" URL_HASH "SHA256=${sha}" DOWNLOAD_ONLY YES)
    set(${name}_SOURCE_DIR "${${name}_SOURCE_DIR}" PARENT_SCOPE)
endfunction()

nota_lv2_package(lv2 1.18.10 https://github.com/lv2/lv2/archive/refs/tags/v1.18.10.tar.gz
    250a9a213551795f7f11ea44ae1013a1a9ee2dbb910dc2616a954797bd0e272f)
nota_lv2_package(zix 0.6.2 https://github.com/drobilla/zix/archive/refs/tags/v0.6.2.tar.gz
    755932ca14023de8822d0cede2442e2850c43b74382f645bf3bd8065454c0e47)
nota_lv2_package(serd 0.32.4 https://github.com/drobilla/serd/archive/refs/tags/v0.32.4.tar.gz
    5a0d0f8f3910439cd8dd3c4135fbadd8601f46db662de3007fbf7a8a106fdace)
nota_lv2_package(sord 0.16.18 https://github.com/drobilla/sord/archive/refs/tags/v0.16.18.tar.gz
    f0be2d3c3b16a530040081821e2d38e2798adc4f045485dc903e3947a33325ef)
nota_lv2_package(sratom 0.6.18 https://github.com/lv2/sratom/archive/refs/tags/v0.6.18.tar.gz
    d7f2441f6feeca2ee480dd456a1fd7d3809dfac68357ba3bdc836e0d0fe930f8)
nota_lv2_package(lilv 0.24.26 https://github.com/lv2/lilv/archive/refs/tags/v0.24.26.tar.gz
    b522a6c273adefb51f9b149e077e3b3c5ac1101d8ab3e683ed75903241088013)

add_library(nota_lv2_headers INTERFACE)
target_include_directories(nota_lv2_headers SYSTEM INTERFACE "${lv2_SOURCE_DIR}/include")

function(nota_lv2_static name dir)
    set(sources)
    foreach(source IN LISTS ARGN)
        list(APPEND sources "${dir}/src/${source}")
    endforeach()
    add_library(${name} STATIC ${sources})
    set_target_properties(${name} PROPERTIES
        C_STANDARD 99 C_EXTENSIONS ON # as upstream; MSVC rejects zix's static initialisers as C11
        POSITION_INDEPENDENT_CODE ON C_VISIBILITY_PRESET hidden)
    target_include_directories(${name} SYSTEM PUBLIC "${dir}/include")
    target_include_directories(${name} PRIVATE "${dir}/src")
    if(CMAKE_SYSTEM_NAME STREQUAL "Linux")
        target_compile_definitions(${name} PRIVATE _GNU_SOURCE)
    endif()
    if(APPLE)
        # zix and serd assume it from _POSIX_VERSION, which macOS defines without providing it.
        target_compile_definitions(${name} PRIVATE HAVE_POSIX_FADVISE=0)
    endif()
    target_compile_options(${name} PRIVATE -w)
endfunction()

if(WIN32)
    set(nota_zix_platform win32/environment_win32.c win32/filesystem_win32.c win32/sem_win32.c
        win32/system_win32.c win32/thread_win32.c win32/win32_util.c)
else()
    set(nota_zix_platform posix/environment_posix.c posix/filesystem_posix.c posix/system_posix.c
        posix/thread_posix.c)
    if(APPLE)
        list(APPEND nota_zix_platform darwin/sem_darwin.c)
    else()
        list(APPEND nota_zix_platform posix/sem_posix.c)
    endif()
endif()

nota_lv2_static(nota_zix "${zix_SOURCE_DIR}"
    allocator.c btree.c bump_allocator.c digest.c errno_status.c filesystem.c hash.c path.c ring.c
    status.c string_view.c system.c tree.c ${nota_zix_platform})
target_compile_definitions(nota_zix PUBLIC ZIX_STATIC)
target_compile_definitions(nota_zix PRIVATE ZIX_INTERNAL)

nota_lv2_static(nota_serd "${serd_SOURCE_DIR}"
    base64.c byte_source.c env.c n3.c node.c reader.c string.c system.c uri.c writer.c)
target_compile_definitions(nota_serd PUBLIC SERD_STATIC)
target_compile_definitions(nota_serd PRIVATE SERD_INTERNAL "SERD_VERSION=\"0.32.4\"")

nota_lv2_static(nota_sord "${sord_SOURCE_DIR}" sord.c syntax.c)
target_compile_definitions(nota_sord PUBLIC SORD_STATIC)
target_compile_definitions(nota_sord PRIVATE SORD_INTERNAL "SORD_VERSION=\"0.16.18\"")
target_link_libraries(nota_sord PUBLIC nota_serd nota_zix)

nota_lv2_static(nota_sratom "${sratom_SOURCE_DIR}" sratom.c)
target_compile_definitions(nota_sratom PUBLIC SRATOM_STATIC)
target_compile_definitions(nota_sratom PRIVATE SRATOM_INTERNAL)
target_link_libraries(nota_sratom PUBLIC nota_serd nota_sord nota_lv2_headers)

nota_lv2_static(nota_lilv "${lilv_SOURCE_DIR}"
    collections.c dylib.c instance.c lib.c node.c plugin.c pluginclass.c port.c query.c
    scalepoint.c state.c ui.c util.c world.c)
target_compile_definitions(nota_lilv PUBLIC LILV_STATIC)
target_compile_definitions(nota_lilv PRIVATE LILV_INTERNAL)
target_link_libraries(nota_lilv PUBLIC nota_lv2_headers nota_serd nota_sord PRIVATE nota_sratom nota_zix ${CMAKE_DL_LIBS})
