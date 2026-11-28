// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Engine — lifecycle, audio/MIDI device config, preview, tone/transport setters, immutable-graph publish/clone/undo/reset, post-fader meters. Definitions of the rest of the class live in the sibling Engine_*.cpp slices.

#include "Engine.h"
#include "RenderRoutingPlan.h"
#include "TimelineIndex.h"
#include "dsp/core/ScratchArena.h"
#include "devices/effects/Eq.h"
#include "devices/racks/RackCore.h"
#include "devices/racks/MidiRack.h"
#include "audio_io/AudioBackendFactory.h"
#include "media/AudioFile.h"
#include "bridge/PluginHostBridge.h"
#include "media/WarpStream.h" // complete ClipWarpStream for wb_.stream (unique_ptr) destruction

#include <algorithm>
#include <chrono>
#include <cmath>
#include <utility>

namespace nota {

Engine::Engine()
    : backend_(createAudioBackend()), config_(loadAudioConfig()), // M7-1: persisted device/rate/buffer
      midiConfig_(loadMidiConfig()),                              // M7-2: persisted MIDI input selection
      midiInput_(std::make_unique<MidiInput>()), gamepadInput_(std::make_unique<GamepadInput>()),
      authoring_(std::make_shared<Graph>()) {
    authoring_->masterTrack = std::make_shared<Track>(kMasterTrackId, TrackType::Audio);
    scratch_.assign(kMaxBlock * 2, 0.0f);
    mixTmp_.assign(kMaxBlock * 2, 0.0f);
    monitorHwBuf_.assign(static_cast<size_t>(kMaxBlock) * kMaxInputChannels, 0.0f); // every carried column (specs/086)
    clipEnvScratch_.assign(kMaxBlock * 2, 0.0f);
    for (auto& b : returnBus_) b.assign(kMaxBlock * 2, 0.0f); // M6-1 send buses
    for (auto& b : groupBus_) b.assign(kMaxBlock * 2, 0.0f);  // group submix buses
    for (auto& b : routeBus_) b.assign(kMaxBlock * 2, 0.0f);  // Phase B route buses (double-buffered)
    for (auto& b : routeBusNext_) b.assign(kMaxBlock * 2, 0.0f);
    for (auto& b : routeBusPre_) b.assign(kMaxBlock * 2, 0.0f); // Phase D pre-FX tap
    for (auto& b : routeBusPreNext_) b.assign(kMaxBlock * 2, 0.0f);
    silentKey_.assign(kMaxBlock * 2, 0.0f); // the key of a part that is gone (specs/050)
    for (auto& b : trackTapRing_) b.assign(static_cast<size_t>(kTrackTapRingFrames) * 2, 0.0f); // #563
    for (auto& s : trackTapRingTrack_) s = -1;
    ensureRenderScratch(authoring_->tracks.size());
    graphHist_.publish(authoring_);
    hybrid_ = std::make_unique<HybridBufferController>(*this);
    hybrid_->onGraphChanged(authoring_);
    installRackPluginFactory(); // lets rack blobs rebuild hosted-plugin children on load
    // MIDI out (specs/115): test ports' outputs are the engine's, the rest the service opens.
    midiOut_.setTestHooks(
        [this](const std::string& uid, const uint8_t* d, int32_t n, uint64_t due) { return deliverTestMidi(uid, d, n, due); },
        [this](const std::string& uid) {
            std::lock_guard lk(testPortsMx_);
            for (const auto& t : testMidiPorts_)
                if ("test:" + t->name == uid) return !t->removed.load(std::memory_order_relaxed);
            return false;
        });
}

Engine::~Engine() {
    cancelWarpJob(); // a background warp build must not outlive the engine
    if (hybrid_) hybrid_->setStopped();
    syncStreamingPlaybackState(false);
    stop();
    if (input_) input_->stop(); // monitoring can keep the capture device open until teardown
}

bool Engine::start() {
    if (backend_->isRunning()) return true;
    // The audio system the config asks for (specs/049): ASIO only where the build has it.
    const AudioSystem wanted = asioSupported() ? config_.audioSystem : AudioSystem::Wasapi;
    // A driver that went silent while running isn't retried by the restart its failure
    // triggers — it could start, stay silent and fail again forever. That restart runs
    // WASAPI; the next apply (the user's) tries ASIO again.
    const std::string skipAsio = std::exchange(asioSkipOnce_, std::string{});
    const bool skipping = wanted == AudioSystem::Asio && !skipAsio.empty();
    const AudioSystem first = skipping ? AudioSystem::Wasapi : wanted;
    if (first != activeSystem_) {
        backend_ = createAudioBackend(first);
        activeSystem_ = first;
    }
    audioFallbackReason_ = skipping ? skipAsio : std::string{};
    transport_.setSampleRate(backend_->sampleRate() > 0 ? backend_->sampleRate() : 44100.0);
    BackendConfig bc;
    bc.device = resolveAudioDeviceId(config_.outputDeviceUid, /*inputScope=*/false);
    bc.sampleRate = config_.sampleRate;
    bc.bufferFrames = config_.bufferFrames;
    bc.wasapiExclusive = config_.wasapiExclusive;
    bc.asioDriverClsid = config_.asioDriverClsid;
    bc.asioDriverName = config_.asioDriverName;
    bc.asioOutputPair = config_.asioOutputPair;
    bc.asioInputPair = config_.asioInputPair;
    if (skipping) { // the fallback runs on the system default device
        bc = BackendConfig{};
        bc.device = resolveAudioDeviceId(std::string{}, /*inputScope=*/false);
    }
    backend_->setXrunCallback([this] { notifyXrun(); }); // device dropouts (M7-8)
    // The device rate is only known once the backend is open, so the nodes are re-prepared
    // after it starts. Until then the callback must stay out of the graph: prepare()
    // reallocates buffers (and hosted plugins run prepareToPlay) the audio thread would read.
    renderSuspended_.store(true, std::memory_order_seq_cst);
    // A previous device's callback may still be inside render() — an ASIO driver given up on
    // while a plug-in stalled. Re-preparing the nodes under it would corrupt them: wait for it
    // to leave, and if it never does, stay off rather than run two renders over one graph.
    for (int i = 0; i < 2000 && rendersInFlight_.load(std::memory_order_seq_cst) > 0; ++i)
        std::this_thread::sleep_for(std::chrono::milliseconds(1));
    if (rendersInFlight_.load(std::memory_order_seq_cst) > 0) {
        audioFallbackReason_ = "a plug-in stopped responding inside the audio callback — restart Nota";
        return false;
    }
    bool ok = backend_->start([this](float* main, float* cue, int32_t n) { render(main, cue, n); }, bc);
    if (!ok && activeSystem_ == AudioSystem::Asio) {
        // FR-011: a missing, busy or broken ASIO driver never leaves Nota silent — run WASAPI
        // on the system default device and say why. The saved choice stays ASIO, so the next
        // apply (or launch) tries the driver again.
        const char* why = backend_->fallbackReason();
        audioFallbackReason_ = why && *why ? why : "the driver didn't start";
        backend_ = createAudioBackend(AudioSystem::Wasapi);
        activeSystem_ = AudioSystem::Wasapi;
        BackendConfig fallback;
        fallback.device = resolveAudioDeviceId(std::string{}, /*inputScope=*/false);
        backend_->setXrunCallback([this] { notifyXrun(); });
        ok = backend_->start([this](float* main, float* cue, int32_t n) { render(main, cue, n); }, fallback);
    }
    monitorSharedClock_.store(ok && backend_->sharesInputClock(), std::memory_order_relaxed);
    if (ok && outputRoutingSet_) backend_->setOutputRouting(outputRouting_); // specs/089
    if (ok) {
        transport_.setSampleRate(backend_->sampleRate());
        propagateSampleRate(backend_->sampleRate()); // re-prepare every node (incl. master + racks) at the new rate
        reconfigureAllWarpStreams();                 // warp transpose + window sizes depend on the device SR
        recomputePdc();                              // latencies are known once plugins are prepared
    }
    // Plug-ins with real-time threads of their own, and the render pool, join the device's IO
    // workgroup (#436).
    void* const wg = ok ? backend_->ioWorkgroup() : nullptr;
    setPluginAudioWorkgroup(wg);
    const int32_t bf = ok ? backend_->bufferFrames() : 0;
    if (ok && bf > preparedBlockCap_) ensureBlockCapacity(std::min(bf, kMaxBlock));
    if (pool_)
        pool_->setWorkgroup(wg, wg && bf > 0 && backend_->sampleRate() > 0 ? 1e9 * bf / backend_->sampleRate() : 0.0);
    renderSuspended_.store(false, std::memory_order_release);
    if (ok) openMidiInput();
    return ok;
}

// Re-prepare every sound-processing node at the device sample rate. Called on
// start and after a backend restart (device / rate change) so hosted plugins —
// which cache their rate at prepareToPlay — don't keep running at the old rate
// (a rate mismatch makes them play sharp/fast and inharmonic). Racks forward the
// rate to their chain children; the master track lives outside `tracks`, so it
// must be re-rated explicitly.
void Engine::propagateSampleRate(double sr) {
    if (sr <= 0.0) sr = 44100.0;
    auto rate = [&](Track& t) {
        if (t.instrument) t.instrument->setSampleRate(sr);
        for (auto& d : t.devices)
            if (d) d->setSampleRate(sr, kMaxBlock);
        for (auto& m : t.midiEffects)
            if (m) m->setSampleRate(sr, kMaxBlock);
    };
    for (auto& t : authoring_->tracks)
        if (t) rate(*t);
    if (authoring_->masterTrack) rate(*authoring_->masterTrack);
    if (authoring_) ensureRenderScratch(authoring_->tracks.size());
    preparedSR_ = sr; // the offline render re-prepares only when this changes
}

// Connect hardware MIDI controllers (honouring the user's disabled set). Each source has
// its own MPE decoder (channel state is per controller); notes and expression go into the
// live queue, CC + note-on also to MIDI learn — unless a control surface claims the message
// (specs/051), which sends it to the surface queue instead.
void Engine::openMidiInput() {
    for (int32_t i = 0; i < MidiInput::kMaxSources; ++i) {
        mpeSinks_[static_cast<size_t>(i)].e = this;
        mpeSinks_[static_cast<size_t>(i)].source = i;
    }
    for (auto& m : mpeInputs_) m.configure(midiConfig_.mpe, midiConfig_.mpeBendRange);
    midiInput_->open([this](int32_t source, int32_t status, int32_t channel, int32_t d1,
                         int32_t d2) { onMidiMessage(source, status, channel, d1, d2); },
        [this](int32_t source, const uint8_t* data, int32_t len) { onMidiSysex(source, data, len); },
        midiConfig_.disabledInputUids);
    midiSourceUids_ = midiInput_->sourceUids(); // tracks filter by source index (specs/086)
    resolveAllMidiInputs(); // indices move when inputs come and go: every track picks its list up again by uid
}

void Engine::onMidiMessage(int32_t source, int32_t status, int32_t channel, int32_t d1, int32_t d2) {
    midiSurface_.route(
        source, status, channel, d1, d2,
        [&] {
            const size_t s = static_cast<size_t>(std::clamp(source, 0, MidiInput::kMaxSources - 1));
            mpeSinks_[s].e = this; // also before the inputs were ever opened (tests, offline engines)
            mpeSinks_[s].source = static_cast<int32_t>(s);
            mpeSinks_[s].channel = std::clamp(channel, 0, 15);
            mpeInputs_[s].message(status, channel, d1, d2, mpeSinks_[s]);
        },
        // Surface CC + note-on to the UI for MIDI-learn (drop silently if the queue is full —
        // learn is best-effort and must never block the MIDI thread).
        [&](int32_t kind, int32_t ch, int32_t number, int32_t value) { midiControl_.push({kind, ch, number, value}); });
}

int32_t Engine::midiSourceOfUid(const std::string& uid) const {
    if (uid.empty()) return -1;
    for (size_t i = 0; i < midiSourceUids_.size(); ++i)
        if (midiSourceUids_[i] == uid) return static_cast<int32_t>(i);
    if (uid.rfind("source:", 0) == 0) { // a bare index (Engine::setTrackMidiInput)
        const int32_t s = std::atoi(uid.c_str() + 7);
        return s >= 0 && s < MidiInput::kMaxSources ? s : -1;
    }
    if (uid.rfind("test:", 0) == 0) { // a test port is an input like any other (specs/115)
        std::lock_guard lk(testPortsMx_);
        for (const auto& t : testMidiPorts_)
            if ("test:" + t->name == uid && !t->removed.load(std::memory_order_relaxed)) return t->source;
    }
    return -1;
}

std::string Engine::uidOfMidiSource(int32_t source) const {
    if (source < 0) return {};
    if (static_cast<size_t>(source) < midiSourceUids_.size()) return midiSourceUids_[static_cast<size_t>(source)];
    std::lock_guard lk(testPortsMx_);
    for (const auto& t : testMidiPorts_)
        if (t->source == source && !t->removed.load(std::memory_order_relaxed)) return "test:" + t->name;
    return {};
}

void Engine::resolveAllMidiInputs() {
    if (!authoring_) return;
    for (auto& t : authoring_->tracks)
        if (t && t->type() == TrackType::Instrument && !t->midiInputAll) publishTrackMidiInput(*t, resolveMidiInput(*t));
}

void Engine::onMidiSysex(int32_t source, const uint8_t* data, int32_t len) { midiSurface_.pushSysex(source, data, len); }

const std::vector<MidiInput::PortInfo>& Engine::midiPorts() {
    midiPortRows_ = midiInput_ ? midiInput_->ports() : std::vector<MidiInput::PortInfo>{};
    std::lock_guard lk(testPortsMx_);
    for (const auto& t : testMidiPorts_)
        if (!t->removed.load(std::memory_order_relaxed))
            midiPortRows_.push_back({t->source, "test:" + t->name, t->name, "test:" + t->name});
    return midiPortRows_;
}

const std::vector<MidiOutput::Destination>& Engine::midiOutputPorts() {
    midiOutputRows_ = MidiOutput::list();
    std::lock_guard lk(testPortsMx_);
    for (const auto& t : testMidiPorts_)
        if (!t->removed.load(std::memory_order_relaxed)) midiOutputRows_.push_back({"test:" + t->name, t->name});
    return midiOutputRows_;
}

namespace {
std::atomic<uint32_t> gTestPortsGen{0};
} // namespace

uint32_t Engine::testPortsGeneration() { return gTestPortsGen.load(std::memory_order_relaxed); }

bool Engine::deliverTestMidi(const std::string& outputUid, const uint8_t* data, int32_t len, uint64_t dueNs) {
    if (outputUid.rfind("test:", 0) != 0 || !data || len <= 0) return false;
    std::lock_guard lk(testPortsMx_);
    for (auto& t : testMidiPorts_)
        if ("test:" + t->name == outputUid) {
            if (t->removed.load(std::memory_order_relaxed)) return false; // unplugged
            t->sent.write(data, static_cast<size_t>(len));
            std::lock_guard lg(t->logMx);
            t->log.push_back({dueNs, std::vector<uint8_t>(data, data + len)});
            return true;
        }
    return false;
}

bool Engine::removeTestMidiPort(const std::string& name) {
    std::lock_guard lk(testPortsMx_);
    for (auto& t : testMidiPorts_)
        if (t->name == name && !t->removed.exchange(true)) {
            gTestPortsGen.fetch_add(1, std::memory_order_relaxed);
            return true;
        }
    return false;
}

int32_t Engine::readTestMidiOutput(const std::string& name, uint8_t* bytes, int32_t bytesCap, uint64_t* dueNs,
    int32_t* lens, int32_t maxMsgs) {
    if (!bytes || !lens || maxMsgs <= 0 || bytesCap <= 0) return 0;
    midiOut_.pump(); // what External MIDI tracks rendered, delivered now (offline renders don't wait)
    std::lock_guard lk(testPortsMx_);
    for (auto& t : testMidiPorts_) {
        if (t->name != name) continue;
        std::lock_guard lg(t->logMx);
        int32_t n = 0, used = 0;
        while (n < maxMsgs && !t->log.empty()) {
            const auto& m = t->log.front();
            const auto len = static_cast<int32_t>(m.bytes.size());
            if (used + len > bytesCap) break;
            std::copy(m.bytes.begin(), m.bytes.end(), bytes + used);
            used += len;
            lens[n] = len;
            if (dueNs) dueNs[n] = m.dueNs;
            ++n;
            t->log.pop_front();
        }
        return n;
    }
    return 0;
}

bool Engine::midiSend(const std::string& outputUid, const uint8_t* data, int32_t len) {
    if (!data || len <= 0) return false;
    // An Identity Request (F0 7E <id> 06 01 F7) lets the reply in from every input paired
    // with this output, claimed or not (specs/051 research R5).
    for (int32_t i = 0; i + 5 < len; ++i)
        if (data[i] == 0xF0 && data[i + 1] == 0x7E && data[i + 3] == 0x06 && data[i + 4] == 0x01 && data[i + 5] == 0xF7)
            for (const auto& p : midiPorts())
                if (p.outputUid == outputUid) midiSurface_.armIdentity(p.source);
    // Through the MIDI out thread's outputs (specs/115 R3): a port that is both a controller's
    // feedback and an External MIDI destination is opened once (WinMM opens it exclusively).
    return midiOut_.sendControl(outputUid, data, len);
}

// ---- External MIDI (specs/115) ------------------------------------------------------------------

// Before a graph goes live: its External MIDI instances learn the block clock. After: the MIDI out
// thread gets the list, and lets go (releasing their notes) of the ones that left.
void Engine::syncExternalMidi(const Graph& g) {
    std::vector<MidiOutService::Route> routes;
    for (const auto& t : g.tracks)
        if (t && t->instrument && t->instrument->kind() == ExternalMidi::kKind) {
            auto em = std::static_pointer_cast<ExternalMidi>(t->instrument);
            em->attachClock(&midiClock_);
            routes.push_back({t->id(), std::move(em)});
        }
    externalMidiRouted_ = !routes.empty();
    midiOut_.setRoutes(std::move(routes));
}

int32_t Engine::addExternalMidiTrack() {
    auto g = std::make_shared<Graph>(*authoring_);
    const int32_t id = nextTrackId_++;
    auto track = std::make_shared<Track>(id, TrackType::Instrument);
    auto inst = std::make_shared<ExternalMidi>();
    inst->setSampleRate(transport_.sampleRate() > 0 ? transport_.sampleRate() : 44100.0);
    track->instrument = inst;
    g->tracks.push_back(track);
    publish(g);
    return id;
}

std::shared_ptr<const ExternalMidi> Engine::externalMidiAt(int32_t trackId) const {
    auto t = findTrackAuthoring(trackId);
    if (!t || !t->instrument || t->instrument->kind() != ExternalMidi::kKind) return nullptr;
    return std::static_pointer_cast<const ExternalMidi>(t->instrument);
}

bool Engine::setExternalMidi(int32_t trackId, const std::string& uid, int32_t channel, const std::string& name,
    const std::string& roleId) {
    auto t = findTrackAuthoring(trackId);
    if (!t || !t->instrument || t->instrument->kind() != ExternalMidi::kKind || channel < 0 || channel > 16) return false;
    const auto& cur = static_cast<const ExternalMidi&>(*t->instrument);
    if (cur.outputUid() == uid && cur.channel() == channel && cur.outputName() == name && cur.roleId() == roleId) return true;
    auto next = std::make_shared<ExternalMidi>(uid, channel, name, roleId);
    next->setSampleRate(transport_.sampleRate() > 0 ? transport_.sampleRate() : 44100.0);
    next->folded = cur.folded;
    next->presetTag = cur.presetTag;
    next->setBypassed(cur.bypassed());
    return replaceTrackInstrument(trackId, std::move(next));
}

bool Engine::setMidiRoles(std::vector<MidiOutputRole> roles) {
    if (roles == midiRoles()) return true;
    auto g = std::make_shared<Graph>(*authoring_);
    g->midiRoles = roles.empty() ? nullptr : std::make_shared<const std::vector<MidiOutputRole>>(std::move(roles));
    publish(g);
    return true;
}

// FR-015, FR-016: with the transport stopped, the role and every track that follows it move to
// the new output together. Each such track gets a new External MIDI instance (channel and
// settings kept); the old instances leaving the graph release their notes at the old output.
bool Engine::rebindMidiRole(const std::string& roleId, const std::string& uid, const std::string& name) {
    if (transport_.uiIsPlaying()) return false;
    auto roles = midiRoles(); // a copy: the graph's table is immutable
    auto it = std::find_if(roles.begin(), roles.end(), [&](const MidiOutputRole& r) { return r.id == roleId; });
    if (it == roles.end()) return false;
    it->outputUid = uid;
    it->outputName = name;
    auto g = std::make_shared<Graph>(*authoring_);
    g->midiRoles = std::make_shared<const std::vector<MidiOutputRole>>(std::move(roles));
    const double sr = transport_.sampleRate() > 0 ? transport_.sampleRate() : 44100.0;
    for (auto& t : g->tracks) {
        if (!t || !t->instrument || t->instrument->kind() != ExternalMidi::kKind) continue;
        const auto& cur = static_cast<const ExternalMidi&>(*t->instrument);
        if (cur.roleId() != roleId) continue;
        auto next = std::make_shared<ExternalMidi>(uid, cur.channel(), name, roleId);
        next->setSampleRate(sr);
        next->folded = cur.folded;
        next->presetTag = cur.presetTag;
        next->setBypassed(cur.bypassed());
        t = cloneTrack(*t);
        t->instrument = std::move(next);
    }
    publish(g);
    return true;
}

int32_t Engine::externalMidiStatus(int32_t trackId) const {
    auto t = findTrackAuthoring(trackId);
    if (!t || !t->instrument || t->instrument->kind() != ExternalMidi::kKind) return -1;
    return static_cast<const ExternalMidi&>(*t->instrument).status.load(std::memory_order_relaxed);
}

uint32_t Engine::externalMidiDropped(int32_t trackId) const {
    auto t = findTrackAuthoring(trackId);
    if (!t || !t->instrument || t->instrument->kind() != ExternalMidi::kKind) return 0;
    return static_cast<const ExternalMidi&>(*t->instrument).dropped.load(std::memory_order_relaxed);
}

int32_t Engine::addTestMidiPort(const std::string& name) {
    if (name.empty()) return -1;
    {
        std::lock_guard lk(testPortsMx_);
        for (const auto& t : testMidiPorts_)
            if (t->name == name) {
                if (t->removed.exchange(false)) gTestPortsGen.fetch_add(1, std::memory_order_relaxed); // plugged back in
                return t->source;
            }
    }
    // Take the highest source index no real or test port uses (a removed test port keeps its).
    std::array<bool, MidiInput::kMaxSources> used{};
    for (const auto& p : midiPorts())
        if (p.source >= 0 && p.source < MidiInput::kMaxSources) used[static_cast<size_t>(p.source)] = true;
    std::lock_guard lk(testPortsMx_);
    for (const auto& t : testMidiPorts_)
        if (t->source >= 0 && t->source < MidiInput::kMaxSources) used[static_cast<size_t>(t->source)] = true;
    for (int32_t s = MidiInput::kMaxSources - 1; s >= 0; --s) {
        if (used[static_cast<size_t>(s)]) continue;
        auto t = std::make_unique<TestMidiPort>();
        t->name = name;
        t->source = s;
        testMidiPorts_.push_back(std::move(t));
        return s;
    }
    return -1;
}

bool Engine::injectTestMidi(int32_t source, const uint8_t* data, int32_t len) {
    if (!data || len <= 0) return false;
    std::lock_guard lk(testPortsMx_);
    for (auto& t : testMidiPorts_)
        if (t->source == source && !t->removed.load(std::memory_order_relaxed)) {
            t->parser.feed(
                data, static_cast<size_t>(len),
                [&](int status, int channel, int d1, int d2) { onMidiMessage(source, status, channel, d1, d2); },
                [&](const uint8_t* sx, int32_t n) { onMidiSysex(source, sx, n); });
            return true;
        }
    return false;
}

int32_t Engine::takeTestMidiSent(int32_t source, uint8_t* out, int32_t cap) {
    std::lock_guard lk(testPortsMx_);
    for (auto& t : testMidiPorts_)
        if (t->source == source) return t->sent.take(out, cap);
    return 0;
}

int32_t Engine::pollControlEvents(ControlEvent* out, int32_t max) {
    if (!out || max <= 0) return 0;
    int32_t n = 0;
    ControlEvent ev;
    while (n < max && midiControl_.pop(ev)) out[n++] = ev;
    return n;
}

// --- gamepad input (live note source) ----------------------------------------
// Polling pass-throughs; the mapping from a pad button to a note happens in the
// UI layer (MainWindow.Gamepad.cs) which then calls noteOn()/noteOff() exactly
// as the computer keyboard does.

void Engine::startGamepadInput() {
    if (gamepadInput_) gamepadInput_->start();
}
void Engine::stopGamepadInput() {
    if (gamepadInput_) gamepadInput_->stop();
}
int32_t Engine::gamepadCount() const {
    return gamepadInput_ ? gamepadInput_->padCount() : 0;
}
void Engine::gamepadInfo(int32_t i, const char** uid, const char** name) const {
    if (gamepadInput_) gamepadInput_->padInfo(i, uid, name);
}
int32_t Engine::pollGamepadEvents(GamepadInput::ButtonEvent* out, int32_t max) {
    return (gamepadInput_ && out && max > 0) ? gamepadInput_->pollEvents(out, max) : 0;
}
int32_t Engine::gamepadAxisValues(int32_t pad, int32_t* out, int32_t max) const {
    return (gamepadInput_ && out && max > 0) ? gamepadInput_->axisValues(pad, out, max) : 0;
}

void Engine::stop() {
    if (hybrid_) hybrid_->setStopped();
    syncStreamingPlaybackState(false);
    if (midiInput_) midiInput_->close();
    setPluginAudioWorkgroup(nullptr); // before the device (and its workgroup) goes
    if (pool_) pool_->setWorkgroup(nullptr, 0.0);
    if (backend_) backend_->stop();
}

// --- audio device settings (M7-1) --------------------------------------------
// Setters only mutate the pending config; applyAudioConfig() persists it and
// restarts the backend so the new device/rate/buffer take effect.

void Engine::setAudioOutputDevice(const std::string& uid) {
    config_.outputDeviceUid = uid;
}
void Engine::setAudioInputDevice(const std::string& uid) {
    config_.inputDeviceUid = uid;
}
void Engine::setAudioSampleRate(double sr) {
    config_.sampleRate = sr > 0.0 ? sr : 0.0;
}
void Engine::setAudioBufferFrames(int32_t f) {
    config_.bufferFrames = f > 0 ? f : 0;
}
void Engine::setAudioWasapiExclusive(bool on) {
    config_.wasapiExclusive = on;
}
int32_t Engine::pollAudioDeviceEvent() {
    const int32_t ev = backend_ ? backend_->pollDeviceEvent() : 0;
    if (ev == 1 && config_.sampleRate > 0.0 && backend_->deviceChangedRate() > 0.0) {
        // The user changed the rate in the driver's panel: follow the driver from now on
        // ("device default") instead of putting the old saved rate back on reopen.
        config_.sampleRate = 0.0;
        saveAudioConfig(config_);
    }
    if (ev == 2 && activeSystem_ == AudioSystem::Asio) {
        const char* why = backend_->fallbackReason();
        asioSkipOnce_ = why && *why ? why : "the driver stopped sending audio";
    }
    return ev;
}

void Engine::setAudioSystem(AudioSystem system) {
    if (asioSupported()) config_.audioSystem = system;
}
void Engine::setAsioDriver(const std::string& clsid, const std::string& name) {
    if (!asioSupported()) return;
    config_.asioDriverClsid = clsid;
    config_.asioDriverName = name;
}
bool Engine::setOutputRouting(const OutputRouting& r) {
    if (!validRouting(r)) return false;
    outputRouting_ = r;
    outputRoutingSet_ = true;
    if (backend_) backend_->setOutputRouting(r);
    return true;
}

int32_t Engine::outputChannelCount() const {
    if (outputTestChannels_ > 0) return outputTestChannels_;
    return backend_ ? std::min(backend_->outputChannelCount(), kMaxOutputChannels) : 0;
}

std::string Engine::outputChannelName(int32_t index) const {
    if (outputTestChannels_ > 0)
        return index >= 0 && index < outputTestChannels_ ? "Test " + std::to_string(index + 1) : std::string{};
    return backend_ ? backend_->outputChannelName(index) : std::string{};
}

int32_t Engine::outputRoutingState() const {
    return resolveRouting(outputRouting_, outputChannelCount()).flags;
}

void Engine::setAsioPair(bool input, int32_t firstChannel) {
    if (!asioSupported()) return;
    (input ? config_.asioInputPair : config_.asioOutputPair) = std::max(0, firstChannel);
}

bool Engine::applyAudioConfig() {
    saveAudioConfig(config_);
    stop();
    // Drop the cached input unit so the next capture re-opens the chosen device.
    if (input_) input_.reset();
    forgetInputChannels(); // the input device (or its system) may have changed
    const bool ok = start();
    // A rate the ASIO driver refused isn't kept: the driver's own rate runs, and the saved
    // config says "device default" so the next launch doesn't ask again (FR-007).
    if (activeSystem_ == AudioSystem::Asio && backend_->sampleRateRefused() && config_.sampleRate > 0.0) {
        config_.sampleRate = 0.0;
        saveAudioConfig(config_);
    }
    // Live monitoring held the old capture device open: reopen on the chosen one.
    hwRecordTap_.store(false, std::memory_order_relaxed);
    hwMonitorTap_.store(false, std::memory_order_relaxed);
    hwMonitorWanted_ = false;
    updateMonitorInput();
    return ok;
}

// --- MIDI device settings (M7-2) ---------------------------------------------

void Engine::setMidiInputEnabled(const std::string& uid, bool enabled) {
    auto& disabled = midiConfig_.disabledInputUids;
    auto it = std::find(disabled.begin(), disabled.end(), uid);
    if (enabled) {
        if (it != disabled.end()) disabled.erase(it);
    } else {
        if (it == disabled.end()) disabled.push_back(uid);
    }
}

bool Engine::midiInputEnabled(const std::string& uid) const {
    const auto& disabled = midiConfig_.disabledInputUids;
    return std::find(disabled.begin(), disabled.end(), uid) == disabled.end();
}

bool Engine::applyMidiConfig() {
    saveMidiConfig(midiConfig_);
    // Reconnect the port with the new selection; audio keeps running (the live
    // MIDI queue is untouched), so no backend restart is needed.
    midiInput_->close();
    openMidiInput();
    return true;
}

// --- audio preview / audition (M7-4a) ----------------------------------------

bool Engine::previewFile(const std::string& path, double startSeconds) {
    // Re-auditioning the loaded file (a waveform seek, a replay) skips the decode.
    if (!previewHold_ || previewHold_->empty() || path != previewPath_) {
        auto buf = decodeAudioFile(path); // message thread only
        if (!buf || buf->empty()) return false;
        // Retire the previous buffer so the audio thread can finish any block that
        // still holds its raw pointer, then publish the new one.
        publishPreview(buf);
        previewPath_ = path;
    }
    const double start = startSeconds > 0.0 ? startSeconds : 0.0;
    previewStartSec_.store(start, std::memory_order_relaxed);
    previewPosSec_.store(start, std::memory_order_relaxed); // the UI reads the new spot at once
    previewRestart_.store(true, std::memory_order_release);
    previewActive_.store(true, std::memory_order_release);
    return true;
}

void Engine::stopPreview() {
    previewActive_.store(false, std::memory_order_release);
    reapPreview();
}

void Engine::publishPreview(std::shared_ptr<SampleBuffer> buf) {
    auto old = std::move(previewHold_);
    previewHold_ = std::move(buf);
    previewLive_.store(previewHold_.get(), std::memory_order_release);
    // Stamped after the swap: a render that starts from here on reads the new buffer.
    if (old) previewRetired_.emplace_back(previewEpoch_.load(std::memory_order_acquire), std::move(old));
    reapPreview();
}

void Engine::reapPreview() {
    const uint64_t now = previewEpoch_.load(std::memory_order_acquire);
    previewRetired_.erase(std::remove_if(previewRetired_.begin(), previewRetired_.end(),
                              [now](const auto& r) { return now >= r.first + 2; }),
        previewRetired_.end());
}

// --- preset audition cache ---------------------------------------------------------

namespace {
constexpr size_t kAuditionCacheMax = 32;
constexpr int64_t kAuditionCacheBytes = 96ll << 20;
} // namespace

void Engine::auditionStore(const std::string& key, std::shared_ptr<SampleBuffer> buf) {
    if (key.empty() || !buf || buf->empty()) return;
    auditionCache_.remove_if([&](const auto& e) { return e.first == key; });
    auditionCache_.emplace_front(key, std::move(buf));
    // Trim the least recent past the count / memory budget. The buffer the preview voice
    // holds stays alive through previewHold_ even when it drops out of the cache.
    int64_t bytes = 0;
    size_t kept = 0;
    for (auto it = auditionCache_.begin(); it != auditionCache_.end();) {
        bytes += static_cast<int64_t>(it->second->samples.size() * sizeof(float));
        if (++kept > kAuditionCacheMax || (kept > 1 && bytes > kAuditionCacheBytes)) it = auditionCache_.erase(it);
        else
            ++it;
    }
}

bool Engine::auditionCached(const std::string& key) const {
    for (const auto& e : auditionCache_)
        if (e.first == key) return true;
    return false;
}

bool Engine::previewCached(const std::string& key, double startSeconds) {
    auto it = std::find_if(auditionCache_.begin(), auditionCache_.end(), [&](const auto& e) { return e.first == key; });
    if (it == auditionCache_.end()) return false;
    auditionCache_.splice(auditionCache_.begin(), auditionCache_, it); // most recent
    const auto& buf = auditionCache_.front().second;
    if (previewHold_ != buf) publishPreview(buf);
    previewPath_ = key; // a file preview of any real path decodes afresh
    const double start = startSeconds > 0.0 ? startSeconds : 0.0;
    previewStartSec_.store(start, std::memory_order_relaxed);
    previewPosSec_.store(start, std::memory_order_relaxed);
    previewRestart_.store(true, std::memory_order_release);
    previewActive_.store(true, std::memory_order_release);
    return true;
}

int32_t Engine::previewScope(float* out, int32_t n) const {
    if (!out || n <= 0) return 0;
    n = std::min(n, kPreviewScope);
    const int64_t w = previewScopeW_.load(std::memory_order_acquire);
    for (int32_t i = 0; i < n; ++i)
        out[i] = previewScope_[(w - n + i) & (kPreviewScope - 1)].load(std::memory_order_relaxed);
    return n;
}

// Audio thread: mix the audition voice into `out` at its natural pitch.
void Engine::renderPreview(float* out, int32_t numFrames) {
    // Every call, however it returns, ends one render epoch (see publishPreview).
    struct EpochTick {
        std::atomic<uint64_t>& e;
        ~EpochTick() { e.fetch_add(1, std::memory_order_release); }
    } tick{previewEpoch_};
    if (!previewActive_.load(std::memory_order_acquire)) return;
    SampleBuffer* sb = previewLive_.load(std::memory_order_acquire);
    if (!sb || sb->empty()) {
        previewActive_.store(false, std::memory_order_release);
        return;
    }
    const float target = previewGain_.load(std::memory_order_relaxed);
    if (previewRestart_.exchange(false, std::memory_order_acq_rel)) {
        previewPos_ = previewStartSec_.load(std::memory_order_relaxed) * sb->sourceSampleRate;
        previewGainCur_ = target; // a fresh start jumps straight to the level, no fade-in
    }

    const double sr = transport_.sampleRate();
    const double ratio = sr > 0 ? sb->sourceSampleRate / sr : 1.0; // source frames per device frame
    const bool loop = previewLoop_.load(std::memory_order_relaxed);
    const float g0 = previewGainCur_, dg = numFrames > 0 ? (target - g0) / numFrames : 0.0f;
    const int64_t scopeW = previewScopeW_.load(std::memory_order_relaxed);
    int64_t scopeN = 0;
    for (int32_t i = 0; i < numFrames; ++i) {
        if (loop && previewPos_ >= sb->frames) previewPos_ -= sb->frames;
        const int64_t i0 = static_cast<int64_t>(previewPos_);
        if (i0 < 0 || i0 >= sb->frames) {
            previewActive_.store(false, std::memory_order_release);
            break;
        }
        const double frac = previewPos_ - i0;
        float l0, r0, l1, r1;
        sb->readStereo(i0, l0, r0);
        // Looping, the last frame interpolates into the first instead of into silence.
        sb->readStereo(loop && i0 + 1 >= sb->frames ? 0 : i0 + 1, l1, r1);
        const float g = g0 + dg * i;
        const float l = g * static_cast<float>(l0 + (l1 - l0) * frac);
        const float r = g * static_cast<float>(r0 + (r1 - r0) * frac);
        out[i * 2] += l;
        out[i * 2 + 1] += r;
        previewScope_[(scopeW + i) & (kPreviewScope - 1)].store(0.5f * (l + r), std::memory_order_relaxed);
        ++scopeN;
        previewPos_ += ratio;
    }
    previewScopeW_.store(scopeW + scopeN, std::memory_order_release);
    previewGainCur_ = target;
    previewPosSec_.store(
        sb->sourceSampleRate > 0 ? previewPos_ / sb->sourceSampleRate : 0.0, std::memory_order_relaxed);
}

bool Engine::xrunSelfTest() {
    const int32_t before = xrunCount();
    notifyXrun();
    return xrunCount() == before + 1;
}

// A replaced graph is freed once two renders have finished after it — not kept for the
// session, and not before a render that may still be walking it is done.
bool Engine::graphRetireSelfTest() {
    if (isRunning() || !authoring_) return false;
    std::vector<float> buf(64 * 2);
    auto first = std::make_shared<Graph>(*authoring_); // a copy: no undo entry holds it
    const std::weak_ptr<Graph> held = first;
    publishRaw(std::move(first));
    publishRaw(std::make_shared<Graph>(*authoring_)); // replaced, but no render has passed yet
    // A recording slot's player outlives its track the same way (#438 review): the next take
    // retires it, and a render that read the old pointer finishes before it goes.
    auto player = std::make_shared<SessionPlayer>();
    const std::weak_ptr<SessionPlayer> heldPlayer = player;
    recordSlotHist_.publish(std::move(player)); // its track is gone: the history is the last owner
    recordSlotHist_.publish(std::make_shared<SessionPlayer>());
    if (held.expired() || heldPlayer.expired()) return false;
    renderOffline(buf.data(), 64);
    renderOffline(buf.data(), 64);
    publishRaw(std::make_shared<Graph>(*authoring_)); // frees what the two renders moved past
    recordSlotHist_.publish(std::make_shared<SessionPlayer>());
    return held.expired() && heldPlayer.expired();
}

bool Engine::previewSelfTest() {
    // Synthetic 0.1 s stereo tone, previewed and rendered offline (no device).
    auto buf = std::make_shared<SampleBuffer>();
    buf->channels = 2;
    buf->sourceSampleRate = transport_.sampleRate() > 0 ? transport_.sampleRate() : 44100.0;
    buf->frames = static_cast<int64_t>(buf->sourceSampleRate * 0.1);
    buf->samples.assign(buf->frames * 2, 0.25f);
    publishPreview(buf);
    previewPath_.clear();
    previewStartSec_.store(0.0, std::memory_order_relaxed);
    previewRestart_.store(true, std::memory_order_release);
    previewActive_.store(true, std::memory_order_release);

    const bool loop0 = previewLoop_.load();
    const float gain0 = previewGain_.load();
    previewLoop_.store(false);
    previewGain_.store(1.0f);
    auto rms = [&](int32_t frames) {
        std::vector<float> out(static_cast<size_t>(frames) * 2, 0.0f);
        renderPreview(out.data(), frames);
        double sum = 0.0;
        for (float v : out) sum += v * (double)v;
        return std::sqrt(sum / out.size());
    };
    const double unity = rms(256);
    bool ok = unity > 1e-4;
    // Gain scales the level (a restart jumps straight to it, no ramp).
    previewGain_.store(0.5f);
    previewStartSec_.store(0.0);
    previewRestart_.store(true);
    previewActive_.store(true);
    ok = ok && std::abs(rms(256) - unity * 0.5) < unity * 0.01;
    previewGain_.store(1.0f);
    // A start offset lands there; played once, the voice runs off the end and stops.
    previewStartSec_.store(0.05);
    previewRestart_.store(true);
    previewActive_.store(true);
    rms(256);
    ok = ok && previewPosSec_.load() > 0.05 && previewPosSec_.load() < 0.07;
    for (int b = 0; b < 64 && previewActive_.load(); ++b) rms(256);
    ok = ok && !previewActive_.load();
    // Looped, it keeps sounding well past the buffer's 0.1 s.
    previewLoop_.store(true);
    previewStartSec_.store(0.0);
    previewRestart_.store(true);
    previewActive_.store(true);
    for (int b = 0; b < 64; ++b) rms(256);
    ok = ok && previewActive_.load() && rms(256) > 1e-4;

    stopPreview();
    previewLoop_.store(loop0);
    previewGain_.store(gain0);
    return ok;
}

// --- debug tone ------------------------------------------------------------
void Engine::setToneEnabled(bool enabled) {
    Command c;
    c.type = CommandType::SetToneEnabled;
    c.i0 = enabled ? 1 : 0;
    commands_.push(c);
}
void Engine::setFrequency(float hz) {
    Command c;
    c.type = CommandType::SetFrequency;
    c.f0 = hz;
    commands_.push(c);
}

// --- transport -------------------------------------------------------------

bool Engine::enqueueTransportStart(int32_t countInBars) {
    Command c;
    c.type = CommandType::TransportPlay;
    c.i0 = countInBars;
    return commands_.push(c);
}
void Engine::playClock() { enqueueTransportStart(0); }
// Main Play (and arrangement record) roll the Arrangement; session launches use playClock().
void Engine::transportPlay() {
    arrangementActive_.store(true, std::memory_order_relaxed);
    const double hint = pendingSeekBeat_ >= 0.0 ? pendingSeekBeat_ : transport_.uiPositionBeats();
    pendingSeekBeat_ = -1.0;
    syncStreamingPlaybackState(true, hint);
    if (hybrid_) {
        hybrid_->invalidate(true);
        hybrid_->onPlayRequested();
    }
    playClock();
}
// Play preceded by the count-in (when one is set and the transport is stopped). The audio
// thread clicks it out and rolls the transport sample-accurately at its end.
void Engine::transportPlayCountIn() {
    if (uiCountIn_.load(std::memory_order_relaxed) > 0.0) return; // already counting in
    const int32_t bars = countInBars();
    if (bars <= 0 || transport_.uiIsPlaying()) {
        transportPlay();
        return;
    }
    const double hint = pendingSeekBeat_ >= 0.0 ? pendingSeekBeat_ : transport_.uiPositionBeats();
    pendingSeekBeat_ = -1.0;
    syncStreamingPlaybackState(true, hint);
    if (hybrid_) {
        hybrid_->invalidate(true);
        hybrid_->onPlayRequested();
    }
    arrangementActive_.store(true, std::memory_order_relaxed);
    startCountIn(bars);
}
void Engine::startCountIn(int32_t bars) {
    captureGate_.store(false, std::memory_order_relaxed);
    // Mirror it now so a poll before the audio thread picks the command up already sees
    // the count-in (Play pressed again = stop, not a second start).
    uiCountIn_.store(static_cast<double>(bars) * transport_.beatsPerBar(), std::memory_order_relaxed);
    if (!enqueueTransportStart(bars)) {
        uiCountIn_.store(0.0, std::memory_order_relaxed);
        captureGate_.store(true, std::memory_order_release);
    }
}
void Engine::transportStop() {
    if (hybrid_) hybrid_->setStopped();
    syncStreamingPlaybackState(false);
    arrangementActive_.store(false, std::memory_order_relaxed);
    {
        LandingMute mute(*this);      // a global stop never fires a landing rule (#481)
        finalizeSessionRecord(false); // don't lose an in-progress session take on a global stop
    }
    landedTakes_.clear(); // takes that landed just before: the music stops, nothing launches
    // Stop means everything stops, Session clips included (#139). Immediately, not on the
    // next launch boundary: the clock halts with this command, so a quantized stop would
    // never land and the clips would stay launched (and resume on the next Play).
    // Only tracks with a clip launched or queued: applying a stop flushes the track's notes
    // and MIDI effects, which must not touch a track that plays the Arrangement.
    if (authoring_)
        for (auto& t : authoring_->tracks)
            if (auto& sp = t->sessionPlayer;
                sp && (sp->playing.load(std::memory_order_relaxed) >= 0 ||
                          sp->pendingSlot() != SessionPlayer::kNone))
                sp->requestStopNow();
    sceneFollowScene_ = -1;
    Command c;
    c.type = CommandType::TransportStop;
    commands_.push(c);
}
// Hand every track back to the Arrangement: stop all session clips + re-activate the timeline.
void Engine::backToArrangement() {
    if (authoring_)
        for (auto& t : authoring_->tracks)
            if (t->sessionPlayer) t->sessionPlayer->requestStop();
    sceneFollowScene_ = -1;
    arrangementActive_.store(true, std::memory_order_relaxed);
}
bool Engine::setBpm(double bpm) {
    if (!std::isfinite(bpm) || bpm < 1 || bpm > 999) return false;
    if (tempoMap()) return false; // the master Tempo lane leads (specs/099)
    Command c;
    c.type = CommandType::SetBpm;
    c.d0 = bpm;
    commands_.push(c);
    // Warped clips play from an offline cache stretched to the tempo,
    // so a tempo change must rebuild them. Do it on this (authoring) thread with the new
    // spb computed directly — the SetBpm command above only reaches the transport on the
    // audio thread later, so reading transport_.samplesPerBeat() here would be stale.
    const double devSR = transport_.sampleRate();
    if (bpm > 0.0 && devSR > 0.0) reconfigureAllWarpStreams(devSR * 60.0 / bpm, devSR);
    if (bpm > 0.0) {
        authoringBpm_ = bpm;
        placeTakesForTempo(); // take lanes + their comp keep one mapping (specs/067)
    }
    if (hybrid_) hybrid_->invalidate(true);
    return true;
}
double Engine::bpm() const {
    return transport_.uiBpm();
}
void Engine::setTimeSignature(int num, int denom) {
    Command c;
    c.type = CommandType::SetTimeSignature;
    c.i0 = num;
    c.i1 = denom;
    commands_.push(c);
}
void Engine::setLoop(bool enabled, double s, double e) {
    loopEnabled_ = enabled && e > s; // message-thread mirror for the UI
    loopStart_ = s;
    loopEnd_ = e;
    if (hybrid_) hybrid_->invalidate(true);
    Command c;
    c.type = CommandType::SetLoop;
    c.i0 = enabled ? 1 : 0;
    c.d0 = s;
    c.d1 = e;
    commands_.push(c);
}
void Engine::setMetronome(bool on) {
    Command c;
    c.type = CommandType::SetMetronome;
    c.i0 = on ? 1 : 0;
    commands_.push(c);
}
void Engine::seekBeats(double beat) {
    if (hybrid_) hybrid_->invalidate(true);
    pendingSeekBeat_ = beat;
    syncStreamingPlaybackState(transport_.uiIsPlaying(), beat);
    Command c;
    c.type = CommandType::Seek;
    c.d0 = beat;
    commands_.push(c);
}

// --- snapshot helpers (message thread) -------------------------------------

std::shared_ptr<Track> Engine::findTrackAuthoring(int32_t id) const {
    if (id == kMasterTrackId) return authoring_->masterTrack; // master effect chain
    for (auto& t : authoring_->tracks)
        if (t->id() == id) return t;
    return nullptr;
}

std::shared_ptr<Track> Engine::cloneTrack(const Track& t) const {
    // Reuse playback state at construction: allocating a fresh player here only to replace it
    // later wastes its fixed release storage on every clip edit and undo.
    // The same goes for the held live notes (#366, #504), shared by every version of the track.
    auto nt = std::make_shared<Track>(t.id(), t.type(), t.sessionPlayer, t.liveHeld);
    nt->inheritRoutingIdentity(t);
    nt->setVolume(t.volume());
    nt->setPan(t.pan());
    nt->setMute(t.mute());
    nt->setSolo(t.solo());
    nt->setArmed(t.armed());
    nt->setCue(t.cue());                                             // Cue (specs/089)
    nt->setReturnIndex(t.returnIndex());                             // M6-1
    nt->setGroupId(t.groupId());                                     // group membership
    nt->setMainOutput(t.mainOutput());
    nt->setRecordInputSource(t.recordInputSource());                 // internal record routing
    nt->setInput(t.inputFirst(), t.inputWidth());                    // hardware input pick
    nt->setMonitor(t.monitor());                                     // live input monitoring
    nt->setMidiFromTrackId(t.midiFromTrackId());                     // MIDI routing
    nt->copyMidiSourcesFrom(t);
    nt->copyMidiInputFrom(t);                                       // MIDI input filter (specs/086, specs/115)
    nt->setMidiOffsetMs(t.midiOffsetMs());                           // MIDI playback offset
    nt->articulationTable = t.articulationTable;                     // articulation map (shared, immutable)
    nt->articulationMapJson = t.articulationMapJson;
    for (int b = 0; b < kMaxReturns; ++b) nt->setSend(b, t.send(b)); // M6-1: send levels
    nt->clips = t.clips;
    nt->takes = t.takes; // take lanes (specs/067) — CoW slice
    nt->midiClips = t.midiClips;
    nt->timelineIndex = t.timelineIndex; // reused when clips/midiClips/articulationTable tokens match
    nt->instrument = t.instrument;     // shared — voice state persists
    nt->midiPipelineRevision = t.midiPipelineRevision;
    nt->midiEffects = t.midiEffects;   // shared — arp held/phase state persists
    nt->devices = t.devices;           // shared — DSP state persists (M3)
    nt->pdc = t.pdc;                   // shared — delay-line state persists (M3-7)
    nt->sessionSlots = t.sessionSlots; // Session slots (M5) — CoW slice
    nt->automation = t.automation;     // automation lanes (M9) — CoW slice
    nt->modulators = t.modulators;     // CV modulation sources — CoW slice
    nt->cvLinks = t.cvLinks;           // CV modulation edges — CoW slice
    nt->ccRoutesDirty = true;          // Arp CC routes (specs/044): rebuilt when published
    nt->nextModId = t.nextModId;
    nt->setFrozen(t.frozen());           // M7: freeze state + buffer (shared by pointer)
    nt->frozenBuf = t.frozenBuf;
    nt->frozenSpb = t.frozenSpb;
    nt->frozenRoutingLatency = t.frozenRoutingLatency;
    nt->frozenLatencyRate = t.frozenLatencyRate;
    nt->frozenTiming = t.frozenTiming;
    nt->name = t.name; // UI metadata
    nt->colorIndex = t.colorIndex;
    nt->pianoFold = t.pianoFold;
    nt->editLink = t.editLink;
    return nt;
}

// Whether every clip of `t` (arrangement and Session) has the articulation timeline its notes
// and its track's table call for — O(1) per clip on a track without a map. Message thread.
bool Engine::articulationsCurrent(const Track& t) {
    if (!t.articulationTable) { // the common case, inline: no map means no timelines
        for (const auto& c : t.midiClips)
            if (c.articulations) return false;
        for (const auto& s : t.sessionSlots)
            if (s.midi.articulations) return false;
        return true;
    }
    for (const auto& c : t.midiClips)
        if (!articulationTimelineCurrent(c, t.articulationTable)) return false;
    for (const auto& s : t.sessionSlots)
        if (!articulationTimelineCurrent(s.midi, t.articulationTable)) return false;
    return true;
}

// Rebuild the stale timelines of `t`, which no render can see yet (a fresh clone). Message thread.
void Engine::settleArticulations(Track& t) {
    auto settle = [&](MidiClip& c) {
        if (articulationTimelineCurrent(c, t.articulationTable)) return;
        c.articulations = t.articulationTable ? buildArticulationTimeline(c, t.articulationTable) : nullptr;
    };
    for (auto& c : t.midiClips.write()) settle(c);
    for (auto& s : t.sessionSlots.write()) settle(s.midi);
}

// Message thread: make sure the published render scratch holds `tracks` tracks. Never
// grows the live one (the audio thread may be inside a block using it): builds a new one
// with headroom and publishes it. Runs inside publishRaw (before the live-graph swap, so a
// block that sees the new graph sees its scratch too) and propagateSampleRate.
void Engine::ensureRenderScratch(size_t tracks, int32_t minFrames) {
    const RenderScratch* cur = scratchHist_.live();
    const int32_t curFrames = cur && cur->frameCapacity > 0
                                  ? cur->frameCapacity
                                  : dsp::StereoScratchArena<1>::kDefaultLiveFrames;
    const int32_t frameCap = std::clamp(
        std::max({curFrames, minFrames, dsp::StereoScratchArena<1>::kDefaultLiveFrames}),
        dsp::StereoScratchArena<1>::kDefaultLiveFrames, kMaxBlock);
    const size_t workerSlots = static_cast<size_t>(std::clamp(pool_ ? pool_->workerCount() + 1 : 1, 1, 65));
    if (cur && cur->tracks >= tracks && cur->frameCapacity >= frameCap && cur->workerPlanarCount >= workerSlots)
        return;
    const size_t cap = std::max<size_t>(8, (tracks + 7) / 8 * 8); // grow in steps of 8 tracks
    auto s = std::make_shared<RenderScratch>();
    s->tracks = cap;
    s->frameCapacity = frameCap;
    s->workerPlanarCount = workerSlots;
    s->leafWork.resize(cap);
    s->leafBuf.assign(cap * static_cast<size_t>(frameCap) * 4, 0.0f); // two halves (dry + post) per track
    s->groupScratch.assign(static_cast<size_t>(kMaxGroups) * static_cast<size_t>(frameCap) * 2, 0.0f);
    s->returnScratch.assign(static_cast<size_t>(kMaxReturns) * static_cast<size_t>(frameCap) * 2, 0.0f);
    s->workerPlanar.resize(workerSlots);
    for (auto& buf : s->workerPlanar) buf.ensureFrames(frameCap);
    s->blockMidi.assign(cap, std::vector<MidiEv>(1024));
    s->blockMidiN.assign(cap, 0);
    s->blockMidiStart.resize(cap);
    s->blockExpr.assign(cap, std::vector<ExprEv>(kMaxBlockExpr));
    s->blockExprN.assign(cap, 0);
    s->parIdx.assign(cap, 0);
    s->mainSolo.assign(cap, 0);
    s->mainOwnSolo.assign(cap, 0);
    s->mainDone.assign(cap, 0);
    s->mainCapture.assign(cap, 0);
    s->mainPending.assign(cap, 0);
    s->mainReady.assign(cap, 0);
    s->mainDispatch.assign(cap, 0);
    s->trackRouteSlot.assign(cap, -1);
    scratchHist_.publish(std::move(s));
}

void Engine::ensureBlockCapacity(int32_t frames) {
    const int32_t target = std::clamp(frames, dsp::StereoScratchArena<1>::kDefaultLiveFrames, kMaxBlock);
    if (target > preparedBlockCap_) preparedBlockCap_ = target;
    if (!authoring_) {
        ensureRenderScratch(0, preparedBlockCap_);
        return;
    }
    ensureRenderScratch(authoring_->tracks.size(), preparedBlockCap_);
    auto prepTrack = [cap = preparedBlockCap_](Track& t) {
        if (t.instrument) t.instrument->ensureBlockCapacity(cap);
        for (auto& d : t.devices)
            if (d) d->ensureBlockCapacity(cap);
    };
    for (auto& t : authoring_->tracks)
        if (t) prepTrack(*t);
    if (authoring_->masterTrack) prepTrack(*authoring_->masterTrack);
}

bool Engine::setRenderThreads(int n) {
    if (isRunning()) return false; // the audio thread may be inside dispatch()
    pool_ = std::make_unique<AudioThreadPool>(n < 0 ? -1 : n);
    if (authoring_) ensureRenderScratch(authoring_->tracks.size(), preparedBlockCap_);
    return true;
}

// A clip note sounds until the render reaches its note-off. An edit that takes a sounding note
// away — its clip deleted or cut, the note deleted, moved or shortened, an undo, a tool preview
// put back — leaves that note-off nowhere to come from, and the voice held on until Stop
// (#649). While playing, each instrument track an edit replaced is compared with the one
// before it: a note of its arrangement clips around the playhead that the edit took away has
// its pitch released on the audio thread (ReleaseNote, which spares a key held live), unless
// the track still holds that pitch now. The window is wide because the UI's playhead trails
// the render's; releasing a pitch that had already stopped is harmless, and notes the edit
// left as they were release nothing.
void Engine::releaseVanishedClipNotes(const Graph& before, const Graph& after) {
    const double pos = transport_.uiPositionBeats();
    constexpr double kWindow = 0.5; // beats: what may be sounding around the UI's playhead
    constexpr double kAhead = 0.05; // beats: what the render may already have started past it
    struct Span {
        int32_t pitch;
        double on, off;
    };
    // The notes a track's clips sound within the window around the playhead, in absolute beats.
    const auto around = [&](const Track& t, std::vector<Span>& out) {
        for (const MidiClip& clip : t.midiClips) {
            const double end = clip.startBeat + clip.lengthBeats;
            if (clip.startBeat > pos + kWindow || end < pos - kWindow) continue;
            for (const Note& n : clip.notes) {
                if (n.pitch < 0 || n.pitch >= 128 || n.startBeat >= clip.lengthBeats) continue;
                const double on = clip.startBeat + std::max(0.0, n.startBeat);
                const double off = std::min(end, clip.startBeat + n.startBeat + n.lengthBeats);
                if (off > on && on <= pos + kWindow && off >= pos - kWindow) out.push_back({n.pitch, on, off});
            }
        }
    };
    std::vector<Span> was, is;
    for (size_t i = 0; i < before.tracks.size(); ++i) {
        const auto& old = before.tracks[i];
        if (!old || old->type() != TrackType::Instrument || old->midiClips.empty()) continue;
        const Track* now = nullptr;
        bool same = false;
        if (i < after.tracks.size() && after.tracks[i] && after.tracks[i]->id() == old->id()) {
            now = after.tracks[i].get();
            same = (after.tracks[i] == old);
        } else {
            for (const auto& t : after.tracks)
                if (t && t->id() == old->id()) {
                    now = t.get();
                    same = (t == old);
                    break;
                }
        }
        if (same || !now || old->midiClips.sharesStorageWith(now->midiClips)) continue; // untouched, or gone with its instrument
        was.clear();
        around(*old, was);
        if (was.empty()) continue;
        is.clear();
        around(*now, is);
        // Only a note the edit took away counts: one still there as it was (a rename, an edit
        // elsewhere) releases nothing. A vanished note's pitch is let go unless the edited
        // track holds that pitch right now — a later note of the pitch doesn't keep it ringing.
        uint32_t gone[4] = {};
        for (const Span& w : was) {
            bool kept = false;
            for (const Span& n : is)
                if (n.pitch == w.pitch && std::fabs(n.on - w.on) < 1e-6 && std::fabs(n.off - w.off) < 1e-6) {
                    kept = true;
                    break;
                }
            if (!kept) gone[w.pitch >> 5] |= 1u << (w.pitch & 31);
        }
        for (const Span& n : is)
            if (n.on <= pos + kAhead && n.off >= pos) gone[n.pitch >> 5] &= ~(1u << (n.pitch & 31));
        for (int p = 0; p < 128; ++p) {
            if (!((gone[p >> 5] >> (p & 31)) & 1u)) continue;
            Command c;
            c.type = CommandType::ReleaseNote;
            c.i0 = old->id();
            c.i1 = p;
            commands_.push(c);
        }
    }
}

namespace {

bool graphNeedsRoutingPlan(const Graph& g) noexcept {
    if (g.sidechainSlots.masterPre || g.sidechainSlots.masterPost || g.sidechainSlots.masterMidi) return true;
    if (g.tracks.size() > 4) return true;
    if (g.masterTrack && (!g.masterTrack->automation.empty() || !g.masterTrack->cvLinks.empty() ||
                             (g.masterTrack->ccRoutes && !g.masterTrack->ccRoutes->empty()))) {
        return true;
    }
    for (const auto& t : g.tracks) {
        if (!t) continue;
        if (t->type() == TrackType::Group || t->type() == TrackType::Return) return true;
        if (!t->automation.empty() || !t->modulators.empty() || !t->cvLinks.empty()) return true;
        if (t->ccRoutes && !t->ccRoutes->empty()) return true;
        if (t->midiFromTrackId() >= 0) return true;
        if (t->instrument && (t->instrument->acceptsSidechain() || t->instrument->asRack() != nullptr)) return true;
        for (const auto& d : t->devices)
            if (d && (d->acceptsSidechain() || d->asRack() != nullptr)) return true;
    }
    return false;
}

} // namespace

void Engine::publishRaw(std::shared_ptr<Graph> g, bool restored) {
    if (g && restored) g = std::make_shared<Graph>(*g); // derived plans never mutate a retained history snapshot
    if (g && !restored && (!authoring_ || g->masterTrack != authoring_->masterTrack || g->tempoMap != authoring_->tempoMap))
        deriveTempoMap(*g); // specs/099: the master Tempo lane is the tempo
    // Fade flags are derived, not stored. A track this graph shares with the one still
    // playing is the audio thread's — leave it. Any other one an edit just cloned is
    // settled in place. A restored track (undo, redo, take retry) was published before and
    // a render may still be walking it, so it is cloned when its fades would change.
    // Every take id comes from nextTakeId_; until one does (or a load restores a kept join),
    // no clip can join, and this runs on every edit, undo and redo (perf-gate edit-warp-split).
    if (g && authoring_ && (nextTakeId_ > 0 || joinedEdgesRestored_)) {
        auto shared = [&](const std::shared_ptr<Track>& t) {
            for (const auto& old : authoring_->tracks)
                if (old == t) return true;
            return authoring_->masterTrack && authoring_->masterTrack == t;
        };
        auto settle = [&](std::shared_ptr<Track>& t) {
            if (!t || !mayHaveTakeJoins(*t) || shared(t)) return;
            if (!restored) {
                settleTakeJoins(*t);
            } else if (!takeJoinsSettled(*t)) {
                t = cloneTrack(*t);
                settleTakeJoins(*t);
            }
        };
        for (auto& t : g->tracks) settle(t);
        settle(g->masterTrack);
    }
    // A pipeline edit invalidates its old post-FX note ownership. Stamp a fresh
    // immutable revision, including undo/redo, without writing to a retained Track.
    // Compare lineage rather than pointers: rack parameter forks share runtime and
    // must keep their held-note tables, while remove/reorder/group changes do not.
    if (g && authoring_) for (size_t index = 0; index < g->tracks.size(); ++index) {
        auto& t = g->tracks[index];
        const auto old = index < authoring_->tracks.size() && authoring_->tracks[index]->id() == t->id()
            ? authoring_->tracks[index] : findTrackAuthoring(t->id());
        if (!old || old == t || old->routingIdentity() != t->routingIdentity()) continue;
        const auto& before = old->midiEffects;
        const auto& after = t->midiEffects;
        const bool same = before.size() == after.size() && std::equal(before.begin(), before.end(), after.begin(),
            [](const auto& a, const auto& b) { return (!a && !b) || (a && b && a->lineage() == b->lineage()); });
        if (same) continue;
        // Group/ungroup can move the exact processors into or out of a plain
        // one-chain rack. Its child state is still live: resetting it here
        // ends notes that a topology-only edit would otherwise keep sounding.
        auto processors = [](const auto& pipeline) {
            std::vector<const MidiDevice*> flat;
            for (const auto& device : pipeline) {
                const auto* rack = dynamic_cast<const MidiRack*>(device.get());
                if (rack && !rack->bypassed() && rack->chainCount() == 1 && rack->rackMode() == 0
                    && !rack->chainMute(0) && rack->chainTranspose(0) == 0 && rack->chainVelScale(0) == 1.0f
                    && rack->rackThru() && rack->rackMerge()) {
                    int32_t lo, hi, vlo, vhi;
                    rack->chainZone(0, lo, hi, vlo, vhi);
                    if (lo == 0 && hi == 127 && vlo == 0 && vhi == 127) {
                        for (int32_t j = 0, n = rack->chainMidiDeviceCount(0); j < n; ++j)
                            flat.push_back(rack->chainMidiDeviceAt(0, j));
                        continue;
                    }
                }
                flat.push_back(device.get());
            }
            return flat;
        };
        if (processors(before) == processors(after)) continue;
        auto fresh = cloneTrack(*t);
        fresh->midiPipelineRevision = ++nextMidiPipelineRevision_;
        t = std::move(fresh);
    }
    // Ensure every track has a session slot per scene (M5). Only grows freshly
    // added tracks (already-sized tracks are a no-op), so no race with audio.
    g->hasMidiCaptureMerge = false;
    for (auto& t : g->tracks) {
        if (static_cast<int32_t>(t->sessionSlots.size()) < g->sceneCount) t->sessionSlots.write().resize(g->sceneCount);
        if (t->midiSourceCount() > 0) {
            t->liveHeld->fanIn.prepare();
            t->liveHeld->captureFanIn.prepare();
        }
        g->hasMidiCaptureMerge |= t->liveHeld->captureFanIn.sources() != nullptr;
    }
    // Articulation timelines (specs/085) follow each clip's notes and its track's table. The same
    // rule as the take joins above: a track the playing graph shares is the audio thread's and
    // already current; one an edit just cloned is settled in place; a restored one (undo, redo,
    // take retry) may still be walked by a render, so it is cloned first if anything would change.
    if (g) {
        auto playing = [&](size_t idx, const std::shared_ptr<Track>& t) {
            if (!authoring_) return false;
            if (idx < authoring_->tracks.size() && authoring_->tracks[idx] == t) return true;
            for (const auto& old : authoring_->tracks)
                if (old == t) return true;
            return false;
        };
        for (size_t idx = 0; idx < g->tracks.size(); ++idx) {
            auto& t = g->tracks[idx];
            if (!t || (t->type() != TrackType::Instrument && !t->articulationTable && t->midiClips.empty()) ||
                playing(idx, t) || articulationsCurrent(*t)) {
                continue; // O(1) track/shared check first
            }
            if (restored) {
                t = cloneTrack(*t);
                g->routingPlan.reset();
            }
            settleArticulations(*t);
        }
    }
    // A mapped stretch is prepared before publication, never in render. Reuse it
    // across unrelated edits; clone only the tracks whose cache identity changed.
    if (g && g->tempoMap) for (auto& t : g->tracks) {
        bool copied = false;
        for (size_t i = 0; i < t->clips.size(); ++i) {
            const auto& c = t->clips[i];
            if (!c.warpEnabled || !c.sample) continue;
            const auto* cache = c.tempoWarpCache();
            if (cache && c.tempoWarp->map == g->tempoMap && cache->devSR == transport_.sampleRate() &&
                c.tempoWarp->startBeat == c.startBeat && c.tempoWarp->reversed == c.reversed &&
                cache->inputs.sample == c.sample.get() && cache->inputs.markers == c.warpMarkers &&
                cache->inputs.playStart == c.warpPlayStart && cache->inputs.playEnd == c.warpPlayEndEff() &&
                cache->inputs.pitch == c.pitchSemitones && cache->inputs.mode == c.warpMode) continue;
            if (!copied) {
                t = cloneTrack(*t);
                g->routingPlan.reset();
                copied = true;
            }
            configureTempoWarp(t->clips.write()[i], g->tempoMap, transport_.sampleRate());
        }
    }
    if (g && authoring_ && transport_.uiIsPlaying()) releaseVanishedClipNotes(*authoring_, *g);
    if (g && restored && authoring_) restoreRemovedCvTargets(*g);
    if (g && authoring_) giveUpVanishedPluginLoads(*authoring_, *g);
    if (g) { prepareMainAudio(*g); prepareSidechainRouting(*g); }
    const bool returningToFlat = g && !g->mainAudio && authoring_ && authoring_->mainAudio;
    if (g) {
        const dsp::TelemetryMode tmode = telemetryMode();
        for (size_t i = 0; i < g->tracks.size(); ++i) {
            const auto& t = g->tracks[i];
            if (!t) continue;
            if (authoring_ && i < authoring_->tracks.size() && authoring_->tracks[i] == t) continue;
            if (t->instrument && t->instrument->telemetryMode() != tmode) t->instrument->setTelemetryMode(tmode);
            for (auto& d : t->devices)
                if (d && d->telemetryMode() != tmode) d->setTelemetryMode(tmode);
        }
        if (g->masterTrack && (!authoring_ || authoring_->masterTrack != g->masterTrack)) {
            if (g->masterTrack->instrument && g->masterTrack->instrument->telemetryMode() != tmode)
                g->masterTrack->instrument->setTelemetryMode(tmode);
            for (auto& d : g->masterTrack->devices)
                if (d && d->telemetryMode() != tmode) d->setTelemetryMode(tmode);
        }
    }
    auto prevGraph = authoring_;
    authoring_ = g;
    if (returningToFlat) recomputePdc();
    if (g) {
        ensureRenderScratch(g->tracks.size(), preparedBlockCap_);
        if (preparedBlockCap_ > dsp::StereoScratchArena<1>::kDefaultLiveFrames)
            ensureBlockCapacity(preparedBlockCap_);
    }
    // Fresh track objects only: the audio thread never sees them change. Before any CC target
    // exists their routes are complete as they are (empty): marking them so keeps an undo to
    // such a snapshot from rebuilding them from targets set later.
    if (g && ccDestsSet_) syncCcRoutes(*g);
    else if (g) {
        for (auto& t : g->tracks) t->ccRoutesDirty = false;
        if (g->masterTrack) g->masterTrack->ccRoutesDirty = false;
    }
    // specs/115: clocks before it goes live; the MIDI out thread follows. Skipped outright while no
    // External MIDI exists (every edit publishes: perf gate edit-warp-split).
    if (g && (ExternalMidi::liveCount() != 0 || externalMidiRouted_)) syncExternalMidi(*g);
    if (g && restored) { // undo / redo: a restored input list meets the ports open now (specs/115)
        for (auto& t : g->tracks)
            if (t && t->type() == TrackType::Instrument && !t->midiInputAll) t->setMidiInput(resolveMidiInput(*t));
    }
    if (g) {
        for (size_t i = 0; i < g->tracks.size(); ++i) {
            auto& t = g->tracks[i];
            if (!t) continue;
            const bool wantsIndex = (t->clips.size() > 16 || t->midiClips.size() > 16);
            if (prevGraph && i < prevGraph->tracks.size() && prevGraph->tracks[i] == t &&
                (t->timelineIndex || !wantsIndex))
                continue; // shared with previously published graph: already indexed and sealed
            if (!wantsIndex) {
                t->timelineIndex.reset();
            } else {
                if (t->timelineIndex && !t->timelineIndex->matchesTrack(*t)) t->timelineIndex.reset();
                if (!t->timelineIndex) t->timelineIndex = TimelineIndex::buildForTrack(*t);
            }
            t->sealContent();
        }
        if (g->masterTrack && (!prevGraph || prevGraph->masterTrack != g->masterTrack)) g->masterTrack->sealContent();
        if (!graphNeedsRoutingPlan(*g)) {
            g->routingPlan.reset();
        } else if (!restored || !g->routingPlan) {
            g->routingPlan = RenderRoutingPlan::build(*g, prevGraph ? prevGraph->routingPlan.get() : nullptr, kMaxBlock);
        }
        bool anyAuto = !g->masterVolume.points.empty() || (g->masterTrack && !g->masterTrack->automation.empty());
        bool anyMod = false;
        bool anyCv = false;
        for (const auto& t : g->allTracks()) {
            if (!t) continue;
            anyAuto |= !t->automation.empty();
            anyMod |= !t->modulators.empty();
            anyCv |= !t->cvLinks.empty();
        }
        g->hasAutomation = anyAuto;
        g->hasModulators = anyMod;
        g->hasCvLinks = anyCv;
    }
    if (g) g->routingRevision = ++nextGraphRevision_;
    graphHist_.publish(g); // frees the graphs no render can still be walking
    if (hybrid_ && hybrid_->mode() != HybridBufferMode::Off) hybrid_->onGraphChanged(g);
    busState_.requestInvalidate();
    updateMonitorInput(); // a monitoring track may have come or gone (undo, delete, load)
}

void Engine::pushUndo() {
    if (!authoring_) return;
    // Inside an undo group only the first snapshot counts (endUndoGroup keeps the pre-group
    // graph), so later ones aren't stacked: a gesture of many edits (a kit filling a Drum
    // Rack's pads) would otherwise push the older history off the depth limit.
    if (undoGroupDepth_ > 0) {
        for (size_t i = undoGroupBase_; i < undoStack_.size(); ++i)
            if (undoStack_[i].graph) {
                // The checkpoint now also owns an explicit user edit. A retry
                // must strip recorded content from it rather than drop its graph.
                if (!takePushing_) {
                    undoStack_[i].take = false;
                    undoStack_[i].wasTake = false;
                }
                ++undoPushCount_;
                redoStack_.clear();
                return;
            }
    }
    // authoring_ is immutable after publish. A take's own checkpoint is marked so a retry can
    // take it out without touching the user's edits made meanwhile (specs/078).
    undoStack_.push_back({authoring_, {}, takePushing_ && takeAttempt_.active});
    captureRoutingSendSnapshot(undoStack_.back());
    ++undoPushCount_;
    if (undoStack_.size() > kMaxUndoDepth) {
        undoStack_.erase(undoStack_.begin());
        if (undoGroupDepth_ > 0 && undoGroupBase_ > 0) --undoGroupBase_; // keep the group's anchor
        if (takeAttempt_.active && takeAttempt_.undoBase > 0) --takeAttempt_.undoBase; // specs/078
        if (sessionPass_.active && passUndoBase_ > 0) --passUndoBase_;                 // #971: the pass's anchor
    }
    redoStack_.clear(); // a new edit invalidates the redo branch
}

void Engine::beginUndoGroup() {
    if (undoGroupDepth_++ == 0) undoGroupBase_ = undoStack_.size();
}

void Engine::endUndoGroup() {
    if (undoGroupDepth_ <= 0 || --undoGroupDepth_ > 0) return;
    // Collapse the group into its first entry: the pre-group graph (the first snapshot any
    // entry of the group holds — a mix-only entry holds none) plus all mix changes merged.
    if (undoStack_.size() > undoGroupBase_ + 1) {
        auto first = undoStack_.begin() + static_cast<std::ptrdiff_t>(undoGroupBase_);
        for (auto it = first + 1; it != undoStack_.end(); ++it) {
            if (!first->graph) {
                first->graph = it->graph;
                first->take = it->take; // a take's checkpoint stays the take's (specs/078)
                first->routingSendSnapshot = std::move(it->routingSendSnapshot);
                first->hasRoutingSendSnapshot = it->hasRoutingSendSnapshot;
            }
            mergeMix(first->mix, it->mix);
            mergeRoutingSends(first->routingSends, it->routingSends);
            if (it->graph && !it->take) { first->take = false; first->wasTake = false; }
        }
        undoStack_.erase(first + 1, undoStack_.end());
    }
}

void Engine::publish(std::shared_ptr<Graph> g) {
    pushUndo();
    publishRaw(std::move(g));
}

void Engine::republishWithTrackRaw(int32_t trackId, std::shared_ptr<Track> nt) {
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    if (trackId == kMasterTrackId) g->masterTrack = nt; // master chain edit
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks) g->tracks.push_back(t->id() == trackId ? nt : t);
    publishRaw(std::move(g));
}

void Engine::republishWithTrack(int32_t trackId, std::shared_ptr<Track> nt) {
    pushUndo();
    republishWithTrackRaw(trackId, std::move(nt));
}

// Undo/redo: a snapshot entry swaps the graph (the current state becomes the opposite
// stack's target); then its mix changes write their before (undo) / after (redo) values —
// after the graph, so a restored track gets its value. An entry that changes nothing (all
// of its tracks gone) is passed over, so one call always does something if it can.
bool Engine::undo() {
    while (!undoStack_.empty()) {
        UndoEntry e = std::move(undoStack_.back());
        undoStack_.pop_back();
        bool applied = false;
        redoStack_.push_back({e.graph ? authoring_ : nullptr, e.mix});
        captureInverseRoutingSends(redoStack_.back(), e, false);
        // Restore without a new checkpoint; the restored chains may add or drop a latent
        // device (a removed look-ahead coming back, #109), so compensation follows them.
        if (e.graph) {
            const auto originalGraph = e.graph;
            if (!e.routingSends.empty()) e.graph = std::make_shared<Graph>(*e.graph);
            if (authoring_) keepLiveSends(*e.graph, *authoring_);
            if (!e.routingSends.empty()) restoreRoutingSends(*e.graph, e.routingSends, false);
            if (needsMainAudioPlan(*e.graph) && e.graph == originalGraph) e.graph = std::make_shared<Graph>(*e.graph);
            if (!repairRoutingFeedback(*e.graph, e, redoStack_.back(), false)) {
                redoStack_.pop_back(); e.graph = originalGraph; undoStack_.push_back(std::move(e)); return false;
            }
            publishRaw(std::move(e.graph), true);
            placeTakesForTempo(); // the snapshot may predate a tempo change
            recomputePdc();
            reapplyRackMacros();
            reapplyCcRoutes();
            applied = true;
        }
        for (const auto& c : e.mix) applied |= applyMix(c, false);
        if (applied) return true;
    }
    return false;
}

// specs/069. Message thread, before the restored graph is published. A shared track object
// already holds the live levels, so it is left alone (the audio thread may be reading it).
void Engine::keepLiveSends(Graph& restored, const Graph& live) const {
    // No allocations: this runs on every undo/redo (perf-gate edit-warp-split).
    const auto busOf = [](const std::shared_ptr<Track>& t) {
        return t && t->type() == TrackType::Return && t->returnIndex() >= 0 && t->returnIndex() < kMaxReturns
                   ? t->returnIndex()
                   : -1;
    };
    // The track with `id` in `g`: track lists rarely reorder, so try the same index first.
    const auto findById = [](const Graph& g, size_t hint, int32_t id) -> const Track* {
        if (hint < g.tracks.size() && g.tracks[hint] && g.tracks[hint]->id() == id) return g.tracks[hint].get();
        for (const auto& t : g.tracks)
            if (t && t->id() == id) return t.get();
        return nullptr;
    };

    // A return edit remaps buses. Copying a live slot onto the restored graph would put
    // that level on a different return. The snapshot already has the levels for its buses.
    // Same buses = the same (return id, bus) pairs on both sides; ids are unique.
    size_t liveReturns = 0, oldReturns = 0;
    for (const auto& t : restored.tracks)
        if (busOf(t) >= 0) ++oldReturns;
    for (size_t i = 0; i < live.tracks.size(); ++i) {
        const int32_t bus = busOf(live.tracks[i]);
        if (bus < 0) continue;
        ++liveReturns;
        const Track* old = findById(restored, i, live.tracks[i]->id());
        if (!old || old->type() != TrackType::Return || old->returnIndex() != bus) return;
    }
    if (liveReturns != oldReturns) return;

    for (size_t i = 0; i < restored.tracks.size(); ++i) {
        auto& t = restored.tracks[i];
        if (!t) continue;
        const Track* src = findById(live, i, t->id());
        if (!src || src == t.get()) continue;
        for (int b = 0; b < kMaxReturns; ++b)
            if (t->send(b) != src->send(b)) t->setSend(b, src->send(b));
    }
}

// The restored racks drive their mapped targets again: the children they share with the
// copies an edit made still hold what those copies' mappings gave them (specs/040).
void Engine::reapplyRackMacros() {
    if (!authoring_) return;
    auto each = [](const std::shared_ptr<Track>& t) {
        if (!t) return;
        if (auto* r = dynamic_cast<RackCore*>(t->instrument.get())) r->reapplyMacros();
        for (auto& d : t->devices)
            if (auto* r = dynamic_cast<RackCore*>(d.get())) r->reapplyMacros();
        for (auto& m : t->midiEffects)
            if (auto* r = dynamic_cast<RackCore*>(m.get())) r->reapplyMacros();
    };
    for (auto& t : authoring_->tracks) each(t);
    each(authoring_->masterTrack);
}

bool Engine::redo() {
    while (!redoStack_.empty()) {
        UndoEntry e = std::move(redoStack_.back());
        redoStack_.pop_back();
        bool applied = false;
        undoStack_.push_back({e.graph ? authoring_ : nullptr, e.mix});
        captureInverseRoutingSends(undoStack_.back(), e, true);
        if (e.graph) {
            const auto originalGraph = e.graph;
            if (!e.routingSends.empty()) e.graph = std::make_shared<Graph>(*e.graph);
            if (authoring_) keepLiveSends(*e.graph, *authoring_);
            if (!e.routingSends.empty()) restoreRoutingSends(*e.graph, e.routingSends, true);
            if (needsMainAudioPlan(*e.graph) && e.graph == originalGraph) e.graph = std::make_shared<Graph>(*e.graph);
            if (!repairRoutingFeedback(*e.graph, e, undoStack_.back(), true)) {
                undoStack_.pop_back(); e.graph = originalGraph; redoStack_.push_back(std::move(e)); return false;
            }
            publishRaw(std::move(e.graph), true);
            placeTakesForTempo(); // the snapshot may predate a tempo change
            recomputePdc();
            reapplyRackMacros();
            reapplyCcRoutes();
            applied = true;
        }
        for (const auto& c : e.mix) applied |= applyMix(c, true);
        if (applied) return true;
    }
    return false;
}

// --- mix gestures (specs/009) ----------------------------------------------

namespace {
bool isParamKind(MixKind k) {
    return k == MixKind::DeviceParam || k == MixKind::MidiDeviceParam || k == MixKind::PluginParam;
}
// The CV-modulation target kind (Engine_Modulation) a parameter value step addresses.
int32_t cvKindOf(MixKind k) {
    return k == MixKind::DeviceParam ? 0 : k == MixKind::PluginParam ? 1 : 2;
}
} // namespace

// Does the parameter a value step addresses exist right now? (specs/016: a step whose
// device is gone is skipped, like one whose track is gone.)
bool Engine::paramTargetExists(MixKind kind, int32_t trackId, int32_t deviceIndex, int32_t paramIndex) const {
    if (paramIndex < 0) return false;
    switch (kind) {
    case MixKind::DeviceParam: {
        auto* d = deviceAt(trackId, deviceIndex);
        return d && paramIndex < d->paramCount();
    }
    case MixKind::MidiDeviceParam: {
        auto* m = midiDeviceAt(trackId, deviceIndex);
        return m && paramIndex < m->paramCount();
    }
    case MixKind::PluginParam: return paramIndex < pluginParamCount(trackId, deviceIndex);
    default: return false;
    }
}

bool Engine::mixValue(const MixTarget& t, float& v) const {
    if (t.kind == MixKind::PresetTag) { // specs/048: the tag index, exact in a float
        const int32_t tag = presetTagOf(t.trackId, t.paramIndex, t.deviceIndex);
        if (tag < 0) return false;
        v = static_cast<float>(tag);
        return true;
    }
    if (t.kind == MixKind::MasterVolume) {
        v = masterVolume();
        return true;
    }
    if (isParamKind(t.kind)) {
        if (!paramTargetExists(t.kind, t.trackId, t.deviceIndex, t.paramIndex)) return false;
        // A CV-modulated parameter: the user edits (and undo restores) the link's base, not
        // the value the modulation is driving right now.
        if (cvBaseValue(cvKindOf(t.kind), t.trackId, t.deviceIndex, t.paramIndex, v)) return true;
        switch (t.kind) {
        case MixKind::DeviceParam: v = deviceGetParam(t.trackId, t.deviceIndex, t.paramIndex); break;
        case MixKind::MidiDeviceParam: v = midiEffectGetParam(t.trackId, t.deviceIndex, t.paramIndex); break;
        default: v = pluginParamGet(t.trackId, t.deviceIndex, t.paramIndex); break;
        }
        return true;
    }
    auto tr = findTrackAuthoring(t.trackId);
    if (!tr) return false;
    if (t.kind == MixKind::TrackSend) return false; // specs/069: a send is not an undo step
    v = t.kind == MixKind::TrackVolume ? tr->volume() : tr->pan();
    return true;
}

bool Engine::applyMix(const MixChange& c, bool after) {
    const float v = after ? c.after : c.before;
    if (c.kind == MixKind::PresetTag)
        return setPresetTagIndex(c.trackId, c.paramIndex, c.deviceIndex, static_cast<int32_t>(v)); // gone: skip
    if (c.kind == MixKind::DeviceNotes) { // specs/049: an EQ-8's labels and notes
        auto* eq = dynamic_cast<Eq*>(deviceAt(c.trackId, c.deviceIndex));
        const auto at = static_cast<size_t>(v);
        if (!eq || at >= noteStates_.size()) return false; // gone (or no longer an EQ-8): skip
        const auto& st = noteStates_[at];
        eq->setState(st.data(), static_cast<int32_t>(st.size()));
        return true;
    }
    if (c.kind == MixKind::InstrumentEdit) { // an instrument's edit state (sequencer patterns)
        Instrument* inst = editStateInstrument(c.trackId, c.deviceIndex, c.paramIndex);
        const auto at = static_cast<size_t>(v);
        if (!inst || at >= noteStates_.size()) return false; // gone: skip
        const auto& st = noteStates_[at];
        inst->setEditState(st.data(), static_cast<int32_t>(st.size()));
        return true;
    }
    if (c.kind == MixKind::InstrumentState) { // a rack chain instrument's whole state
        Instrument* inst = editStateInstrument(c.trackId, c.deviceIndex, c.paramIndex);
        const auto at = static_cast<size_t>(v);
        if (!inst || at >= noteStates_.size()) return false; // gone: skip
        const auto& st = noteStates_[at];
        inst->setState(st.data(), static_cast<int32_t>(st.size()));
        return true;
    }
    if (c.kind == MixKind::MasterVolume) {
        setMasterVolume(v);
        return true;
    }
    if (isParamKind(c.kind)) {
        if (!paramTargetExists(c.kind, c.trackId, c.deviceIndex, c.paramIndex)) return false; // gone: skip
        switch (c.kind) { // the user-facing setters: CV bases, PDC and plugin hosts follow
        case MixKind::DeviceParam: deviceSetParam(c.trackId, c.deviceIndex, c.paramIndex, v); break;
        case MixKind::MidiDeviceParam: midiEffectSetParam(c.trackId, c.deviceIndex, c.paramIndex, v); break;
        default: pluginParamSet(c.trackId, c.deviceIndex, c.paramIndex, v); break;
        }
        return true;
    }
    auto tr = findTrackAuthoring(c.trackId);
    if (!tr) return false; // the track is gone: skip quietly
    if (c.kind == MixKind::TrackSend) return false; // specs/069: nothing to restore
    if (c.kind == MixKind::TrackVolume) tr->setVolume(v);
    else
        tr->setPan(v);
    return true;
}

// Fold `later` into `into`: per target the older before, the newer after; a target that
// ends where it started is no change at all.
void Engine::mergeMix(std::vector<MixChange>& into, const std::vector<MixChange>& later) {
    for (const auto& c : later) {
        auto it = std::find_if(into.begin(), into.end(), [&](const MixChange& m) {
            return m.kind == c.kind &&
                   (c.kind == MixKind::MasterVolume ||
                       (m.trackId == c.trackId && m.deviceIndex == c.deviceIndex && m.paramIndex == c.paramIndex));
        });
        if (it == into.end()) into.push_back(c);
        else
            it->after = c.after;
    }
    into.erase(
        std::remove_if(into.begin(), into.end(), [](const MixChange& m) { return m.before == m.after; }), into.end());
}

// --- Stereo Map measurements (specs/008) ------------------------------------

namespace {
// Level, balance (on the pan scale — the equal-power pan that gives this energy split, so a
// mono source panned to p reads p), correlation, and width = 1 - correlation (0 for any mono
// source wherever it's panned, 1 for unrelated or anti-phase material). specs/008 research R2.
NotaStereoMeasure deriveStereo(int32_t id, float eL, float eR, float eLR) {
    NotaStereoMeasure m{id, -200.0f, 0.0f, 0.0f, 0.0f};
    const double l = std::max(0.0f, eL), r = std::max(0.0f, eR), sum = l + r;
    if (sum > 1e-20) m.level_db = static_cast<float>(10.0 * std::log10(sum * 0.5));
    if (sum > 1e-20)
        m.balance = static_cast<float>(std::atan2(std::sqrt(r), std::sqrt(l)) * (4.0 / 3.14159265358979323846) - 1.0);
    if (l > 1e-12 && r > 1e-12) m.correlation = static_cast<float>(std::clamp(eLR / std::sqrt(l * r), -1.0, 1.0));
    m.width = std::clamp(1.0f - m.correlation, 0.0f, 1.0f);
    return m;
}
} // namespace

int32_t Engine::stereoMeasures(NotaStereoMeasure* out, int32_t cap) const {
    int32_t n = 0;
    auto put = [&](const NotaStereoMeasure& m) {
        if (out && n < cap) out[n] = m;
        ++n;
    };
    if (authoring_)
        for (const auto& t : authoring_->tracks)
            if (t && t->type() != TrackType::Group)
                put(deriveStereo(t->id(), t->stereoL(), t->stereoR(), t->stereoLR()));
    put(deriveStereo(kMasterTrackId, masterStereoL_.load(std::memory_order_relaxed),
        masterStereoR_.load(std::memory_order_relaxed), masterStereoLR_.load(std::memory_order_relaxed)));
    return n;
}

bool Engine::mixUndoSelfTest() {
    clearUndoHistory();
    const float m0 = masterVolume();
    undoStack_.push_back({nullptr, {{MixKind::MasterVolume, -1, m0, 0.25f}}}); // a valid step…
    setMasterVolume(0.25f);
    undoStack_.push_back({nullptr, {{MixKind::TrackVolume, 0x7fff0001, 1.0f, 0.5f}}}); // …under a dangling one
    const bool undid = undo() && masterVolume() == m0 && undoStack_.empty() && redoStack_.size() == 2;
    const bool redid = redo() && masterVolume() == 0.25f; // the valid step is on top of redo
    const bool rest = !redo() && redoStack_.empty();      // the dangling one applies nothing
    clearUndoHistory();
    setMasterVolume(m0);
    return undid && redid && rest;
}

int32_t Engine::beginMixGesture(const MixTarget* targets, int32_t count) {
    if (!targets || count <= 0) return 0;
    OpenMixGesture g{nextMixGesture_, {}, undoPushCount_, undoStack_.size()};
    for (int32_t i = 0; i < count; ++i) {
        float v = 0.0f;
        if (mixValue(targets[i], v))
            g.targets.push_back(
                {targets[i].kind, targets[i].trackId, v, v, targets[i].deviceIndex, targets[i].paramIndex});
    }
    if (g.targets.empty()) return 0;
    if (++nextMixGesture_ <= 0) nextMixGesture_ = 1;
    mixGestures_.push_back(std::move(g));
    return mixGestures_.back().handle;
}

void Engine::endMixGesture(int32_t handle) {
    auto it = std::find_if(
        mixGestures_.begin(), mixGestures_.end(), [&](const OpenMixGesture& g) { return g.handle == handle; });
    if (it == mixGestures_.end()) return;
    OpenMixGesture g = std::move(*it);
    mixGestures_.erase(it);
    std::vector<MixChange> changes;
    for (auto& c : g.targets) {
        float v = 0.0f;
        if (!mixValue({c.kind, c.trackId, c.deviceIndex, c.paramIndex}, v)) continue; // gone mid-gesture
        if (v == c.before) continue;                                                  // exact: no net change, no step
        c.after = v;
        changes.push_back(c);
    }
    if (changes.empty()) return;
    // Checkpoints pushed during the gesture (automation recording: the lane's creation and
    // the pre-write state) and this value change are one user action: collapse everything
    // the gesture stacked into its first entry, as an undo group would, and add the values.
    if (undoPushCount_ != g.pushCountAtBegin && !undoStack_.empty()) {
        const size_t base = std::min(g.stackSizeAtBegin, undoStack_.size() - 1);
        auto first = undoStack_.begin() + static_cast<std::ptrdiff_t>(base);
        for (auto it = first + 1; it != undoStack_.end(); ++it) {
            if (!first->graph) {
                first->graph = it->graph;
                first->take = it->take; // a take's checkpoint stays the take's (specs/078)
                first->routingSendSnapshot = std::move(it->routingSendSnapshot);
                first->hasRoutingSendSnapshot = it->hasRoutingSendSnapshot;
            }
            mergeMix(first->mix, it->mix);
            mergeRoutingSends(first->routingSends, it->routingSends);
            if (it->graph && !it->take) { first->take = false; first->wasTake = false; }
        }
        undoStack_.erase(first + 1, undoStack_.end());
        mergeMix(first->mix, changes);
        return;
    }
    undoStack_.push_back({nullptr, std::move(changes)});
    if (undoStack_.size() > kMaxUndoDepth) {
        undoStack_.erase(undoStack_.begin());
        if (undoGroupDepth_ > 0 && undoGroupBase_ > 0) --undoGroupBase_;
    }
    redoStack_.clear();
}

// --- project pan law (specs/006) -------------------------------------------

bool Engine::setPanLaw(PanLaw law, bool checkpoint) {
    if (law != PanLaw::Balance && law != PanLaw::Stereo) return false;
    if (!authoring_ || authoring_->panLaw == law) return true;
    auto g = std::make_shared<Graph>(*authoring_); // copy: tracks shared, graph-level fields kept
    g->panLaw = law;
    if (checkpoint) publish(std::move(g));
    else { // load / baseline: no crossfade from the previous project's law
        publishRaw(std::move(g));
        panLawSnap_.store(true, std::memory_order_release);
    }
    return true;
}

const TrackLane* Engine::masterTempoLane(const Graph& g) {
    if (!g.masterTrack) return nullptr;
    for (const auto& lane : g.masterTrack->automation)
        if (lane.target == AutomationTarget::Tempo) return &lane;
    return nullptr;
}

bool Engine::tempoAutomated() const {
    return tempoMap() != nullptr;
}

void Engine::deriveTempoMap(Graph& g) const {
    const TrackLane* lane = masterTempoLane(g);
    const bool hasPoints = lane && !lane->points.empty();
    const auto& old = authoring_ ? authoring_->tempoMap : nullptr;
    if (!hasPoints && !g.tempoMap) return;
    if (hasPoints && g.tempoMap && g.tempoMap->source.size() == lane->points.size() &&
        std::equal(lane->points.begin(), lane->points.end(), g.tempoMap->source.begin(),
            [](const AutomationPoint& a, const AutomationPoint& b) {
                return a.beat == b.beat && a.value == b.value && a.curve == b.curve;
            })) return;
    g.tempoMap = hasPoints ? TempoMap::fromLane(lane->points) : nullptr;
    if (g.tempoMap == old) return;
    // Natural-rate recordings are physical-time anchors: reproject their beat placement,
    // never their source samples, when the musical ruler changes. Only tracks this edit left
    // alone (still shared with the published graph): an edit that moved clips itself (a
    // section move carrying clips and tempo together) placed them already.
    auto shared = [&](const std::shared_ptr<Track>& t) {
        if (!authoring_) return false;
        for (const auto& o : authoring_->tracks) if (o == t) return true;
        return false;
    };
    auto toBeat = [&](double seconds) {
        return g.tempoMap ? g.tempoMap->beatAt(seconds) : seconds * authoringBpm_ / 60.0;
    };
    for (auto& t : g.tracks) {
        if (!shared(t)) { // this edit's own clone: its placement stands, its takes follow the map
            for (auto& take : t->takes.write()) take.tempoMap = g.tempoMap;
            continue;
        }
        if (t->takes.empty() && std::none_of(t->clips.begin(), t->clips.end(), [](const auto& c) { return !c.warpEnabled; })) continue;
        t = cloneTrack(*t);
        for (auto& c : t->clips.write()) if (!c.warpEnabled) c.startBeat = toBeat(beatToSeconds(c.startBeat));
        for (auto& take : t->takes.write()) {
            take.originBeat = toBeat(beatToSeconds(take.originBeat));
            take.tempoMap = g.tempoMap;
        }
    }
}

// --- arrangement sections (specs/016) ---------------------------------------

void Engine::setSections(std::vector<Section> sections, bool checkpoint) {
    if (!authoring_) return;
    sections.erase(std::remove_if(sections.begin(), sections.end(),
                       [](const Section& s) { return !(s.lengthBeats > 0.0); }), // also drops NaN
        sections.end());
    for (auto& s : sections)
        if (!(s.startBeat > 0.0)) s.startBeat = 0.0;
    std::stable_sort(
        sections.begin(), sections.end(), [](const Section& a, const Section& b) { return a.startBeat < b.startBeat; });
    if (sections == authoring_->sections) return;  // nothing changed: no step
    auto g = std::make_shared<Graph>(*authoring_); // copy: tracks shared, graph-level fields kept
    g->sections = std::move(sections);
    if (checkpoint) publish(std::move(g));
    else
        publishRaw(std::move(g));
}

// --- project load (M7-6) ---------------------------------------------------

void Engine::reset() {
    // Stop playback/recording first so the audio thread reads nothing stale.
    transportStop();
    wb_ = {}; // abandon any in-flight warp-cache build (its clip pointer is about to dangle)
    seekBeats(0.0);
    recording_.store(false, std::memory_order_relaxed);
    abandonSessionPass(); // #971: the old project's performance is not written into the new one
    if (audioRecording_) stopAudioRecording();
    stopPreview();
    // Drop automation write/override state: its lane indices belong to the old project.
    activeWrites_.clear();
    overrides_.clear();
    autoRecord_.store(false, std::memory_order_relaxed);
    // Publish an empty graph (no undo checkpoint — a load is a fresh baseline)
    // and reset the id counter and history. A fresh master effect chain comes with it.
    auto empty = std::make_shared<Graph>();
    empty->masterTrack = std::make_shared<Track>(kMasterTrackId, TrackType::Audio);
    publishRaw(std::move(empty));
    panLawSnap_.store(true, std::memory_order_release); // a new project takes its law at once
    nextTrackId_ = 1;
    clearUndoHistory();
}

void Engine::clearUndoHistory() {
    // The stacks hold old authoring graphs only — never the live one — and every published
    // graph also stays in graphHist_ until the audio thread has moved past it, so dropping
    // them here frees nothing the audio thread can still be reading.
    undoStack_.clear();
    redoStack_.clear();
    compactNoteStates(true); // nothing refers to the saved states any more
    mixGestures_.clear(); // a gesture can't outlive the history it would land in
    touchGestures_.clear();
    undoGroupDepth_ = 0;
    undoGroupBase_ = 0;
}

bool Engine::trackMeter(int32_t trackId, float& peakL, float& peakR, float& rmsL, float& rmsR) const {
    auto t = findTrackAuthoring(trackId);
    if (!t) return false;
    peakL = t->meterPeakL();
    peakR = t->meterPeakR();
    rmsL = t->meterRmsL();
    rmsR = t->meterRmsR();
    return true;
}

int32_t Engine::readTrackMeters(NotaTrackMeterEntry* out, int32_t capacity) const {
    if (!authoring_) return 0;
    const auto& tracks = authoring_->tracks;
    const int32_t total = static_cast<int32_t>(tracks.size());
    if (out && capacity > 0) {
        const int32_t n = std::min(total, capacity);
        for (int32_t i = 0; i < n; ++i) {
            const auto& t = tracks[i];
            if (!t) {
                out[i] = {};
                out[i].track_id = -1;
                continue;
            }
            out[i].track_id = t->id();
            out[i].meter.peak_l = t->meterPeakL();
            out[i].meter.peak_r = t->meterPeakR();
            out[i].meter.rms_l = t->meterRmsL();
            out[i].meter.rms_r = t->meterRmsR();
        }
    }
    return total;
}

void Engine::applyTelemetryMode(const Graph& g, dsp::TelemetryMode mode) {
    auto applyTrack = [mode](Track& t) {
        if (t.instrument) t.instrument->setTelemetryMode(mode);
        for (auto& d : t.devices)
            if (d) d->setTelemetryMode(mode);
    };
    for (const auto& t : g.tracks)
        if (t) applyTrack(*t);
    if (g.masterTrack) applyTrack(*g.masterTrack);
}

void Engine::setTelemetryMode(dsp::TelemetryMode mode) {
    telemetryMode_.store(mode, std::memory_order_relaxed);
    if (authoring_) applyTelemetryMode(*authoring_, mode);
}

void Engine::masterMeter(float& peakL, float& peakR, float& rmsL, float& rmsR) const {
    peakL = masterPeakL_.load(std::memory_order_relaxed);
    peakR = masterPeakR_.load(std::memory_order_relaxed);
    rmsL = masterRmsL_.load(std::memory_order_relaxed);
    rmsR = masterRmsR_.load(std::memory_order_relaxed);
}

void Engine::setStreamThresholdBytes(int64_t bytes) {
    streamThresholdBytes_.store(std::max<int64_t>(0, bytes), std::memory_order_release);
}

void Engine::setSampleLoadPolicy(SampleLoadPolicy policy) {
    sampleLoadPolicy_.store(static_cast<int32_t>(policy), std::memory_order_release);
}

bool Engine::isSampleStreaming(int64_t sampleId) const {
    auto s = findSampleById(sampleId);
    return s && s->isStreaming();
}

void Engine::streamingStats(NotaStreamingStats& out) const {
    out = NotaStreamingStats{};
    out.stream_threshold_bytes = streamThresholdBytes();
    if (!authoring_) return;

    std::vector<int64_t> seen;
    auto visit = [&](const std::shared_ptr<SampleBuffer>& sb) {
        if (!sb) return;
        for (int64_t id : seen)
            if (id == sb->id) return;
        seen.push_back(sb->id);
        const int64_t mem = sb->memoryBytes();
        out.resident_sample_bytes += mem;
        if (sb->isStreaming()) {
            ++out.active_streams;
            const StreamRuntimeStats rs = sb->source->runtimeStats();
            out.stream_cache_bytes += rs.cacheBytes;
            out.pages_faulted += rs.pagesFaulted;
            out.pages_served_async += rs.pagesServedAsync;
            out.pages_served_sync += rs.pagesServedSync;
            out.rt_underruns += rs.rtUnderruns;
        }
    };

    for (const auto& t : authoring_->tracks) {
        if (!t) continue;
        for (const auto& c : t->clips) visit(c.sample);
        for (const auto& k : t->takes) visit(k.sample);
        for (const auto& sl : t->sessionSlots) visit(sl.audio.sample);
    }
}

void Engine::syncStreamingPlaybackState(bool playing, double beatHint) const {
    if (!authoring_) return;
    const double sr = transport_.sampleRate() > 0.0 ? transport_.sampleRate() : 44100.0;
    const double spb = authoringBpm_ > 0.0 ? (sr * 60.0 / authoringBpm_) : transport_.samplesPerBeat();
    for (const auto& t : authoring_->tracks) {
        if (!t) continue;
        for (const auto& c : t->clips) {
            if (!c.sample || !c.sample->source) continue;
            c.sample->source->setPlaybackActive(playing);
            if (beatHint >= 0.0 && spb > 0.0) {
                const double ratio = c.sample->sourceSampleRate / sr * c.pitchRatio();
                const int64_t len = c.effectiveLength();
                const double clipBeats = len / std::max(1e-9, ratio * spb);
                if (beatHint >= c.startBeat - 1.0 && beatHint <= c.startBeat + clipBeats) {
                    const double relFrames = std::max(0.0, (beatHint - c.startBeat) * spb * ratio);
                    const int64_t targetFrame = c.reversed
                        ? static_cast<int64_t>(c.sourceOffsetFrames + std::max(0.0, len - 1 - relFrames))
                        : static_cast<int64_t>(c.sourceOffsetFrames + relFrames);
                    c.sample->source->primeAround(targetFrame, c.reversed);
                }
            }
        }
        for (const auto& sl : t->sessionSlots) {
            if (sl.audio.sample && sl.audio.sample->source)
                sl.audio.sample->source->setPlaybackActive(playing);
        }
    }
}

void Engine::setHybridBufferingMode(HybridBufferMode mode) {
    if (hybrid_) {
        hybrid_->setMode(mode);
        if (mode == HybridBufferMode::Auto) hybrid_->onGraphChanged(authoring_);
    }
}

} // namespace nota
