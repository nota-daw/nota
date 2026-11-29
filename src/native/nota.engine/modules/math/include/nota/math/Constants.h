// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include <numbers>

namespace nota::math {

template <typename T> inline constexpr T pi = std::numbers::pi_v<T>;
template <typename T> inline constexpr T tau = T{2} * pi<T>;
template <typename T> inline constexpr T halfPi = pi<T> / T{2};
template <typename T> inline constexpr T quarterPi = pi<T> / T{4};
template <typename T> inline constexpr T sqrt2 = std::numbers::sqrt2_v<T>;
template <typename T> inline constexpr T invSqrt2 = sqrt2<T> / T{2};
template <typename T> inline constexpr T ln2 = std::numbers::ln2_v<T>;
template <typename T> inline constexpr T log2e = std::numbers::log2e_v<T>;

// Retain the exact floating-point values of rounded literals in existing DSP.
namespace rounded {
template <typename T> inline constexpr T invSqrt2To3Places = static_cast<T>(0.707);
inline constexpr double piTo14Places = 3.14159265358979;
inline constexpr float halfPiTo7Places = 1.5707963f;
inline constexpr double sqrt2To8Places = 1.41421356;
inline constexpr double sqrt2To10Places = 1.4142135624;
inline constexpr double invSqrt2To4Places = 0.7071;
inline constexpr float invSqrt2To5Places = 0.70711f;
inline constexpr double invSqrt2To8Places = 0.70710678;
inline constexpr double log2eTo11Places = 1.44269504089;
} // namespace rounded

} // namespace nota::math
