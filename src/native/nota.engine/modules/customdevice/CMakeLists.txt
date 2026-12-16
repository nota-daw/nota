# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
#
# Custom devices (specs/127 step 4): user DSP programs verified and run on the audio thread.

set(NOTA_CUSTOMDEVICE_PUBLIC_HEADERS
    ${CMAKE_CURRENT_SOURCE_DIR}/include/nota/customdevice/Export.h
    ${CMAKE_CURRENT_SOURCE_DIR}/include/nota/customdevice/CustomDeviceApi.h
)

set(NOTA_CUSTOMDEVICE_SOURCES
    src/program/Format.cpp
    src/program/Verifier.cpp
    src/program/Program.cpp
    src/program/Builder.cpp
    src/vm/Interpreter.cpp
    src/vm/ChunkInterpreter.cpp
    src/intrinsics/IntrinsicRegistry.cpp
    src/intrinsics/Math.cpp
    src/intrinsics/Smoothing.cpp
    src/intrinsics/Filters.cpp
    src/intrinsics/Oscillators.cpp
    src/intrinsics/Dynamics.cpp
    src/intrinsics/Taps.cpp
    src/intrinsics/Testing.cpp
    src/intrinsics/Midi.cpp
    src/intrinsics/Voice.cpp
    src/devices/CustomDeviceCore.cpp
    src/devices/CustomAudioEffect.cpp
    src/devices/CustomAudioEffectDsp.cpp
    src/devices/CustomMidiEffect.cpp
    src/devices/CustomMidiEffectDsp.cpp
    src/devices/CustomInstrument.cpp
    src/devices/CustomInstrumentDsp.cpp
    src/CustomDeviceSelfTests.cpp
)

nota_add_shared_module(nota_customdevice
    ALIAS          customdevice
    OUTPUT_NAME    nota_customdevice
    EXPORT_MACRO   NOTA_CUSTOMDEVICE_API
    PUBLIC_HEADERS ${NOTA_CUSTOMDEVICE_PUBLIC_HEADERS}
    SOURCES        ${NOTA_CUSTOMDEVICE_SOURCES}
)

target_link_libraries(nota_customdevice
    PUBLIC
        nota::dsp
    PRIVATE
        nota::math
)
