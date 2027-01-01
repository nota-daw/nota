// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Aurora — the built-in wavetable synth (kind 5), reworked to the almanac's card.
// Each voice runs TWO wavetable oscillators (independent bank / position / warp / level /
// pitch) plus a sub oscillator, a unison stack (voices / detune / stereo spread), two
// state-variable filters with per-source routing (F1 / F2 / Both / Dry) in parallel or
// series, two envelopes (Env 1 = amp, Env 2 = free), two tempo-syncable LFOs, a generic
// 8×7 modulation matrix, EIGHT macros over twelve destinations, two performance wheels
// (pitch bend with a selectable range, mod wheel) and a built-in FX chain — drive
// (Tube / Tape / Fold, with a tone tilt), chorus (1× / 2× / 4×) and reverb
// (Room / Hall / Plate, with size) — each block switchable on its own. Four spectral
// banks (Analog / Pulse / Formant / Chroma); five warp modes (Off / Sync / Bend / PWM /
// Fold). All params ride the plugin-param interface → automation / persist / clone.
//
// Allocation-free after construction. The 512 KB wavetable set is built ONCE
// per process and shared by every instance — it is read-only data, and rebuilding it per
// voice-bank cost every new track (and every clone) eight million sines.
// Order of params is the persisted state layout — APPEND ONLY.
//
// DSP notes: pitch/phase-critical math stays std::-exact — the sub-oscillator sine, the
// wavetable position interpolation (readMorph), the table build (sharedTables), the LFO
// sine (the matrix can route it to pitch or a resonant cutoff), the chorus tap LFO and
// the drive Fold shaper (all measured over budget — see the .cpp) define the spectrum
// or its timing. Kept FastMath: the Tube drive via fast_math::tanhPrecise with a hoisted
// inverse drive gain (driveInvNorm, once per block), the warp Fold shaper and the unison
// pan gains via fast_math::sin/cos. Sleep: release + chorus/reverb tails ring past
// note-off (hasTail), auto-sleep after a silent hangover (engine skips render while
// idle; noteOn/noteOff/setParam wake).

#pragma once

#include "common/DeviceMath.h"
#include "common/SongLfoClock.h"
#include <nota/math/Constants.h>
#include <cstdint>
#include <nota/dsp/capabilities/IWavetableInstrument.h>
#include <nota/dsp/capabilities/ILfoPreview.h>
#include "common/EnvShape.h"
#include "nota/dsp/rt/SilenceGate.h"
#include "nota/dsp/rt/RtAttributes.h"
#include "nota/dsp/Instrument.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstring>
#include <memory>
#include <string>
#include <utility>
#include <vector>

namespace nota {

class WavetableSynth final : public Instrument,
                             public dsp::capabilities::IWavetableInstrument,
                             public dsp::capabilities::ILfoPreview {
  public:
    static constexpr int kSources = 8; // Env1, Env2, LFO1, LFO2, Vel, Key, ModWhl, Rand
    static constexpr int kDests = 7;   // Pitch, Osc2 Pitch, Position, Cutoff, Reso, Level, Pan
    static constexpr int kMacros = 8;
    // Macros reach further than the matrix: the seven voice-bus destinations above sit at
    // indices 0, 2, 4, 6, 7, 9 and 11 of this twelve-entry list, exactly where a
    // seven-entry normalized value rounds to — so a patch saved against the old list still
    // points at the same destination. The other five act on the block snapshot instead.
    //   0 Pitch · 1 Warp · 2 Osc 2 Pitch · 3 Osc 2 Level · 4 Position · 5 Sub Level
    //   6 Cutoff · 7 Reso · 8 Unison · 9 Level · 10 Drive · 11 Pan
    static constexpr int kMacroDests = 12;

    enum Param {
        // ---- original 11 (v1): Osc1 table/pos/warp, Env1 ADSR, Fil1 cutoff/reso, gain ----
        Table = 0,
        Position,
        Warp,
        Unison,
        Attack,
        Decay,
        Sustain,
        Release,
        Cutoff,
        Resonance,
        Gain,
        // ---- appended (v2, mockup 2j) ----
        Osc1WarpMode,
        Osc1Level,
        Osc1Oct,
        Osc1Semi,
        Osc1Detune,
        Osc1On, // 11..16
        Osc2Table,
        Osc2Position,
        Osc2Warp,
        Osc2WarpMode,
        Osc2Level,
        Osc2Oct,
        Osc2Semi,
        Osc2Detune,
        Osc2On, // 17..25
        SubLevel,
        SubOct,
        SubWave, // 26..28
        UniDetune,
        UniSpread, // 29,30
        Fil1Type,
        Fil1Slope,
        Fil1Env,
        Fil1Lfo,
        Fil1Key, // 31..35
        Fil2Type,
        Fil2Freq,
        Fil2Reso,
        Fil2Slope,
        Fil2Env,
        Fil2Lfo,
        Fil2Key, // 36..42
        RouteOsc1,
        RouteOsc2,
        RouteSub,
        FilSeries, // 43..46 (route 0..3 = F1/F2/Both/Dry)
        Env2Attack,
        Env2Decay,
        Env2Sustain,
        Env2Release, // 47..50
        Lfo1Rate,
        Lfo1Depth,
        Lfo1Shape,
        Lfo1Sync, // 51..54
        Lfo2Rate,
        Lfo2Depth,
        Lfo2Shape, // 55..57
        FxDrive,
        FxChorus,
        FxChorusRate,
        FxReverb, // 58..61
        ModWheel,
        MonoMode,                                   // 62,63
        MatrixBase,                                 // 64 (56 entries)
        MacroBase = MatrixBase + kSources * kDests, // 120 (24 entries)
        // ---- appended (v3, almanac rework): wheels, output pan, LFO 2 sync, FX blocks ----
        ExtraBase = MacroBase + kMacros * 3, // 144
        Bend = ExtraBase,
        BendRange,
        OutPan,
        Lfo2Sync, // 144..147
        FxDriveOn,
        FxDriveMode,
        FxTone, // 148..150
        FxChorusOn,
        FxChorusVoices, // 151,152
        FxReverbOn,
        FxReverbMode,
        FxReverbSize, // 153..155
        // ---- appended (v4, #531): the envelope shapes — 0.5 = straight, Exp off ----
        DCurve,
        RCurve,
        EnvExp, // 156..158 Env 1
        E2DCurve,
        E2RCurve,
        E2EnvExp,  // 159..161 Env 2
        kNumParams // 162
    };
    static int matrixIdx(int s, int d) { return MatrixBase + s * kDests + d; }
    static int macroIdx(int m, int f) { return MacroBase + m * 3 + f; }

    WavetableSynth();
    ~WavetableSynth() override;

    int32_t kind() const override { return 5; }
    const char* displayName() const override { return "Nota Aurora"; }

    // The mod wheel (CC1) moves the Mod Wheel control, as a learned knob would (specs/020).
    void controller(int32_t ctl, float value) override;
    void setSampleRate(double sr) override;

    // MPE: bend → pitch (a keyboard's wheel uses the patch's Bend Range), pressure → level +
    // both cutoffs, slide → both oscillators' wavetable position (±half the table).
    bool supportsMpe() const override { return true; }
    void noteExpression(int32_t pitch, int32_t dim, float value) override;
    void setTransport(double, double samplesPerBeat, bool) override;
    int32_t activeVoiceCount() const override { return activeVoices_.load(std::memory_order_relaxed); }

    // Sleep contract: release + chorus/reverb tails ring past note-off (the engine-visible
    // tail). Settles after the hangover; noteOn/noteOff/setParam wake.
    bool hasTail() const override { return true; }
    bool isIdle() const override { return gate_.isSleeping(); }
    void wake() override;
    void setSleepMode(dsp::PluginSleepMode mode) override {
        Instrument::setSleepMode(mode);
        gate_.setSleepMode(mode);
    }

    // ---- parameters --------------------------------------------------------
    int32_t pluginParamCount() const override { return kNumParams; }
    std::string pluginParamId(int32_t i) const override;
    std::string pluginParamName(int32_t i) const override;
    float pluginParamGet(int32_t i) const override {
        return (i >= 0 && i < kNumParams) ? pn_[i].load(std::memory_order_relaxed) : 0.0f;
    }
    void pluginParamSet(int32_t i, float v) override;
    // The id → index table is the same for every instance, so build it once: a preset
    // apply looks up every one of its parameters, and the linear scan used to rebuild
    // each id's string on the way past it.
    int32_t pluginParamIndexOfId(const std::string& id) const override;

    std::vector<uint8_t> getState() const override { return stateWith(true); }
    void setState(const uint8_t* data, int32_t size) override;
    std::shared_ptr<Instrument> clone() const override;

    // ---- custom wavetables (specs/053) -------------------------------------
    // Message thread. Each oscillator can hold one imported table (AuroraTable.h) and a
    // source flag that picks it over the built-in bank. A new table set is published
    // through a SnapshotHistory, so the audio thread reads it through a raw pointer
    // and never frees it; the flags are plain atomics. With no table or flag set, the
    // synth, its state blob and its sound are exactly what they were before.
    void setTable(int osc, std::shared_ptr<const AuroraTable> t); // also selects it and clears "missing"
    void clearTable(int osc);                                     // back to the built-in
    void setSource(int osc, bool custom) {
        if (osc >= 0 && osc < 2) useCustom_[osc].store(custom ? 1 : 0, std::memory_order_relaxed);
    }
    void setMissing(int osc, const std::string& name);
    std::shared_ptr<const AuroraTable> table(int osc) const;
    bool useCustom(int osc) const {
        return osc >= 0 && osc < 2 && useCustom_[osc].load(std::memory_order_relaxed) != 0;
    }
    std::string missingName(int osc) const;
    // The state blob, with the table frames (getState) or without them (a project save,
    // which keeps each table as its own sample file). contracts/state-blob.md.
    std::vector<uint8_t> stateWith(bool includeTables) const;
    void setWavetable(int32_t osc, std::shared_ptr<const dsp::WavetableAsset> t) override {
        setTable(osc, std::move(t));
    }
    void clearWavetable(int32_t osc) override { clearTable(osc); }
    void setWavetableSource(int32_t osc, bool custom) override { setSource(osc, custom); }
    void setWavetableMissing(int32_t osc, const std::string& name) override { setMissing(osc, name); }
    std::shared_ptr<const dsp::WavetableAsset> wavetable(int32_t osc) const override { return table(osc); }
    bool usesCustomWavetable(int32_t osc) const override { return useCustom(osc); }
    std::string missingWavetableName(int32_t osc) const override { return missingName(osc); }
    std::vector<uint8_t> serializeState(bool includeTables) const override { return stateWith(includeTables); }
    int32_t lfoPreview(int32_t part, int32_t side, int32_t lfo, float* output, int32_t count,
        dsp::capabilities::LfoPreviewPosition& position) const override;

    // Live follow (specs/053 data model § Scope telemetry): [0]/[1] the position Osc 1 /
    // Osc 2 of the most recently started sounding voice played at the end of the last
    // block (−1 = none), [2]/[3] the serials of the two tables (0 = none), [4] voices,
    // [5] which oscillators play their imported table. Then, from [kScopeN], the envelope
    // telemetry for the editor's graphs (#531): the newest sounding voice's Env 1 stage and
    // progress, then Env 2's (stage 0 A · 1 D · 2 S · 3 R · 4 none).
    static constexpr int32_t kScopeN = 6;
    int32_t scopeRead(float* out, int32_t maxN) const override;

    void noteOn(int32_t pitch, float velocity) override;
    void noteOff(int32_t pitch) override;
    void allNotesOff() override;

    void render(float* out, int32_t frames) override;
    void renderWithAutomation(
        float* out, int32_t frames, const dsp::AutomationRenderContext& automation, int32_t offset) override;

    // A built-in bank, its frames back to back.
    static constexpr int kBankFrames = 16;
    static const float* bankFrames(int bank) {
        return sharedTables() + static_cast<size_t>(bank) * kFrames * kTableSize;
    }

  private:
    static constexpr int kBanks = 4, kFrames = 16, kTableSize = 2048, kUnison = 7, kVoices = 16;
    static constexpr int kRevCombs = 4, kRevAll = 2;

    enum class Stage { Attack, Decay, Sustain, Release, Off };
    struct SvfCoef {
        double a1 = 0, a2 = 0, a3 = 0, k = 1;
    };
    struct Voice {
        bool active = false;
        int32_t pitch = 0;
        double freq = 0, ktOct = 0, rand = 0;
        double ph1[kUnison] = {}, ph2[kUnison] = {}, subPh = 0;
        float velocity = 0, env = 0, env2 = 0;
        Stage stage = Stage::Attack, stage2 = Stage::Attack;
        EnvShapeState shape, shape2; // the curve of each envelope's current stage
        SvfCoef f[2];
        double ic1L[2] = {}, ic2L[2] = {}, ic1R[2] = {},
               ic2R[2] = {}; // L = 1st stage, R = 2nd slope stage; [i] = filter i
        double sc1L[2] = {}, sc2L[2] = {}, sc1R[2] = {}, sc2R[2] = {}; // the same filters' state for the unison side
        void clearSide() {
            for (int i = 0; i < 2; ++i) sc1L[i] = sc2L[i] = sc1R[i] = sc2R[i] = 0.0;
        }
        int32_t modCount = 0;
        uint64_t seq = 0; // note-on order, for the scope's newest voice
        VoiceExpr ex;     // MPE bend / pressure / slide
        float exBendAt = 0.0f;
        double exBendMul = 1.0;
    };

    float wheelRange() const { return static_cast<float>(std::round(1.0 + get(BendRange) * 11.0)); } // semitones
    void set(int i, float v) { pn_[i].store(v, std::memory_order_relaxed); }
    float get(int i) const { return pn_[i].load(std::memory_order_relaxed); }

    // The mono held stack: one entry per press, oldest first (#1386). A key-up drops the
    // oldest press of its pitch, so a pitch pressed twice stays held until its second key-up.
    void pushHeld(int32_t pitch);
    bool popHeld(int32_t pitch);

    double bip(int i) const { return (get(i) - 0.5) * 2.0; }
    int bankOf(int p) const { return std::clamp(static_cast<int>(std::lround(get(p) * (kBanks - 1))), 0, kBanks - 1); }
    int warpModeOf(int p) const { return std::clamp(static_cast<int>(std::lround(get(p) * 4.0f)), 0, 4); }
    int filtType(int p) const { return std::clamp(static_cast<int>(std::lround(get(p) * 4.0f)), 0, 4); }
    int shapeOf(int p) const { return std::clamp(static_cast<int>(std::lround(get(p) * 3.0f)), 0, 3); }
    int routeOf(int p) const { return std::clamp(static_cast<int>(std::lround(get(p) * 3.0f)), 0, 3); }
    static int macroDestOf(float v) {
        return std::clamp(static_cast<int>(std::lround(v * (kMacroDests - 1))), 0, kMacroDests - 1);
    }
    static double resoToK(double r) { return std::clamp(2.0 - 1.94 * std::clamp(r, 0.0, 1.0), 0.06, 2.0); }
    double pitchMul(int oct, int semi, int det) const {
        int o = static_cast<int>(std::lround((get(oct) - 0.5) * 6));
        int s = static_cast<int>(std::lround((get(semi) - 0.5) * 24));
        double c = (get(det) - 0.5) * 100;
        return std::exp2(o + s / 12.0 + c / 1200.0);
    }

    static void routeAdd(int route, double s, double& in1, double& in2, double& dry) {
        switch (route) {
        case 0: in1 += s; break;
        case 1: in2 += s; break;
        case 2:
            in1 += s;
            in2 += s;
            break;
        default: dry += s;
        }
    }

    void setSvf(SvfCoef& c, double fc, double k) const;
    static double svf(const SvfCoef& c, double& ic1, double& ic2, double in, int type);

    // Filter 1 and 2 on one signal, in parallel or series, through one set of integrator
    // state (a = first stage, b = the second slope stage; [i] = filter i).
    static double filterPair(const SvfCoef* f, double* ic1a, double* ic2a, double* ic1b, double* ic2b, double in1,
        double in2, bool series, int t1, int t2, bool slope1, bool slope2);

    // Warp mode applied to the read phase (Off/Sync/Bend/PWM/Fold — Fold post-processes output).
    static double warpRead(int mode, double phase, double amt);
    static float foldOut(float s, double amt);

    // One oscillator: a unison stack of wavetable reads, detuned in cents and spread
    // across the stereo field with equal power. Returns the mid (which the filters see)
    // and, through `sideOut`, the half-difference the spread opens up.
    // detF/panL/panR/norm are block-constant per-unison data prepared by render().
    float oscStack(double* ph, double inc, int bank, float pos, int mode, double warpAmt, int uniN, const double* detF,
        const float* panL, const float* panR, float norm, float& sideOut) const;
    // Sub oscillator: the sine DEFINES pitch and stays std::-exact.
    static float subOsc(int wave, double ph) {
        switch (wave) {
        case 1: return ph < 0.5 ? 1.0f : -1.0f;
        case 2: return static_cast<float>(4.0 * std::fabs(ph - 0.5) - 1.0);
        default: return static_cast<float>(std::sin(nota::math::tau<double> * ph));
        }
    }

    const float* frame(int bank, int f) const {
        return tables_ + static_cast<size_t>((bank * kFrames) + f) * kTableSize;
    }
    // Wavetable position interpolation — pitch-critical, stays std::-exact.
    static float readMorph(const float* t0, const float* t1, float ff, double phase) {
        const double x = phase * kTableSize;
        int i0 = static_cast<int>(x) & (kTableSize - 1);
        int i1 = (i0 + 1) & (kTableSize - 1);
        const float xf = static_cast<float>(x - std::floor(x));
        const float a = t0[i0] + (t0[i1] - t0[i0]) * xf;
        const float b = t1[i0] + (t1[i1] - t1[i0]) * xf;
        return a + (b - a) * ff;
    }
    // The same interpolation for an imported table's mip level of `len` samples.
    static float readMorphSized(const float* t0, const float* t1, float ff, double phase, int len) {
        const double x = phase * len;
        int i0 = static_cast<int>(x) & (len - 1);
        int i1 = (i0 + 1) & (len - 1);
        const float xf = static_cast<float>(x - std::floor(x));
        const float a = t0[i0] + (t0[i1] - t0[i0]) * xf;
        const float b = t1[i0] + (t1[i1] - t1[i0]) * xf;
        return a + (b - a) * ff;
    }
    // oscStack over an imported table: the mip level is picked per read from the
    // fastest unison voice's increment and the warp mode's harmonic bias (research R4),
    // so a bright table played high stays below Nyquist.
    float oscStackCustom(double* ph, double inc, const AuroraTable& t, float pos, int mode, double warpAmt, int uniN,
        const double* detF, double maxDet, const float* panL, const float* panR, float norm, float& sideOut) const;
    static float harmAmp(int bank, float t, int n);
    // The four banks × sixteen frames are the same read-only 512 KB for every instance and
    // every clone, so they are built once, on first use, and handed out as a pointer.
    // The build defines the spectrum: stays std::-exact.
    static const float* sharedTables();

    static double lfoValue(int shape, double ph, float sh);
    // The synced division's cycle in beats (0 = free rate).
    double syncBeats(int sync) const {
        static const double beats[8] = {0, 4, 2, 1, 0.5, 0.25, 0.125, 0.0625};
        return beats[std::clamp(static_cast<int>(std::lround(get(sync) * 7.0f)), 0, 7)];
    }
    double lfoInc(int rate, int sync) const {
        const double b = syncBeats(sync);
        if (b > 0.0 && spb_ > 0.0) return 1.0 / (b * spb_);
        return expMap(get(rate), 0.05, 20.0) / sampleRate_;
    }

    // FX · drive. Tube is the soft symmetric tanh this always had; Tape adds the second
    // harmonic a tape stage leans on; Fold turns the curve back on itself past the top.
    // invNorm is the hoisted 1/tanh(drive*0.7+1) (Tube only; ignored by Tape/Fold).
    static float driveSample(int mode, float x, float amt, float invNorm);
    // A tilt around the middle: negative darkens (one-pole low-pass), positive lifts the
    // top (the signal plus what the low-pass throws away).
    static float tone(float& z, float x, float coef);

    // FX · a stereo chorus of 1, 2 or 4 modulated taps, and a compact Freeverb whose
    // feedback and damping the mode + size choose.
    void chorus(float l, float r, float amt, int voices, double rateHz, float& outL, float& outR);
    void reverb(float l, float r, float fb, float damp, float& outL, float& outR);

    static double expMap(double v, double lo, double hi) { return lo * std::pow(hi / lo, std::clamp(v, 0.0, 1.0)); }
    float rateOf(int p, double lo, double hi) const {
        return static_cast<float>(1.0 / (expMap(get(p), lo, hi) * sampleRate_));
    }
    float frand() {
        rng_ = rng_ * 1664525u + 1013904223u;
        return static_cast<float>(rng_ >> 8) / 16777216.0f;
    }
    Voice* findFreeVoice() {
        for (auto& v : voices_)
            if (!v.active) return &v;
        Voice* q = &voices_[0];
        for (auto& v : voices_)
            if (v.env < q->env) q = &v;
        return q;
    }

    struct Comb {
        std::vector<float> buf;
        int idx = 0;
        float store = 0;
    };
    struct Allp {
        std::vector<float> buf;
        int idx = 0;
    };

    struct BlockScalars;
    struct BlockArrays;
    struct BatchParams;
    struct BatchWork;
    struct BendAutomation;
    NOTA_NOINLINE BlockScalars snapshotBlockParams(int32_t frames, BlockArrays& a);
    NOTA_NOINLINE bool publishBlockTelemetry(const BlockScalars& s, const BlockArrays& a) noexcept;
    void stepFilterSmoothing(
        const BlockScalars& s, double& f1base, double& f2base, double& reso1, double& reso2) noexcept;
    void stepLfos(const BlockScalars& s, double& lfo1, double& lfo2) noexcept;
    float processFxAndMixSample(const BlockScalars& s, float mixL, float mixR, float* dstSample) noexcept;
    bool renderVoiceSample(const BlockScalars& s, const BlockArrays& a, Voice& v, double bendMul, double lfo1,
        double lfo2, const BatchWork* bw, int32_t bwIdx, double scalarF1, double scalarF2, double scalarR1,
        double scalarR2, float& outL, float& outR) const noexcept;
    template <bool Automated>
    void renderVoiceBatch(const BatchParams& bp, const BatchWork& bw, int32_t chunk, Voice* const* vList, int vCount,
        float* dstL, float* dstR) const;
    template <bool Automated> void renderBlock(float* out, int32_t frames, BendAutomation* bend);
    template <bool Automated> NOTA_NOINLINE bool renderLinear(float* out, int32_t frames, BendAutomation* bend);
    template <bool Automated> NOTA_NOINLINE bool renderBatched(float* out, int32_t frames, BendAutomation* bend);

    static constexpr int32_t kModChunk = 1024;
    Voice voices_[kVoices];
    double sampleRate_ = 44100.0, spb_ = 0.0;
    // The block's start beat and whether the transport plays (setTransport): a synced LFO
    // takes its phase from the song position while it plays (#676).
    double beat_ = 0.0;
    bool playing_ = false;
    // Frames rendered since setTransport: the engine renders a block in slices, up to each
    // note or expression event, with one setTransport for the whole block.
    int64_t sinceBlock_ = 0;
    float exprCoef_ = exprSmoothCoef(44100.0);
    GlobalExpr gexpr_; // pitch wheel / channel pressure (pitch −1)
    double lfoPhase1_ = 0, lfoPhase2_ = 0, chorusPh_ = 0;
    // Cycle 0 holds its own S&H step too, so the opening repeats after any history (#1187).
    float lfoSh1_ = SongLfoClock::shValue(0, 1), lfoSh2_ = SongLfoClock::shValue(0, 2);
    int64_t lfoCyc1_ = 0, lfoCyc2_ = 0; // the LFOs' cycle indices: S&H takes a value per cycle (#1187)
    // Transport starts and jumps: free LFOs and the chorus re-anchor to the song (#1187).
    SongLfoClock clock_;
    uint32_t rng_ = 0x51ed270bu;
    const float* tables_ = nullptr; // shared, read-only (sharedTables)
    std::vector<float> chorusBuf_;
    int chorusW_ = 0;
    float toneL_ = 0, toneR_ = 0;
    Comb revC_[kRevCombs];
    Allp revA_[kRevAll];
    std::atomic<int32_t> activeVoices_{0};
    // The filters' base cutoffs (log2 Hz) and resonances, eased toward the knobs per sample
    // (#531): the control-rate update then steps a little at a time, not a whole turn at once.
    double f1Sm_ = -1e9, f2Sm_ = -1e9, r1Sm_ = 0.0, r2Sm_ = 0.0;
    int lastVoice_ = -1;            // the voice started last — the one the envelope graphs follow
    std::atomic<float> envTele_[4]; // Env 1 stage, progress, Env 2 stage, progress
    std::atomic<float> pn_[kNumParams];

    // Custom tables (message thread publishes, audio thread reads live()).
    SnapshotHistory<const AuroraTableSet> tableSet_;
    std::atomic<uint8_t> useCustom_[2] = {0, 0};
    void publishSet(std::shared_ptr<AuroraTableSet> s) { tableSet_.publish(std::move(s)); }
    std::shared_ptr<AuroraTableSet> copySet() const {
        auto cur = tableSet_.current();
        return cur ? std::make_shared<AuroraTableSet>(*cur) : std::make_shared<AuroraTableSet>();
    }
    uint64_t noteSeq_ = 0;
    static constexpr int kMonoStack = 32; // like Nota Bass's stack (#1386)
    int32_t held_[kMonoStack] = {};       // keys down, oldest first (mono falls back through them)
    int heldCount_ = 0;
    std::atomic<float> scope_[kScopeN] = {-1.0f, -1.0f, 0.0f, 0.0f, 0.0f, 0.0f};

    // Auto-sleep hangover (flag only — the engine skips render while idle).
    static constexpr uint64_t kIdleSamples = 16384;
    dsp::SilenceGate gate_{kIdleSamples};
    std::unique_ptr<BatchWork> batchWork_;
};

} // namespace nota
