# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

set(NOTA_ENGINE_PUBLIC_HEADERS
    include/nota/engine/Export.h
    include/nota/engine/Types.h
    include/nota/engine/ModelTypes.h
    include/nota/engine/Engine.h
    include/nota/engine/Transport.h
    include/nota/engine/Mixer.h
    include/nota/engine/TrackCollection.h
    include/nota/engine/Track.h
    include/nota/engine/Clip.h
    include/nota/engine/DeviceChain.h
    include/nota/engine/Device.h
    include/nota/engine/Rack.h
    include/nota/engine/RackChain.h
    include/nota/engine/Session.h
    include/nota/engine/Slot.h
    include/nota/engine/Recorder.h
    include/nota/engine/Automation.h
    include/nota/engine/Modulation.h
    include/nota/engine/ModulationTypes.h
    include/nota/engine/Preview.h
    include/nota/engine/AudioIo.h
    include/nota/engine/MidiIo.h
    include/nota/engine/MidiRouting.h
    include/nota/engine/History.h
    include/nota/engine/Diagnostics.h
    include/nota/engine/NotaEngine.h
)

set(NOTA_ENGINE_SOURCES
    src/core/AudioThreadPool.cpp
    src/core/EngineHistory.cpp
    src/core/EngineLifecycle.cpp
    src/core/EngineTempoPlacement.cpp
    src/core/EngineTransport.cpp
    src/core/Transport.cpp

    src/model/ArticulationSchedule.cpp
    src/model/ArticulationTable.cpp
    src/model/Graph.cpp
    src/model/MidiClip.cpp
    src/model/TimelineIndex.cpp
    src/model/Track.cpp

    src/render/HybridBufferController.cpp
    src/render/RenderAudioClips.cpp
    src/render/RenderAraClips.cpp
    src/render/RenderBlockLoop.cpp
    src/render/RenderGraphExecutor.cpp
    src/render/RenderGraphWaves.cpp
    src/render/RenderMixerAutomation.cpp
    src/render/RenderParameterAutomation.cpp
    src/render/RenderMainAudio.cpp
    src/render/RenderLiveMidi.cpp
    src/render/RenderMidiAndSynth.cpp
    src/render/RenderRoutingPlan.cpp
    src/render/RenderSelfTests.cpp
    src/render/RenderSessionAndMonitor.cpp

    src/tracks/RhythmKitOps.cpp
    src/tracks/TrackFreeze.cpp
    src/tracks/TrackLifecycle.cpp

    src/clips/ClipArrangementOps.cpp
    src/clips/ClipClipboardOps.cpp
    src/clips/ClipPersistenceOps.cpp
    src/clips/ClipRangeOps.cpp
    src/clips/ClipSectionOps.cpp
    src/clips/ClipWarpOps.cpp

    src/devices/EngineDeviceParams.cpp
    src/devices/EngineDeviceSidechain.cpp
    src/devices/EngineDeviceTransfer.cpp
    src/devices/EngineDevices.cpp
    src/devices/EnginePluginLoads.cpp
    src/devices/EnginePresets.cpp
    src/devices/EngineRack.cpp
    src/devices/EngineRackChains.cpp
    src/devices/EngineRackControls.cpp
    src/devices/EngineRackGrouping.cpp

    src/session/EngineSession.cpp
    src/session/EngineSessionPass.cpp
    src/session/EngineSessionScenes.cpp
    src/session/EngineSessionSlots.cpp
    src/session/SessionPass.cpp
    src/session/SessionPlayer.cpp

    src/recording/EngineRecording.cpp
    src/recording/EngineRecordingAudio.cpp
    src/recording/EngineRecordingInputs.cpp
    src/recording/EngineRecordingMidi.cpp
    src/recording/EngineTakeRetry.cpp
    src/recording/EngineTakes.cpp
    src/ara/AraClipGeometry.cpp
    src/ara/AraOps.cpp
    src/recording/RecordingMidiFold.cpp

    src/automation/EngineAutomation.cpp
    src/automation/EngineAutomationClipMaster.cpp
    src/automation/EngineAutomationLaneIds.cpp
    src/automation/EngineAutomationWrite.cpp
    src/automation/EngineModulationShape.cpp
    src/automation/EngineModulationTick.cpp
    src/automation/ModCycle.cpp
    src/automation/ModFields.cpp
    src/automation/ModShape.cpp
    src/automation/EngineModulation.cpp
    src/automation/EngineCvTopology.cpp
    src/automation/EngineModulationApply.cpp
    src/automation/EngineModulatorAutomation.cpp
    src/automation/LfoRateCurve.cpp
    src/automation/EngineScopeTrace.cpp
    src/automation/Modulation.cpp

    src/io/AudioSessionManager.cpp
    src/io/Audition.cpp
    src/io/MidiSurface.cpp
    src/io/MidiOutService.cpp

    src/routing/EngineRouting.cpp

    src/api/EngineCoreApi.cpp
    src/api/AraApi.cpp
    src/api/TrackAndClipApi.cpp
    src/api/ClipAndAutomationApi.cpp
    src/api/DeviceChainApi.cpp
    src/api/DeviceAndRackApi.cpp
    src/api/RackApi.cpp
    src/api/RackChainApi.cpp
    src/api/RackChainDeviceApi.cpp
    src/api/RackChainMidiAndIoApi.cpp
    src/api/SessionAndIoApi.cpp
    src/api/MidiRoutingApi.cpp
)

nota_add_shared_module(nota_engine_core
    ALIAS          engine_runtime
    OUTPUT_NAME    nota_engine_core
    EXPORT_MACRO   NOTA_ENGINE_CORE
    EXPORT_NAMESPACES nota::Engine nota::engine
    PUBLIC_HEADERS ${NOTA_ENGINE_PUBLIC_HEADERS}
    SOURCES        ${NOTA_ENGINE_SOURCES}
)

target_link_libraries(nota_engine_core
    PUBLIC
        nota::plugin_contracts
        nota::dsp
        nota::media
        nota::devices
        nota::io
    PRIVATE
        nota::math
        nota::customdevice
)

if(WIN32)
    target_compile_definitions(nota_engine_core PRIVATE NOMINMAX WIN32_LEAN_AND_MEAN _USE_MATH_DEFINES)
    target_link_libraries(nota_engine_core PRIVATE advapi32 user32 avrt)
elseif(UNIX AND NOT APPLE)
    target_link_libraries(nota_engine_core PRIVATE pthread dl m)
endif()

# Default C++ clients get a host provider. Explicit injection needs only engine_runtime.
add_library(nota_engine_client INTERFACE)
add_library(nota::engine ALIAS nota_engine_client)
target_link_libraries(nota_engine_client INTERFACE nota::engine_runtime nota::plugins)
