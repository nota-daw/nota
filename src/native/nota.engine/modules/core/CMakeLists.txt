# SPDX-License-Identifier: AGPL-3.0-only
# nota_core: Process-wide non-DSP runtime support (config file I/O, data directory resolution, editor key queue, OS dynamic loader).

set(NOTA_CORE_SOURCES
    src/ConfigFile.cpp
    src/DynamicModule.cpp
    src/EditorKeys.cpp
)
if(APPLE)
    list(APPEND NOTA_CORE_SOURCES src/DynamicModule_mac.mm)
endif()

nota_add_shared_module(nota_core
    ALIAS core
    OUTPUT_NAME nota_core
    EXPORT_MACRO NOTA_CORE
    PUBLIC_HEADERS
        ${CMAKE_CURRENT_SOURCE_DIR}/include/nota/core/Export.h
        ${CMAKE_CURRENT_SOURCE_DIR}/include/nota/core/ConfigFile.h
        ${CMAKE_CURRENT_SOURCE_DIR}/include/nota/core/DynamicModule.h
        ${CMAKE_CURRENT_SOURCE_DIR}/include/nota/core/EditorKeys.h
        ${CMAKE_CURRENT_SOURCE_DIR}/include/nota/core/Utf8Path.h
    SOURCES ${NOTA_CORE_SOURCES}
)

if(APPLE)
    find_library(NOTA_COREFOUNDATION_FRAMEWORK CoreFoundation REQUIRED)
    target_link_libraries(nota_core PRIVATE ${NOTA_COREFOUNDATION_FRAMEWORK})
elseif(UNIX)
    target_link_libraries(nota_core PRIVATE ${CMAKE_DL_LIBS})
endif()
