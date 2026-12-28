// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include <juce_gui_basics/juce_gui_basics.h>

#include <cstdint>
#include <memory>

namespace nota::pluginhost {
class IHostedPluginInstance;
}

namespace nota::pluginhost::detail {

/// A plug-in's editor inside a window of the app, for the ARA view of its device card (specs/155).
/// Message thread.
class EmbeddedEditor final : public juce::Component {
  private:
    struct Passkey {
        explicit Passkey() = default;
    };

  public:
    /// Null where a plug-in can't be shown inside another window, or has no editor.
    static std::unique_ptr<EmbeddedEditor> create(IHostedPluginInstance& p, void* parentWindow, int width, int height);
    EmbeddedEditor(Passkey, std::unique_ptr<juce::Component> editor); // for create()
    ~EmbeddedEditor() override;

    /// Asks for a size, in pixels of the parent; the plug-in may take another one.
    void requestSize(int width, int height);
    /// The size it has, in the same pixels.
    [[nodiscard]] int editorWidth() const { return pixels(getWidth()); }
    [[nodiscard]] int editorHeight() const { return pixels(getHeight()); }

    /// The part of the parent window that shows, in its own pixels. False where that isn't possible.
    bool showOnly(int x, int y, int width, int height);

    void childBoundsChanged(juce::Component* child) override;

  private:
    class KeyWatch;
    [[nodiscard]] double pixelScale() const;
    [[nodiscard]] int pixels(int units) const { return juce::roundToInt(units * pixelScale()); }

    std::unique_ptr<juce::Component> editor_;
    std::unique_ptr<KeyWatch> keys_;
    void* parent_ = nullptr;
};

} // namespace nota::pluginhost::detail
