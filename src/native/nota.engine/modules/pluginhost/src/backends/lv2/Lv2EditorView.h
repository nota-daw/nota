// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

namespace nota::pluginhost::detail::lv2 {

/// The LV2 UI class this platform can embed: X11UI, WindowsUI or CocoaUI.
const char* nativeUiClass() noexcept;
/// Puts the widget a UI returned into the parent view when the UI did not do so itself. True when it was moved
/// there, so detachWidget() must take it out again. Only Cocoa needs this.
bool attachWidget(void* parent, void* widget) noexcept;
void detachWidget(void* widget) noexcept;
/// The widget's size in the units the host window uses.
bool widgetSize(void* widget, int& width, int& height) noexcept;

} // namespace nota::pluginhost::detail::lv2
