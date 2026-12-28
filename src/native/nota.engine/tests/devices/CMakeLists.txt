# SPDX-License-Identifier: AGPL-3.0-only

nota_add_catch2_test(catch2_test_devices
    PREFIX
        devices
    SOURCE
        test_devices.cpp
        test_prism.cpp
    LIBRARIES
        nota::devices
        nota::dsp
        nota::media
        nota::math)

nota_add_catch2_test(catch2_test_devices_arp
    PREFIX
        devices_arp
    SOURCE
        test_devices_arp.cpp
    LIBRARIES
        nota::devices
        nota::dsp
        nota::math)

nota_add_catch2_test(catch2_test_devices_external_midi
    PREFIX
        devices_external_midi
    SOURCE
        test_external_midi.cpp
    LIBRARIES
        nota::devices
        nota::dsp)

nota_add_catch2_test(catch2_test_devices_wavetable
    PREFIX
        devices_wavetable
    SOURCE
        test_devices_wavetable.cpp
    LIBRARIES
        nota::devices
        nota::dsp
        nota::math)

nota_add_catch2_test(catch2_test_devices_mosaic_sf2
    PREFIX
        devices_mosaic_sf2
    SOURCE
        test_devices_mosaic_sf2.cpp
    LIBRARIES
        nota::devices
        nota::dsp
        nota::media
        nota::math)

nota_add_catch2_test(catch2_test_devices_fusion
    PREFIX
        devices_fusion
    SOURCE
        test_devices_fusion.cpp
        ${PROJECT_SOURCE_DIR}/modules/devices/src/effects/fusion/FusionMorphDsp.cpp
        ${PROJECT_SOURCE_DIR}/modules/devices/src/effects/fusion/FusionMorphPath.cpp
        ${PROJECT_SOURCE_DIR}/modules/devices/src/effects/fusion/FusionEnvelope.cpp
        ${PROJECT_SOURCE_DIR}/modules/devices/src/effects/fusion/FusionEnvelopeGlide.cpp
        ${PROJECT_SOURCE_DIR}/modules/devices/src/effects/fusion/FusionSpectralMorph.cpp
        ${PROJECT_SOURCE_DIR}/modules/devices/src/effects/fusion/FusionPartials.cpp
        ${PROJECT_SOURCE_DIR}/modules/devices/src/effects/fusion/FusionLattice.cpp
        ${PROJECT_SOURCE_DIR}/modules/devices/src/effects/fusion/FusionVoiceConvolve.cpp
        ${PROJECT_SOURCE_DIR}/modules/devices/src/effects/fusion/FusionBraidTime.cpp
        ${PROJECT_SOURCE_DIR}/modules/devices/src/effects/fusion/FusionShapeBank.cpp
        ${PROJECT_SOURCE_DIR}/modules/devices/src/effects/fusion/FusionResonateBank.cpp
    LIBRARIES
        nota::devices
        nota::dsp
        nota::math)
target_include_directories(catch2_test_devices_fusion PRIVATE
    "${PROJECT_SOURCE_DIR}/modules/devices/src")

nota_add_catch2_test(catch2_test_devices_transient
    PREFIX
        devices_transient
    SOURCE
        test_devices_transient.cpp
    LIBRARIES
        nota::devices
        nota::dsp
        nota::math)
