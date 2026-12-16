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

nota_add_catch2_test(catch2_test_devices_soundfont
    PREFIX
        devices_soundfont
    SOURCE
        test_devices_soundfont.cpp
        test_devices_soundfont_robust.cpp
    LIBRARIES
        nota::devices
        nota::dsp)
