// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// OOP C++20 tests for nota::engine (`libnota_engine_core`), independent of the C ABI.

#include "nota/engine/NotaEngine.h"

#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <memory>
#include <string>
#include <system_error>
#include <utility>
#include <vector>

#include <catch2/catch_test_macros.hpp>
#include <catch2/matchers/catch_matchers.hpp>
#include <catch2/matchers/catch_matchers_floating_point.hpp>

namespace {

double bufferRms(const std::vector<float>& buf) {
    if (buf.empty()) return 0.0;
    double sum = 0.0;
    for (float s : buf) sum += static_cast<double>(s) * static_cast<double>(s);
    return std::sqrt(sum / static_cast<double>(buf.size()));
}

struct TempDataDirGuard {
    std::filesystem::path dir;
    std::string prevDataDir;
    bool hadPrevDataDir = false;

    explicit TempDataDirGuard(const char* suffix) {
        if (const char* prev = std::getenv("NOTA_DATA_DIR")) {
            prevDataDir = prev;
            hadPrevDataDir = true;
        }
        dir = std::filesystem::temp_directory_path() / suffix;
        std::error_code ec;
        std::filesystem::remove_all(dir, ec);
        std::filesystem::create_directories(dir, ec);
        setDataDirEnv(dir.string().c_str());
    }
    ~TempDataDirGuard() {
        setDataDirEnv(hadPrevDataDir ? prevDataDir.c_str() : nullptr);
        std::error_code ec;
        std::filesystem::remove_all(dir, ec);
    }

  private:
    static void setDataDirEnv(const char* value) {
#if defined(_WIN32)
        _putenv_s("NOTA_DATA_DIR", value ? value : "");
#else
        if (value != nullptr) setenv("NOTA_DATA_DIR", value, 1);
        else
            unsetenv("NOTA_DATA_DIR");
#endif
    }
};

TEST_CASE("Engine: Plugin catalog wiring in C++ engine") {
    TempDataDirGuard guard("nota_engine_cpp_catalog_test");
    {
        std::ofstream out(guard.dir / "plugins.xml", std::ios::binary);
        out << "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
               "<KNOWNPLUGINS>\n"
               "  <PLUGIN name=\"MockSynth\" format=\"VST3\" category=\"Synth\" manufacturer=\"Nota\" "
               "version=\"1.0\" file=\"/nonexistent/MockSynth.vst3\" uniqueId=\"1111\" isInstrument=\"1\" "
               "numInputs=\"0\" numOutputs=\"2\" isShell=\"0\" uid=\"1111\"/>\n"
               "  <PLUGIN name=\"MockFx\" format=\"VST3\" category=\"Effect\" manufacturer=\"Nota\" "
               "version=\"1.0\" file=\"/nonexistent/MockFx.vst3\" uniqueId=\"2222\" isInstrument=\"0\" "
               "numInputs=\"2\" numOutputs=\"2\" isShell=\"0\" uid=\"2222\"/>\n"
               "</KNOWNPLUGINS>\n";
    }

    nota::Engine eng;
    auto pluginTr = eng.tracks().addPluginInstrument(0);
    REQUIRE(pluginTr.isValid());
    CHECK(pluginTr.devices().instrument().name() == "MockSynth");

    const int32_t fxIdx = pluginTr.devices().addPlugin(1);
    CHECK(fxIdx == 0);
    CHECK(pluginTr.devices().device(fxIdx).name() == "MockFx");
    CHECK(!eng.tracks().addPluginInstrument(99).isValid());
    CHECK(eng.tracks().remove(pluginTr.id()));
}

TEST_CASE("Engine: Lifecycle and transport") {
    SECTION("Lifecycle") {
        auto eng = std::make_unique<nota::Engine>();
        CHECK(eng->isValid());
        CHECK((nota::Engine::version() != nullptr && std::strlen(nota::Engine::version()) > 0));

        // Weak handle expiration when engine moves and later resets/destructs.
        auto t = eng->transport();
        CHECK(t.isValid());
        nota::Engine moved = std::move(*eng);
        CHECK(!eng->isValid());
        CHECK(moved.isValid());
        CHECK(t.isValid());

        eng.reset();
        {
            auto scoped = std::make_unique<nota::Engine>(std::move(moved));
            CHECK(t.isValid());
            scoped.reset();
        }
        CHECK(!t.isValid());
    }

    SECTION("Transport") {
        auto eng = std::make_unique<nota::Engine>();
        auto t = eng->transport();
        CHECK(t.isValid());
        std::vector<float> renderTmp(512, 0.0f);
        CHECK(t.setBpm(132.0));
        t.setTimeSignature(3, 4);
        t.setLoop(true, 1.0, 5.0);
        CHECK(t.loopEnabled());
        CHECK_THAT(t.loopStart(), Catch::Matchers::WithinAbs(1.0, 1e-6));
        CHECK_THAT(t.loopEnd(), Catch::Matchers::WithinAbs(5.0, 1e-6));
        t.seekBeats(2.0);
        eng->diagnostics().renderOffline(renderTmp.data(), 256, 48000.0);
        CHECK_THAT(t.bpm(), Catch::Matchers::WithinAbs(132.0, 1e-6));
        CHECK_THAT(t.positionBeats(), Catch::Matchers::WithinAbs(2.0, 1e-3));
        CHECK(t.beatToSeconds(4.0) > 0.0);
        CHECK_THAT(t.secondsToBeat(t.beatToSeconds(4.0)), Catch::Matchers::WithinAbs(4.0, 1e-5));

        t.play();
        eng->diagnostics().renderOffline(renderTmp.data(), 256, 48000.0);
        CHECK(t.isPlaying());
        nota::engine::TransportSnapshot snap{};
        CHECK(t.snapshot(snap));
        t.stop();
        eng->diagnostics().renderOffline(renderTmp.data(), 256, 48000.0);
        CHECK(!t.isPlaying());
    }
}

TEST_CASE("Engine: Track clips and offline render") {
    SECTION("Tracks and clips") {
        nota::Engine eng;
        auto tracks = eng.tracks();
        CHECK(tracks.isValid());
        CHECK((tracks.master().isValid() && tracks.master().id() == nota::engine::kMasterTrackId));

        auto audioTr = tracks.addAudio();
        auto instTr = tracks.addInstrument("volt");
        auto grpTr = tracks.addGroup();
        auto retTr = tracks.addReturn();
        CHECK((audioTr.isValid() && instTr.isValid() && grpTr.isValid() && retTr.isValid()));
        CHECK(tracks.count() == 4);

        CHECK(audioTr.setName("Drums"));
        CHECK(audioTr.name() == "Drums");
        CHECK((audioTr.setColorIndex(3) && audioTr.colorIndex() == 3));
        CHECK(audioTr.setGroup(grpTr.id()));
        audioTr.setSend(0, 0.5f);
        CHECK_THAT(audioTr.send(0), Catch::Matchers::WithinAbs(0.5f, 1e-5f));

        // Paste synthetic audio buffer into audio track & test clip operations.
        std::vector<float> audioData(4410 * 2, 0.2f);
        const int32_t acIdx = audioTr.pasteAudioFrames(audioData.data(), 4410, 0.0, "Take1");
        CHECK(acIdx == 0);
        auto ac = audioTr.clip(acIdx);
        CHECK((ac.isValid() && ac.name() == "Take1"));
        CHECK((ac.setPitch(2.0f) && ac.setReverse(true)));
        std::vector<float> peaks(32, 0.0f);
        CHECK(ac.peaks(nota::engine::ClipPeakMode::Source, peaks.data(), 16) > 0);
        const int32_t splitIdx = ac.split(0.1);
        CHECK((splitIdx >= 0 || audioTr.clipCount() >= 1));
        CHECK((ac.remove() || audioTr.clipCount() <= 2));

        // Instrument track MIDI clip.
        const int32_t mcIdx = instTr.addMidiClip(0.0, 2.0);
        CHECK(mcIdx == 0);
        auto mc = instTr.clip(mcIdx);
        CHECK(mc.isValid());
        nota::engine::NoteData note{};
        note.pitch = 60;
        note.startBeat = 0.0;
        note.lengthBeats = 1.5;
        note.velocity = 0.9f;
        CHECK((mc.setNotes(&note, 1) && mc.noteCount() == 1));

        // Weak clip/track handle invalidation after removal.
        CHECK(tracks.remove(instTr.id()));
        CHECK(!instTr.isValid());
        CHECK(!mc.isValid());
    }

    SECTION("Offline render") {
        nota::Engine eng;
        auto instTr = eng.tracks().addInstrument("volt");
        REQUIRE(instTr.isValid());
        const int32_t mcIdx = instTr.addMidiClip(0.0, 2.0);
        auto mc = instTr.clip(mcIdx);
        CHECK(mc.isValid());
        nota::engine::NoteData note{};
        note.pitch = 60;
        note.startBeat = 0.0;
        note.lengthBeats = 1.5;
        note.velocity = 0.9f;
        CHECK((mc.setNotes(&note, 1) && mc.noteCount() == 1));

        eng.transport().setBpm(120.0);
        eng.transport().seekBeats(0.0);
        eng.transport().play();
        std::vector<float> out(4096 * 2, 0.0f);
        eng.diagnostics().renderOffline(out.data(), 4096, 48000.0);
        CHECK(bufferRms(out) > 1e-3);
        eng.transport().stop();
    }
}

TEST_CASE("Engine: Devices and racks") {
    SECTION("Devices") {
        nota::Engine eng;
        auto tr = eng.tracks().addInstrument("volt");
        auto chain = tr.devices();
        CHECK(chain.isValid());

        const int32_t fxIdx = chain.add("eq");
        CHECK(fxIdx == 0);
        auto fx = chain.device(fxIdx);
        CHECK((fx.isValid() && fx.paramCount() > 0));
        auto param = fx.parameter(0);
        CHECK(param.isValid());
        const float target = 0.5f * (param.min() + param.max());
        param.set(target);
        CHECK_THAT(param.get(), Catch::Matchers::WithinAbs(target, 1e-4f));
        fx.setBypassed(true);
        CHECK(fx.bypassed());

        const int32_t arpIdx = chain.addMidiEffect("arpeggiator");
        CHECK(arpIdx == 0);
        auto arp = chain.midiEffect(arpIdx);
        CHECK((arp.isValid() && arp.paramCount() > 0));

        CHECK(chain.remove(fxIdx));
        CHECK((!fx.isValid() && !param.isValid()));
    }

    SECTION("Racks") {
        nota::Engine eng;
        auto rackTr = eng.tracks().addInstrumentRack();
        CHECK(rackTr.isValid());
        auto instDev = rackTr.devices().instrument();
        auto rack = instDev.asRack();
        CHECK(rack.isValid());
        const int32_t c0 = rack.addChain(static_cast<int32_t>(6)); // VoltSynth kind
        CHECK((c0 >= 0 && rack.chainCount() >= 1));
        auto rChain = rack.chain(c0);
        CHECK(rChain.isValid());
        rChain.setName("Lead Layer");
        CHECK(rChain.name() == "Lead Layer");
        const int32_t eqSlot = rChain.addDevice(0); // Eq kind
        CHECK((eqSlot >= 0 && rChain.deviceCount() == 1));
        auto macro = rack.macro(0);
        CHECK(macro.isValid());
        macro.set(0.42f);
        CHECK_THAT(macro.get(), Catch::Matchers::WithinAbs(0.42f, 1e-4f));
        CHECK(rack.removeChain(c0));
    }
}

TEST_CASE("Engine: Saved handle stability and invalidation") {
    SECTION("Audio effects") {
        nota::Engine eng;
        auto tr = eng.tracks().addInstrument("volt");
        auto chain = tr.devices();

        // Audio effects: removal invalidates removed handle while surviving handles track moved indices.
        const int32_t eqIdx = chain.add("eq");
        const int32_t compIdx = chain.add("compressor");
        CHECK((eqIdx == 0 && compIdx == 1));
        auto eq = chain.device(eqIdx);
        auto eqParam = eq.parameter(0);
        auto comp = chain.device(compIdx);
        auto compParam = comp.parameter(0);
        CHECK((eq.isValid() && eqParam.isValid() && comp.isValid() && compParam.isValid()));
        const float compTarget = 0.5f * (compParam.min() + compParam.max());
        compParam.set(compTarget);

        CHECK(chain.remove(0));
        CHECK((!eq.isValid() && eq.index() == -1 && !eqParam.isValid()));
        CHECK((comp.isValid() && comp.index() == 0 && compParam.isValid()));
        CHECK_THAT(compParam.get(), Catch::Matchers::WithinAbs(compTarget, 1e-4f));
        comp.setBypassed(true);
        CHECK(comp.bypassed());

        // Reordering audio effects: handles follow their devices across move(0, 1).
        const int32_t eq2Idx = chain.add("eq");
        CHECK(eq2Idx == 1);
        auto eq2 = chain.device(eq2Idx);
        auto eq2Param = eq2.parameter(0);
        const float eq2Target = eq2Param.max();
        eq2Param.set(eq2Target);
        CHECK(chain.move(0, 1));
        CHECK((comp.isValid() && comp.index() == 1 && comp.bypassed()));
        CHECK((eq2.isValid() && eq2.index() == 0 && !eq2.bypassed()));
        CHECK_THAT(compParam.get(), Catch::Matchers::WithinAbs(compTarget, 1e-4f));
        CHECK_THAT(eq2Param.get(), Catch::Matchers::WithinAbs(eq2Target, 1e-4f));
    }

    SECTION("MIDI effects") {
        nota::Engine eng;
        auto tr = eng.tracks().addInstrument("volt");
        auto chain = tr.devices();

        const int32_t m0Idx = chain.addMidiEffect("arpeggiator");
        const int32_t m1Idx = chain.addMidiEffect("arpeggiator");
        CHECK((m0Idx == 0 && m1Idx == 1));
        auto m0 = chain.midiEffect(m0Idx);
        auto m0Param = m0.parameter(0);
        auto m1 = chain.midiEffect(m1Idx);
        auto m1Param = m1.parameter(0);
        m1.setBypassed(true);
        CHECK(chain.removeMidiEffect(0));
        CHECK((!m0.isValid() && m0.index() == -1 && !m0Param.isValid()));
        CHECK((m1.isValid() && m1.index() == 0 && m1Param.isValid() && m1.bypassed()));
    }

    SECTION("Instrument replacement") {
        nota::Engine eng;
        auto tr = eng.tracks().addInstrument("volt");
        auto chain = tr.devices();

        auto oldInst = chain.instrument();
        CHECK(oldInst.isValid());
        CHECK(chain.setInstrument("monolith"));
        CHECK((!oldInst.isValid() && oldInst.index() == -1));
        CHECK(chain.instrument().isValid());
    }

    SECTION("Rack chains") {
        nota::Engine eng;
        auto tr = eng.tracks().addInstrument("volt");
        auto chain = tr.devices();

        // The legacy rack block ran on a chain already holding audio and MIDI effects from
        // the earlier blocks of the same function; reproduce that state so that remove(0)
        // shifts the rack down instead of removing it.
        CHECK(chain.add("eq") == 0);
        CHECK(chain.add("compressor") == 1);
        CHECK(chain.addMidiEffect("arpeggiator") == 0);

        const int32_t rackSlot = chain.add("effect-rack");
        CHECK(rackSlot >= 0);
        auto rackDev = chain.device(rackSlot);
        auto fxRack = rackDev.asRack();
        auto fxMacro = fxRack.macro(0);
        CHECK((fxRack.isValid() && fxMacro.isValid()));
        const int32_t c1Idx = fxRack.addChain(-1);
        CHECK(c1Idx == 1);
        auto rc0 = fxRack.chain(0);
        auto rc1 = fxRack.chain(c1Idx);
        rc1.setName("Wet");
        CHECK(chain.remove(0));
        const int32_t shiftedSlot = rackSlot - 1;
        CHECK((rackDev.index() == shiftedSlot && fxRack.deviceIndex() == shiftedSlot &&
               fxMacro.deviceIndex() == shiftedSlot));
        CHECK(fxRack.removeChain(0));
        CHECK((!rc0.isValid() && rc0.index() == -1));
        CHECK((rc1.isValid() && rc1.index() == 0 && rc1.name() == "Wet"));
        CHECK(chain.remove(shiftedSlot));
        CHECK((!rackDev.isValid() && !fxRack.isValid() && !fxMacro.isValid() && !rc1.isValid()));
    }
}

TEST_CASE("Engine: Session automation modulation and history") {
    SECTION("Session") {
        nota::Engine eng;
        auto sess = eng.session();
        CHECK(sess.isValid());
        const int32_t scIdx = sess.addScene();
        CHECK(scIdx >= 0);
        auto scene = sess.scene(scIdx);
        CHECK(scene.isValid());
        CHECK((scene.setName("Drop") && scene.name() == "Drop"));

        auto tr = eng.tracks().addInstrument("volt");
        auto slot = sess.slot(tr.id(), scIdx);
        CHECK(slot.isValid());
        CHECK(slot.addMidiClip(4.0));
        CHECK((slot.name().empty() || slot.length() > 0.0));
        CHECK((slot.setName("Bassline") && slot.name() == "Bassline"));
    }

    SECTION("Automation") {
        nota::Engine eng;
        auto tr = eng.tracks().addInstrument("volt");

        const int32_t laneIdx = tr.addAutomationLane(1 /* Volume */, -1, -1);
        CHECK(laneIdx >= 0);
        auto lane = tr.automationLane(laneIdx);
        CHECK(lane.isValid());
        const nota::engine::AutomationPointData pts[2] = {{0.0, 0.25f, 0.0f}, {4.0, 0.75f, 0.0f}};
        CHECK(lane.setPoints(pts, 2));
        nota::engine::AutomationPointData readPts[4]{};
        CHECK(lane.points(readPts, 4) == 2);
        CHECK(lane.remove());
        CHECK(!lane.isValid());
    }

    SECTION("Modulation") {
        nota::Engine eng;
        auto tr = eng.tracks().addInstrument("volt");

        const int32_t fxIdx = tr.devices().add("eq");
        CHECK(fxIdx >= 0);
        const int32_t modId = tr.addModulator(0);
        CHECK(modId > 0);
        auto mod = tr.modulator(modId);
        CHECK(mod.isValid());
        const int32_t linkIdx = tr.addCvLink(modId, fxIdx, 1);
        CHECK(linkIdx >= 0);
        auto link = tr.cvLink(linkIdx);
        CHECK(link.isValid());
        link.setDepth(0.6f);
        CHECK_THAT(link.depth(), Catch::Matchers::WithinAbs(0.6f, 1e-4f));
        CHECK((link.remove() && !link.isValid()));
        CHECK((mod.remove() && !mod.isValid()));
    }

    SECTION("History") {
        nota::Engine eng;
        auto tr = eng.tracks().addInstrument("volt");

        auto hist = eng.history();
        CHECK(hist.isValid());
        const int32_t beforeTracks = eng.tracks().count();
        auto extra = eng.tracks().addAudio();
        CHECK((eng.tracks().count() == beforeTracks + 1 && extra.isValid()));
        CHECK((hist.canUndo() && hist.undo()));
        CHECK((eng.tracks().count() == beforeTracks && !extra.isValid()));
        CHECK((hist.canRedo() && hist.redo()));
        CHECK(eng.tracks().count() == beforeTracks + 1);

        const nota::engine::MixTargetSpec mixTarget{nota::engine::MixTargetKind::TrackVolume, tr.id(), -1, -1};
        const int32_t gh = hist.beginMixGesture(&mixTarget, 1);
        CHECK(gh > 0);
        tr.setVolume(0.35f);
        hist.endMixGesture(gh);
        CHECK((hist.canUndo() && hist.undo()));
    }
}

TEST_CASE("Engine: Preview audition and I/O") {
    SECTION("Preview and audition") {
        nota::Engine eng;

        nota::engine::AuditionSession aud(48000.0);
        CHECK(aud.setInstrument(6));
        CHECK(aud.addDevice(0) == 0);
        const nota::engine::AuditionNoteSpec note{0.0, 0.5, 60, 0.8f};
        CHECK(aud.render(&note, 1, 120.0, 1.0, 0.5, nota::engine::AuditionSession::kRolling) > 0);
        CHECK(aud.seconds() > 0.0);
        float peaks[32]{};
        CHECK(aud.peaks(peaks, 16) > 0);

        auto prev = eng.preview();
        CHECK(prev.isValid());
        prev.storeAudition("volt_test", aud);
        CHECK(prev.cachedAudition("volt_test"));
        CHECK(prev.playCached("volt_test", 0.0));
        CHECK(prev.selfTest());
    }

    SECTION("Audio MIDI and gamepad I/O") {
        nota::Engine eng;

        auto audio = eng.audio();
        CHECK(audio.isValid());
        audio.setTestOutputDevice(2);
        audio.setSampleRate(48000.0);
        CHECK_THAT(audio.config().sampleRate, Catch::Matchers::WithinAbs(48000.0, 1e-6));
        double trim = 0.0;
        const double compBeat = nota::Engine::AudioIo::latencyCompensatedStart(4.0, 240, 24000.0, &trim);
        CHECK_THAT(compBeat, Catch::Matchers::WithinAbs(3.99, 1e-6));
        CHECK_THAT(trim, Catch::Matchers::WithinAbs(0.0, 1e-6));

        auto midi = eng.midi();
        CHECK(midi.isValid());
        const int32_t portIdx = midi.addTestPort("TestCtrl");
        CHECK(portIdx >= 0);
        const uint8_t noteMsg[3] = {0x90, 64, 100};
        CHECK(midi.injectTestMidi(portIdx, noteMsg, 3));
        midi.setMpe(false, 24);
        CHECK((!midi.config().mpe && midi.config().mpeBendRange == 24));
        midi.setMpe(true, 48);

        auto gp = eng.gamepad();
        CHECK(gp.isValid());
        CHECK(gp.count() >= 0);
    }
}

TEST_CASE("Engine: Built-in diagnostics self-tests") {
    nota::Engine eng;
    auto diag = eng.diagnostics();
    CHECK(diag.isValid());

    CHECK(diag.xrunSelfTest());
    CHECK(diag.graphRetireSelfTest());
    CHECK(diag.automationSelfTest());
    CHECK(diag.tempoLaneSelfTest() == 0);
    CHECK(diag.masterAutomationSelfTest() == 0);
    CHECK(diag.automationCurveSelfTest());
    CHECK(diag.automationWriteSelfTest());
    CHECK(diag.automationDeviceRemapSelfTest());
    CHECK(diag.midiCtlSelfTest() == 0);
    CHECK(diag.pluginAutomationSelfTest());
    CHECK(diag.modulationSelfTest());
    CHECK(diag.rackSelfTest());
    CHECK(diag.rackDeviceSelfTest());
    CHECK(diag.timedEventsSelfTest());
    CHECK(diag.articulationSelfTest() == 0);
    CHECK(diag.drumRackSelfTest());
    CHECK(diag.audioRecordSelfTest());
    CHECK(diag.sessionAudioRecordSelfTest());
    CHECK(diag.monitorSharedClockSelfTest());
    CHECK(nota::Engine::Diagnostics::sessionPassSelfTest() == 0);
    CHECK(nota::Engine::Diagnostics::midiSurfaceSelfTest() == 0);
    CHECK(eng.history().mixUndoSelfTest());
    CHECK(eng.history().presetTagSelfTest());
}

TEST_CASE("Engine: Empty instrument track and clearInstrument (#451)") {
    SECTION("An empty track renders silence and takes an instrument") {
        nota::Engine eng;
        auto tr = eng.tracks().addEmptyInstrument();
        REQUIRE(tr.isValid());
        nota::engine::TrackInfo info{};
        REQUIRE(eng.tracks().infoAt(0, info));
        CHECK(info.type == 1); // TrackType::Instrument
        CHECK(!tr.devices().instrument().isValid());

        // Rendering an empty instrument track with a MIDI clip must produce silence safely.
        const int32_t clip = tr.addMidiClip(0.0, 4.0);
        auto mc = tr.clip(clip);
        REQUIRE(mc.isValid());
        nota::engine::NoteData note{};
        note.pitch = 60;
        note.startBeat = 0.0;
        note.lengthBeats = 1.0;
        note.velocity = 0.8f;
        CHECK(mc.setNotes(&note, 1));
        eng.transport().setMetronome(false);
        eng.transport().seekBeats(0.0);
        eng.transport().play();
        std::vector<float> buf(512, 0.0f);
        eng.diagnostics().renderOffline(buf.data(), 256, 48000.0);
        CHECK(bufferRms(buf) == 0.0);
        eng.transport().stop();

        // Loading an instrument onto an empty track, clearing it, and undoing/redoing.
        CHECK(!tr.devices().clearInstrument()); // already empty
        CHECK(tr.devices().setInstrument("volt"));
        CHECK(tr.devices().instrument().isValid());
        CHECK(tr.devices().instrument().kind() == 6);
        CHECK(tr.devices().clearInstrument());
        CHECK(!tr.devices().instrument().isValid());
        CHECK(eng.history().undo());
        CHECK(tr.devices().instrument().isValid());
        CHECK(tr.devices().instrument().kind() == 6);
        CHECK(eng.history().redo());
        CHECK(!tr.devices().instrument().isValid());
    }

    SECTION("Clearing the instrument drops its automation lanes and CV links") {
        nota::Engine eng;
        auto tr = eng.tracks().addInstrument("volt");
        auto chain = tr.devices();
        const int32_t fxIdx = chain.add("eq");
        REQUIRE(fxIdx >= 0);
        REQUIRE(tr.addAutomationLane(0 /* Volume */, -1, -1) == 0);
        const int32_t fxLane = tr.addAutomationLane(2 /* DeviceParam */, fxIdx, 0);
        REQUIRE(fxLane == 1);
        const nota::engine::AutomationPointData fxPts[2] = {{0.0, 0.2f, 0.0f}, {4.0, 0.8f, 0.0f}};
        CHECK(tr.automationLane(fxLane).setPoints(fxPts, 2));
        REQUIRE(tr.addAutomationLane(3 /* PluginParam */, -1, 0) == 2);
        const int32_t modId = tr.addModulator(0);
        REQUIRE(modId > 0);
        REQUIRE(tr.addCvLink(modId, fxIdx, 1) == 0);                              // drives the effect: stays
        REQUIRE(tr.addCvLinkToTarget(modId, 1 /* Instrument */, -1, -1, 0) == 1); // drives the instrument: goes
        REQUIRE(tr.automationLaneCount() == 3);
        REQUIRE(tr.cvLinkCount() == 2);

        CHECK(tr.devices().clearInstrument());
        CHECK(tr.automationLaneCount() == 2);
        int32_t tgt = -1, dev = -9, par = -9, pts = 0;
        REQUIRE(tr.automationLane(0).info(&tgt, &dev, &par, &pts));
        CHECK(tgt == 0); // the track's Volume lane stayed
        REQUIRE(tr.automationLane(1).info(&tgt, &dev, &par, &pts));
        CHECK((tgt == 2 && dev == fxIdx && par == 0 && pts == 2)); // the effect's lane kept its device and points
        CHECK(tr.cvLinkCount() == 1);
        CHECK((tr.cvLink(0).targetKind() == 0 && tr.cvLink(0).device() == fxIdx)); // the effect's link stayed

        CHECK(eng.history().undo()); // puts the instrument, its lane and its link back
        CHECK(tr.devices().instrument().isValid());
        CHECK(tr.automationLaneCount() == 3);
        CHECK(tr.cvLinkCount() == 2);
        CHECK(eng.history().redo());
        CHECK(!tr.devices().instrument().isValid());
        CHECK(tr.automationLaneCount() == 2);
        CHECK(tr.cvLinkCount() == 1);
    }

    SECTION("Clearing an Instrument Rack drops the lanes inside it") {
        nota::Engine eng;
        auto tr = eng.tracks().addInstrumentRack();
        REQUIRE(tr.isValid());
        auto rack = tr.devices().instrument().asRack();
        REQUIRE(rack.isValid());
        const int32_t c0 = rack.addChain(6); // VoltSynth
        REQUIRE(c0 >= 0);
        REQUIRE(tr.addAutomationLane(0 /* Volume */, -1, -1) == 0);
        REQUIRE(tr.addNestedAutomationLane(3 /* PluginParam */, -1, c0, -1, 0, "") == 1);

        CHECK(tr.devices().clearInstrument());
        CHECK(tr.automationLaneCount() == 1);
        int32_t tgt = -1, dev = -9, par = -9, pts = 0;
        CHECK(tr.automationLane(0).info(&tgt, &dev, &par, &pts));
        CHECK(tgt == 0);
        CHECK(eng.history().undo());
        CHECK(tr.automationLaneCount() == 2);
        CHECK(eng.history().redo());
        CHECK(tr.automationLaneCount() == 1);
    }

    SECTION("A dropped param-source link returns its surviving target to its base") {
        nota::Engine eng;
        eng.transport().setMetronome(false);
        auto tr = eng.tracks().addInstrumentRack();
        REQUIRE(tr.isValid());
        auto rack = tr.devices().instrument().asRack();
        REQUIRE(rack.isValid());
        const int32_t c0 = rack.addChain(6); // VoltSynth
        REQUIRE(c0 >= 0);
        auto rChain = rack.chain(c0);
        REQUIRE(rChain.isValid());
        const int32_t rackFx = rChain.addDevice(0); // EQ inside the rack: its param is the link's source
        REQUIRE(rackFx == 0);
        rChain.deviceParamSet(rackFx, 1, rChain.deviceParamMax(rackFx, 1)); // source at max: mv = 1
        const int32_t fxIdx = tr.devices().add("eq"); // EQ on the track: survives the rack and is the target
        REQUIRE(fxIdx == 0);
        auto fx = tr.devices().device(fxIdx);
        REQUIRE(fx.isValid());
        const float base = 0.25f;
        fx.parameter(1).set(base);

        nota::engine::ModulatorSettings settings{};
        settings.waveform = 3; // square: +depth from the first beat
        settings.depth = 1.0f;
        const int32_t modId = tr.addModulator(0 /* LFO */, settings);
        REQUIRE(modId > 0);
        REQUIRE(tr.addNestedCvLink(
                    1 /* Param source */, 0, -1, c0, rackFx, 1, 0 /* Device target */, -1, fxIdx, -1, -1, 1) == 0);

        // One block of playback drives the target away from its base through the link.
        eng.transport().seekBeats(0.0);
        eng.transport().play();
        std::vector<float> buf(256, 0.0f);
        eng.diagnostics().renderOffline(buf.data(), 128, 48000.0);
        eng.transport().stop();
        REQUIRE(std::fabs(fx.parameter(1).get() - base) > 1e-3f);

        CHECK(tr.devices().clearInstrument());
        CHECK(tr.cvLinkCount() == 0);
        CHECK_THAT(fx.parameter(1).get(), Catch::Matchers::WithinAbs(base, 1e-4f));
    }

    SECTION("MIDI effects group into a rack on an empty instrument track") {
        nota::Engine eng;
        auto tr = eng.tracks().addEmptyInstrument();
        auto chain = tr.devices();
        REQUIRE(chain.addMidiEffect("arpeggiator") == 0);
        REQUIRE(chain.addMidiEffect("arpeggiator") == 1);
        CHECK(chain.groupDevices(0, 2, true, -1, 0) == -2);     // there is no instrument to take in
        CHECK(chain.groupDevices(0, 2, false, -1, 0) == -1000); // kMidiRackBase - 0
        CHECK(chain.midiEffectCount() == 1);
        CHECK(!chain.instrument().isValid());
        auto rackDev = chain.midiEffect(0);
        CHECK((rackDev.isValid() && rackDev.asRack().isValid() && rackDev.asRack().chainCount() == 1));

        // The MIDI rack still renders silence safely on a track with no instrument.
        eng.transport().setMetronome(false);
        eng.transport().seekBeats(0.0);
        eng.transport().play();
        std::vector<float> buf(256, 0.0f);
        eng.diagnostics().renderOffline(buf.data(), 128, 48000.0);
        CHECK(bufferRms(buf) == 0.0);
        eng.transport().stop();

        int32_t dropped = 0;
        CHECK(chain.ungroupRack(nota::engine::DeviceFamily::MidiEffect, 0, &dropped) == 2);
        CHECK(chain.midiEffectCount() == 2);
    }

    SECTION("Session clips keep advancing after clearing the instrument") {
        nota::Engine eng;
        auto sess = eng.session();
        const int32_t scIdx = sess.addScene();
        REQUIRE(scIdx >= 0);
        auto tr = eng.tracks().addInstrument("volt");
        auto slot = sess.slot(tr.id(), scIdx);
        REQUIRE(slot.addMidiClip(4.0));
        eng.transport().setBpm(120.0);
        eng.transport().setMetronome(false);
        slot.launch();
        std::vector<float> buf(512, 0.0f);
        eng.diagnostics().renderOffline(buf.data(), 256, 48000.0);
        REQUIRE(slot.playingSlotOnTrack() == scIdx);
        const double beforeClear = slot.positionOnTrack();
        CHECK(beforeClear > 0.0);

        // Clearing the instrument while playing must not freeze the Session clock.
        REQUIRE(tr.devices().clearInstrument());
        for (int i = 0; i < 4; ++i) eng.diagnostics().renderOffline(buf.data(), 256, 48000.0);
        CHECK(slot.positionOnTrack() > beforeClear);
        eng.transport().stop();
    }
}

} // namespace
