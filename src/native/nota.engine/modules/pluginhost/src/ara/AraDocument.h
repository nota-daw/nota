// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "ara/AraArchive.h"
#include "nota/dsp/AraContracts.h"

#include <cstdint>
#include <memory>
#include <vector>

namespace nota::pluginhost {
class IHostedPluginInstance;
}

namespace nota::pluginhost::detail {

/// The ARA 2 document of one plug-in instance, kept in step with a track's clips (specs/155). The
/// ARA and JUCE types stay in the .cpp. Message thread only.
///
/// Edited versions stay in the document for as long as it lives, also when no clip uses them: an
/// undo can bring the clip back.
class AraDocument {
  public:
    /// Gives the plug-in its document. It must not have been prepared, or given its state or
    /// editor, yet. Null when it has no ARA 2.
    static std::unique_ptr<AraDocument> bind(IHostedPluginInstance& plugin);

    virtual ~AraDocument() = default;
    AraDocument() = default;
    AraDocument(const AraDocument&) = delete;
    AraDocument& operator=(const AraDocument&) = delete;

    [[nodiscard]] virtual bool canStretch() const noexcept = 0;
    [[nodiscard]] virtual bool sharesNotes() const noexcept = 0;

    /// Whether arrange() would add or remove regions: the plug-in must then be released first.
    [[nodiscard]] virtual bool changesRegions(const dsp::AraArrangement& arrangement) const = 0;
    virtual void arrange(const dsp::AraArrangement& arrangement) = 0;
    /// Takes every region from the renderer. The plug-in must be released. Before it is destroyed.
    virtual void removeRegions() = 0;

    virtual bool service() = 0;
    [[nodiscard]] virtual int32_t pendingAnalyses() const = 0;

    [[nodiscard]] virtual std::shared_ptr<dsp::AraVersion> findVersion(
        int32_t id, const dsp::AraAudio& audio) const = 0;
    [[nodiscard]] virtual bool hasStoredEdits(int32_t id) const = 0;
    /// The versions a clip still has, in the project or in the undo history, and the archives no
    /// clip has claimed yet.
    /// Where the plug-in fails, the edits as they were last stored or read.
    [[nodiscard]] virtual std::vector<AraArchive> store() const = 0;
    /// Whether the plug-in failed in the last store().
    [[nodiscard]] virtual bool editsUnsaved() const noexcept = 0;
    /// Edits for versions that are here replace theirs at once; the rest wait for a clip.
    virtual void load(std::vector<AraArchive> archives) = 0;

    /// One version's edits, to be taken over by another document of the same plug-in under a new id.
    [[nodiscard]] virtual AraArchive exportVersion(const dsp::AraVersion& version) const = 0;
    virtual void adopt(AraArchive archive, int32_t id) = 0;

    virtual void show(const dsp::AraVersion& version, double songStart, double songEnd) = 0;
    [[nodiscard]] virtual std::vector<dsp::AraNote> notes(
        const dsp::AraVersion& version, double songStart, double songEnd) = 0;
    [[nodiscard]] virtual dsp::AraTransportRequest takeTransportRequest() = 0;
};

} // namespace nota::pluginhost::detail
