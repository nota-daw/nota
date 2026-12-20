# SPDX-License-Identifier: AGPL-3.0-only

nota_add_catch2_test(catch2_test_devices
    PREFIX
        devices
    SOURCE
        test_devices.cpp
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
