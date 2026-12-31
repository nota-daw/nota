// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#if defined(NOTA_SCANWORKER)
#define NOTA_PLUGINSCANNER_API
#elif defined(_WIN32)
#if defined(NOTA_PLUGINSCANNER_EXPORTS)
#define NOTA_PLUGINSCANNER_API __declspec(dllexport)
#else
#define NOTA_PLUGINSCANNER_API __declspec(dllimport)
#endif
#elif defined(__GNUC__) || defined(__clang__)
#define NOTA_PLUGINSCANNER_API __attribute__((visibility("default")))
#else
#define NOTA_PLUGINSCANNER_API
#endif
