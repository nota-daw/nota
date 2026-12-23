# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
#
# SoundFont 2 reader, sample loader, and preset flattener (single RIFF/sfbk parser).

set(NOTA_SOUNDFONT_PUBLIC_HEADERS
    ${CMAKE_CURRENT_SOURCE_DIR}/include/nota/soundfont/Export.h
    ${CMAKE_CURRENT_SOURCE_DIR}/include/nota/soundfont/Sf2Inspect.h
    ${CMAKE_CURRENT_SOURCE_DIR}/include/nota/soundfont/Sf2Samples.h
)

set(NOTA_SOUNDFONT_SOURCES
    src/Sf2Inspect.cpp
    src/Sf2Reader.cpp
    src/Sf2Samples.cpp
)

nota_add_shared_module(nota_soundfont
    ALIAS          soundfont
    OUTPUT_NAME    nota_soundfont
    EXPORT_MACRO   NOTA_SOUNDFONT_API
    PUBLIC_HEADERS ${NOTA_SOUNDFONT_PUBLIC_HEADERS}
    SOURCES        ${NOTA_SOUNDFONT_SOURCES}
)

target_link_libraries(nota_soundfont
    PUBLIC
        nota::media
    PRIVATE
        nota::core
)
