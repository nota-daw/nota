// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// ProgramBuilder — writes device-program bytes from C++ for the self-tests and the fuzz
// cases. It writes the sections exactly as the managed ProgramEmitter does, so the two
// sides check each other through the golden fixtures.

#pragma once

#include "program/Format.h"

#include <cstdint>
#include <string>
#include <vector>

namespace nota::customdevice {

class ProgramBuilder {
  public:
    explicit ProgramBuilder(uint8_t kind = 0) : kind_(kind) {}

    uint32_t constant(double v);
    void param(uint32_t id, uint8_t slot, double min, double max, double def, Curve curve = Curve::Linear,
        bool smoothed = false, std::string name = "Param", std::string unit = "");
    uint32_t buffer(uint8_t type, uint8_t channels, double size);
    /// A call site of the intrinsic named `name`, with its state placed after the last one.
    uint32_t site(const char* name);
    void deviceState(std::vector<double> init) { state_ = std::move(init); }
    void voiceState(std::vector<double> init) { voiceState_ = std::move(init); }
    void voices(uint8_t n) { voices_ = n; }
    void entry(Role role, uint16_t registers, const std::vector<Instr>& code);
    void latency(uint32_t samples) { latency_ = samples; }

    std::vector<uint8_t> bytes() const;

    static Instr op(Op o, uint8_t a = 0, uint8_t b = 0, uint8_t c = 0, uint32_t imm = 0) { return {o, a, b, c, imm}; }

  private:
    uint8_t kind_;
    uint32_t latency_ = 0;
    std::vector<ParamDef> params_;
    std::vector<double> constants_;
    std::vector<double> state_, voiceState_;
    uint8_t voices_ = 0;
    std::vector<BufferDef> buffers_;
    std::vector<SiteDef> sites_;
    uint32_t siteSlots_ = 0;
    std::vector<EntryDef> entries_;
    std::vector<Instr> code_;
};

} // namespace nota::customdevice
