// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/dsp/Device.h"
#include "nota/dsp/Instrument.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/engine/NotaEngine.h"

#include <array>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace {
class StubHostedEffect final : public nota::dsp::Device {
  public:
    explicit StubHostedEffect(std::string id) : id_(std::move(id)) {}
    void setSampleRate(double, int32_t) override {}
    void process(float*, int32_t) override {}
    std::string pluginIdentifier() const override { return id_; }
    std::shared_ptr<Device> clone() const override { return std::make_shared<StubHostedEffect>(id_); }

  private:
    std::string id_;
};

class StubHostedInstrument final : public nota::dsp::Instrument {
  public:
    explicit StubHostedInstrument(std::string id) : id_(std::move(id)) {}
    void setSampleRate(double) override {}
    void noteOn(int32_t, float) override {}
    void noteOff(int32_t) override {}
    void allNotesOff() override {}
    void render(float*, int32_t) override {}
    int32_t kind() const override { return -1; }
    std::string pluginIdentifier() const override { return id_; }
    std::shared_ptr<Instrument> clone() const override { return std::make_shared<StubHostedInstrument>(id_); }

  private:
    std::string id_;
};

class RecordingHost final : public nota::dsp::IPluginHost {
  public:
    std::vector<std::string> requests;
    bool returnStubs = false;
    int pending = 0;
    int serviced = 0;
    int workgroups = 0;
    using Instrument = std::shared_ptr<nota::dsp::Instrument>;
    using Effect = std::shared_ptr<nota::dsp::Device>;
    Instrument createInstrument(int32_t index, double, int32_t) override {
        requests.push_back(std::to_string(index));
        return returnStubs ? std::make_shared<StubHostedInstrument>("INST-" + std::to_string(index)) : Instrument{};
    }
    Effect createEffect(int32_t index, double, int32_t) override {
        requests.push_back("FX-" + std::to_string(index));
        return returnStubs ? std::make_shared<StubHostedEffect>("FX-" + std::to_string(index)) : Effect{};
    }
    Instrument createInstrumentById(const std::string& id, double, int32_t) override {
        requests.push_back(id);
        return returnStubs ? std::make_shared<StubHostedInstrument>(id) : Instrument{};
    }
    Effect createEffectById(const std::string& id, double, int32_t) override {
        requests.push_back(id);
        return returnStubs ? std::make_shared<StubHostedEffect>(id) : Effect{};
    }
    Effect createMissingEffect(const std::string&, const std::string&, double, int32_t) override { return {}; }
    Instrument createMissingInstrument(const std::string&, const std::string&, double, int32_t) override { return {}; }
    nota::dsp::PluginLoadsServiced servicePluginLoads() override {
        ++serviced;
        if (pending > 0) --pending;
        return {};
    }
    int32_t pendingPluginLoads() const override { return pending; }
    void setPluginAutoloadScope(bool) override {}
    std::string takeFrozenPluginNotice() override { return {}; }
    void setAudioWorkgroup(void*) override { ++workgroups; }
    void pumpMessageThreadIfNeeded() override {}
};

// A v4 rack blob with one chain. The outer rack contains another rack, the inner one two hosted IDs.
std::vector<uint8_t> rackBlob(const std::vector<uint8_t>& child = {}) {
    std::vector<uint8_t> bytes;
    const auto word = [&](uint32_t value) {
        for (int i = 0; i < 4; ++i) bytes.push_back(static_cast<uint8_t>(value >> (8 * i)));
    };
    word(0x314b524e);
    word(4);
    for (int i = 0; i < 8; ++i) word(0);
    word(0); // mappings
    word(1); // chains
    word(0x3f800000);
    word(0);
    bytes.insert(bytes.end(), 2, 0);
    word(UINT32_MAX);
    if (!child.empty()) {
        word(4); // drum rack
        word(static_cast<uint32_t>(child.size()));
        bytes.insert(bytes.end(), child.begin(), child.end());
        word(0);
    } else {
        word(UINT32_MAX);
        word(1);
        bytes.push_back('I');
        word(0);
        word(1);
        word(UINT32_MAX);
        bytes.push_back(0);
        word(1);
        bytes.push_back('E');
        word(0);
        word(0);
    }
    return bytes;
}

TEST_CASE("Explicit hosts stay local to their engines during rack restore and load servicing") {
    const auto a = std::make_shared<RecordingHost>();
    const auto b = std::make_shared<RecordingHost>();
    nota::Engine first(a);
    const auto track = first.tracks().addInstrumentRack();
    auto rack = track.devices().instrument();
    const auto state = rackBlob(rackBlob());
    const auto restore = [&](nota::Engine::Device device) {
        REQUIRE(device.pluginSetState(state.data(), static_cast<int32_t>(state.size())));
    };
    {
        nota::Engine second(b);
        restore(rack);
        CHECK(a->requests == std::vector<std::string>{"I", "E"});
        CHECK(b->requests.empty());
        restore(second.tracks().addInstrumentRack().devices().instrument());
        CHECK(b->requests == std::vector<std::string>{"I", "E"});
        a->pending = 2;
        b->pending = 1;
    }
    CHECK(b->workgroups == 0);
    restore(rack);
    CHECK(a->requests.size() == 4);
    CHECK_FALSE(first.tracks().addPluginInstrument(42).isValid());
    CHECK(a->requests.back() == "42");
    CHECK(first.diagnostics().waitPluginLoads(0) == 1);
    CHECK(first.diagnostics().waitPluginLoads(0) == 0);
    CHECK(a->serviced == 2);
    CHECK(b->pending == 1);
    CHECK(b->serviced == 0);
    const auto copy = first.tracks().duplicate(track.id());
    REQUIRE(copy > 0);
    REQUIRE(first.history().undo());
    CHECK_FALSE(first.tracks().byId(copy).isValid());
    REQUIRE(first.history().redo());
    REQUIRE(first.tracks().byId(copy).isValid());
    a->requests.clear();
    restore(first.tracks().byId(copy).devices().instrument());
    CHECK(a->requests == std::vector<std::string>{"I", "E"});
    CHECK(b->requests.size() == 2);
    REQUIRE(first.tracks().addBuiltinInstrument(0).isValid());
    std::array<float, 512> audio{};
    first.diagnostics().renderOffline(audio.data(), 256, 48000.0);
}

TEST_CASE("Grouping hosted devices into racks preserves restoreHost on immediate duplication") {
    const auto host = std::make_shared<RecordingHost>();
    host->returnStubs = true;
    nota::Engine engine(host);

    // 1. Effect rack grouped from a hosted effect, then immediately duplicated.
    auto audioTrack = engine.tracks().addAudio();
    REQUIRE(audioTrack.devices().addPlugin(7) == 0);
    REQUIRE(audioTrack.devices().groupDevices(-1, 0, false, 0, 1) == 0);
    host->requests.clear();
    const int32_t dupIdx = audioTrack.devices().duplicate(0);
    REQUIRE(dupIdx == 1);
    CHECK(host->requests == std::vector<std::string>{"FX-7"});

    // 2. Instrument rack grouped from a hosted instrument + effect, then immediately copied & pasted.
    auto instTrack = engine.tracks().addPluginInstrument(11);
    REQUIRE(instTrack.isValid());
    REQUIRE(instTrack.devices().addPlugin(13) == 0);
    REQUIRE(instTrack.devices().groupDevices(-1, 0, true, 0, 1) == -1);
    host->requests.clear();
    auto otherTrack = engine.tracks().addEmptyInstrument();
    REQUIRE(instTrack.devices().copyInstrument());
    CHECK(host->requests == std::vector<std::string>{"INST-11", "FX-13"});
    host->requests.clear();
    REQUIRE(otherTrack.devices().pasteInstrument() >= 0);
    CHECK(host->requests == std::vector<std::string>{"INST-11", "FX-13"});
}
} // namespace
