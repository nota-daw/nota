// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

/// A bare parent view to embed editors in.
class Lv2TestWindow {
  public:
    Lv2TestWindow();
    ~Lv2TestWindow();
    Lv2TestWindow(const Lv2TestWindow&) = delete;
    Lv2TestWindow& operator=(const Lv2TestWindow&) = delete;

    void* handle() const; ///< null without a display
    int childCount() const;

  private:
#if !defined(__APPLE__) && !defined(_WIN32)
    void* display_ = nullptr;
#endif
    void* window_ = nullptr;
};
