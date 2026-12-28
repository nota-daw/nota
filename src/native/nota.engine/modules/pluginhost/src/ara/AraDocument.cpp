// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "ara/AraDocument.h"

#include "ara/AraHostInterfaces.h"
#include "nota/pluginhost/IHostedPluginInstance.h"

#include <juce_audio_processors/juce_audio_processors.h>

#include <pluginterfaces/vst/ivstcomponent.h>

#include <ARA_API/ARAVST3.h>

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstdio>
#include <iterator>
#include <map>
#include <memory>
#include <optional>
#include <string>
#include <utility>
#include <vector>

namespace nota::pluginhost::detail {
namespace {

using ARA::Host::DocumentController;

constexpr ARA::ARAPlugInInstanceRoleFlags kRoles =
    ARA::kARAPlaybackRendererRole | ARA::kARAEditorRendererRole | ARA::kARAEditorViewRole;

struct Region {
    dsp::AraRegion wanted;
    ARA::ARAPlaybackRegionRef ref = nullptr;
};

struct Version {
    std::shared_ptr<dsp::AraVersion> shared;
    std::string persistentId;
    ARA::ARAAudioModificationRef ref = nullptr;
    std::vector<std::unique_ptr<Region>> regions; // in song order
    // Set when the plug-in couldn't read the edits this version should have: where they are stored
    // now, and what the version is like without them, to tell whether it has been edited since.
    std::optional<AraArchive::Entry> unread;
    std::vector<uint8_t> untouched;
    bool settling = false; // `untouched` is taken again when the analysis is done
    // The edits as they were last stored or read, for when the plug-in fails to store them.
    std::shared_ptr<const AraArchive> usable; // the versions stored together share it
    AraArchive::Entry usableEntry;
};

struct Source {
    std::shared_ptr<const dsp::AraAudio> audio;
    ARA::ARAAudioSourceRef ref = nullptr;
    AraSourceStatus status;
    bool requested = false;
    std::vector<std::unique_ptr<Version>> versions;
};

/// One restoreObjectsFromArchive() call: which archived objects go into which of ours.
struct Restore {
    const AraArchive* archive = nullptr;
    std::vector<std::string> sourceFrom, sourceTo, versionFrom, versionTo;
    std::vector<AraArchive::Entry> entries; // the archived ones, under the ids ours have
    std::vector<Version*> versions;
};

std::vector<const char*> pointers(const std::vector<std::string>& v) {
    std::vector<const char*> out;
    out.reserve(v.size());
    for (const auto& s : v) out.push_back(s.c_str());
    return out;
}

const ARA::ARAPlugInExtensionInstance* bindVst3(juce::AudioPluginInstance& plugin, DocumentController& document) {
    const auto* client = plugin.getVST3Client();
    if (client == nullptr) return nullptr;
    auto* component = client->getIComponentPtr();
    ARA::IPlugInEntryPoint2* entry = nullptr;
    if (component == nullptr ||
        component->queryInterface(ARA::IPlugInEntryPoint2::iid, reinterpret_cast<void**>(&entry)) !=
            Steinberg::kResultOk ||
        entry == nullptr)
        return nullptr;
    const auto* bound = entry->bindToDocumentControllerWithRoles(document.getRef(), kRoles, kRoles);
    entry->release();
    return bound;
}

class Document final : public AraDocument {
  public:
    Document(juce::ARAFactoryWrapper factory, std::unique_ptr<juce::ARAHostDocumentController> controller,
        AraMusicalContent& content, AraTransport& transport)
        : factory_(std::move(factory)), controller_(std::move(controller)), dc_(controller_->getDocumentController()),
          content_(content), transport_(transport) {
        const juce::ARAEditGuard edit(dc_);
        auto props = juce::ARAHostModel::MusicalContext::getEmptyProperties();
        context_ = dc_.createMusicalContext(AraMusicalContent::hostRef(&content_), &props);
        updateSequence();
    }

    ~Document() override {
        const juce::ARAEditGuard edit(dc_);
        for (auto& s : sources_) {
            dc_.enableAudioSourceSamplesAccess(s->ref, false);
            for (auto& v : s->versions) {
                for (auto& r : v->regions) dc_.destroyPlaybackRegion(r->ref);
                dc_.destroyAudioModification(v->ref);
            }
            dc_.destroyAudioSource(s->ref);
        }
        dc_.destroyRegionSequence(sequence_);
        dc_.destroyMusicalContext(context_);
    }

    bool attach(juce::AudioPluginInstance& plugin) {
        extension_ = bindVst3(plugin, dc_);
        return extension_ != nullptr && ARA::Host::PlaybackRenderer(extension_).isProvided();
    }

    bool canStretch() const noexcept override {
        return (factory().supportedPlaybackTransformationFlags & ARA::kARAPlaybackTransformationTimestretch) != 0;
    }

    bool sharesNotes() const noexcept override {
        const auto& f = factory();
        return std::find(f.analyzeableContentTypes, f.analyzeableContentTypes + f.analyzeableContentTypesCount,
                   ARA::kARAContentTypeNotes) != f.analyzeableContentTypes + f.analyzeableContentTypesCount;
    }

    bool changesRegions(const dsp::AraArrangement& a) const override {
        if (std::any_of(a.copies.begin(), a.copies.end(), [&](const auto& c) { return find(*c) == nullptr; }))
            return true;
        std::map<const dsp::AraVersion*, size_t> wanted;
        for (const auto& r : a.regions) ++wanted[r.version.get()];
        size_t matched = 0;
        for (const auto& s : sources_)
            for (const auto& v : s->versions) {
                const auto it = wanted.find(v->shared.get());
                if ((it == wanted.end() ? 0 : it->second) != v->regions.size()) return true;
                if (it != wanted.end()) ++matched;
            }
        return matched != wanted.size();
    }

    void arrange(const dsp::AraArrangement& a) override {
        // The archive a copy starts from is made first: a document can't be stored while it is edited.
        std::vector<AraArchive> copies;
        std::map<const dsp::AraVersion*, size_t> copyOf;
        for (const auto& c : a.copies) {
            if (!c->startsFrom || find(*c) || copyOf.count(c.get())) continue;
            const Version* from = find(*c->startsFrom);
            if (from == nullptr) continue;
            copyOf[c.get()] = copies.size();
            copies.push_back(editsOf(*from, false));
        }

        std::vector<Restore> restores;
        {
            const juce::ARAEditGuard edit(dc_);
            if (a.tempo != content_.tempo || a.meter != content_.meter) {
                content_.tempo = a.tempo;
                content_.meter = a.meter;
                dc_.updateMusicalContextContent(context_, nullptr, ARA::ContentUpdateScopes::everythingIsAffected());
            }
            if (a.trackName != trackName_) {
                trackName_ = a.trackName;
                updateSequence();
            }

            const auto versionOf = [&](const std::shared_ptr<dsp::AraVersion>& shared) {
                if (Version* v = find(*shared)) return v;
                Version* v = &addVersion(shared);
                if (const auto c = copyOf.find(shared.get()); c != copyOf.end())
                    restores.push_back(copyRestore(copies[c->second], *v));
                else
                    claim(*shared, *v, restores, shared->startsFrom.get());
                shared->startsFrom.reset();
                return v;
            };
            for (const auto& c : a.copies) versionOf(c);
            std::map<Version*, std::vector<dsp::AraRegion>> wanted;
            for (const auto& r : a.regions)
                if (r.version && r.version->audio) wanted[versionOf(r.version)].push_back(r);
            for (auto& s : sources_)
                for (auto& v : s->versions) placeRegions(*v, wanted[v.get()]);
            restore(restores);
        }
        dropClaimed();
        keepUnread();
        for (auto& s : sources_) {
            if (s->requested) continue;
            s->requested = true;
            dc_.enableAudioSourceSamplesAccess(s->ref, true);
            const auto& f = factory();
            if (f.analyzeableContentTypesCount > 0)
                dc_.requestAudioSourceContentAnalysis(
                    s->ref, f.analyzeableContentTypesCount, f.analyzeableContentTypes);
        }
        refreshStates();
    }

    void removeRegions() override {
        const juce::ARAEditGuard edit(dc_);
        for (auto& s : sources_)
            for (auto& v : s->versions) {
                placeRegions(*v, {});
                v->shared->state.store(dsp::AraClipState::AsRecorded, std::memory_order_release);
            }
    }

    bool service() override {
        dc_.notifyModelUpdates();
        const bool changed = refreshStates();
        // What an analysis adds to a version is not an edit.
        for (auto& s : sources_)
            for (auto& v : s->versions)
                if (v->unread && v->settling && !analysing(*s)) {
                    v->untouched = archiveOf({v.get()}, false).bytes;
                    v->settling = false;
                }
        return changed;
    }

    int32_t pendingAnalyses() const override {
        int32_t n = 0;
        for (const auto& s : sources_)
            if (analysing(*s) &&
                std::any_of(s->versions.begin(), s->versions.end(), [](const auto& v) { return !v->regions.empty(); }))
                ++n;
        return n;
    }

    std::shared_ptr<dsp::AraVersion> findVersion(int32_t id, const dsp::AraAudio& audio) const override {
        for (const auto& s : sources_)
            if (s->audio->id() == audio.id())
                for (const auto& v : s->versions)
                    if (v->shared->id == id) return v->shared;
        return nullptr;
    }

    bool hasStoredEdits(int32_t id) const override {
        for (const auto& a : stored_)
            for (const auto& e : a.entries)
                if (e.versionId == id) return true;
        return false;
    }

    std::vector<AraArchive> store() const override {
        std::vector<Version*> live;
        for (const auto& s : sources_)
            for (const auto& v : s->versions)
                if (v->shared.use_count() > 1 && !onlyStored(*v)) live.push_back(v.get());
        std::vector<AraArchive> out;
        unsaved_ = false;
        if (!live.empty()) {
            const auto now = std::make_shared<AraArchive>();
            unsaved_ = !archive({live.begin(), live.end()}, true, *now);
            if (unsaved_) {
                std::fprintf(stderr, "[nota plugin] '%s' couldn't store its edits; the last ones it stored are saved\n",
                    factory().plugInName);
                out = lastUsable(live);
            } else {
                for (size_t i = 0; i < live.size(); ++i) keepUsable(*live[i], now, now->entries[i]);
                out.push_back(*now);
            }
        }
        out.insert(out.end(), stored_.begin(), stored_.end());
        return out;
    }

    bool editsUnsaved() const noexcept override { return unsaved_; }

    void load(std::vector<AraArchive> archives) override {
        stored_ = std::move(archives);
        std::vector<Restore> restores;
        for (auto& s : sources_)
            for (auto& v : s->versions) {
                v->unread.reset();
                claim(*v->shared, *v, restores);
            }
        if (!restores.empty()) {
            const juce::ARAEditGuard edit(dc_);
            restore(restores);
        }
        dropClaimed();
        keepUnread();
    }

    AraArchive exportVersion(const dsp::AraVersion& version) const override {
        const Version* v = find(version);
        return v != nullptr ? editsOf(*v, true) : AraArchive{};
    }

    void adopt(AraArchive archive, int32_t id) override {
        if (archive.entries.size() != 1 || archive.bytes.empty()) return;
        archive.entries.front().versionId = id;
        stored_.push_back(std::move(archive));
    }

    void show(const dsp::AraVersion& version, double songStart, double songEnd) override {
        ARA::Host::EditorView view(extension_);
        if (!view.isProvided()) return;
        std::vector<ARA::ARAPlaybackRegionRef> refs;
        if (const Version* v = find(version))
            for (const auto& r : v->regions)
                if (r->wanted.songStart < songEnd && r->wanted.songStart + r->wanted.songLength > songStart)
                    refs.push_back(r->ref);
        if (refs.empty()) return;
        const ARA::SizedStruct<ARA_STRUCT_MEMBER(ARAViewSelection, timeRange)> selection{
            refs.size(), refs.data(), 1u, &sequence_, nullptr};
        view.notifySelection(&selection);
    }

    std::vector<dsp::AraNote> notes(const dsp::AraVersion& version, double songStart, double songEnd) override {
        constexpr double kCut = 1e-3; // seconds past the end that aren't just a rounding
        std::vector<dsp::AraNote> out;
        const Version* v = find(version);
        if (v == nullptr) return out;
        for (const auto& r : v->regions) {
            const double from = std::max(songStart, r->wanted.songStart);
            const double to = std::min(songEnd, r->wanted.songStart + r->wanted.songLength);
            if (to - from < 1e-6 || !dc_.isPlaybackRegionContentAvailable(r->ref, ARA::kARAContentTypeNotes)) continue;
            const ARA::Host::ContentReader<ARA::kARAContentTypeNotes> reader(&dc_, r->ref);
            for (const auto& note : reader) {
                if (note.pitchNumber == ARA::kARAInvalidPitchNumber) continue;
                const double start = std::max(from, note.startPosition);
                const double noteEnd = note.startPosition + note.noteDuration;
                const double end = std::min(to, noteEnd);
                if (end <= start) continue;
                const bool cutAtStart = note.startPosition < from - kCut;
                const bool cutAtEnd = noteEnd > to + kCut;
                out.push_back({start, end - start, std::clamp<int32_t>(note.pitchNumber, 0, 127),
                    std::clamp(note.volume, 0.05f, 1.0f), cutAtStart, cutAtEnd});
            }
        }
        std::sort(out.begin(), out.end(), [](const auto& x, const auto& y) {
            return std::pair(x.startSeconds, x.pitch) < std::pair(y.startSeconds, y.pitch);
        });
        return out;
    }

    dsp::AraTransportRequest takeTransportRequest() override { return transport_.take(); }

  private:
    const ARA::ARAFactory& factory() const noexcept { return *factory_.get(); }

    bool reads(const std::string& formatId) const {
        const auto& f = factory();
        return formatId == f.documentArchiveID ||
               std::any_of(f.compatibleDocumentArchiveIDs,
                   f.compatibleDocumentArchiveIDs + f.compatibleDocumentArchiveIDsCount,
                   [&](const char* id) { return formatId == id; });
    }

    Version* find(const dsp::AraVersion& shared) const {
        for (const auto& s : sources_)
            for (const auto& v : s->versions)
                if (v->shared.get() == &shared) return v.get();
        return nullptr;
    }

    void updateSequence() {
        auto props = juce::ARAHostModel::RegionSequence::getEmptyProperties();
        props.name = trackName_.c_str();
        props.orderIndex = 0;
        props.musicalContextRef = context_;
        if (sequence_ == nullptr) sequence_ = dc_.createRegionSequence(nullptr, &props);
        else
            dc_.updateRegionSequenceProperties(sequence_, &props);
    }

    Source& sourceFor(const std::shared_ptr<const dsp::AraAudio>& audio) {
        for (auto& s : sources_)
            if (s->audio->id() == audio->id()) return *s;
        auto s = std::make_unique<Source>();
        s->audio = audio;
        s->status.audio = audio.get();
        auto props = juce::ARAHostModel::AudioSource::getEmptyProperties();
        props.name = audio->name().c_str();
        props.persistentID = audio->id().c_str();
        props.sampleCount = audio->frames();
        props.sampleRate = audio->sampleRate();
        props.channelCount = audio->channels();
        props.merits64BitSamples = ARA::kARAFalse;
        s->ref = dc_.createAudioSource(AraSourceStatus::hostRef(&s->status), &props);
        sources_.push_back(std::move(s));
        return *sources_.back();
    }

    Version& addVersion(const std::shared_ptr<dsp::AraVersion>& shared) {
        Source& source = sourceFor(shared->audio);
        auto v = std::make_unique<Version>();
        v->shared = shared;
        v->persistentId = araVersionPersistentId(shared->id, source.audio->id());
        auto props = juce::ARAHostModel::AudioModification::getEmptyProperties();
        props.name = source.audio->name().c_str();
        props.persistentID = v->persistentId.c_str();
        v->ref = dc_.createAudioModification(source.ref, nullptr, &props);
        source.versions.push_back(std::move(v));
        return *source.versions.back();
    }

    void setRegion(Region& region, const dsp::AraRegion& wanted, Version& version, bool create) {
        if (!create && region.wanted == wanted) return;
        region.wanted = wanted;
        auto props = juce::ARAHostModel::PlaybackRegion::getEmptyProperties();
        const bool stretched = std::abs(wanted.sourceLength - wanted.songLength) > 1e-9;
        props.transformationFlags = stretched && canStretch() ? ARA::kARAPlaybackTransformationTimestretch
                                                              : ARA::kARAPlaybackTransformationNoChanges;
        props.startInModificationTime = wanted.sourceStart;
        props.durationInModificationTime = wanted.sourceLength;
        props.startInPlaybackTime = wanted.songStart;
        props.durationInPlaybackTime = wanted.songLength;
        props.musicalContextRef = context_;
        props.regionSequenceRef = sequence_;
        props.name = region.wanted.name.c_str();
        props.color = nullptr;
        if (create) region.ref = dc_.createPlaybackRegion(version.ref, nullptr, &props);
        else
            dc_.updatePlaybackRegionProperties(region.ref, &props);
    }

    void placeRegions(Version& v, std::vector<dsp::AraRegion> wanted) {
        std::stable_sort(
            wanted.begin(), wanted.end(), [](const auto& a, const auto& b) { return a.songStart < b.songStart; });
        ARA::Host::PlaybackRenderer player(extension_);
        ARA::Host::EditorRenderer preview(extension_);
        while (v.regions.size() > wanted.size()) {
            const auto ref = v.regions.back()->ref;
            player.removePlaybackRegion(ref);
            if (preview.isProvided()) preview.removePlaybackRegion(ref);
            dc_.destroyPlaybackRegion(ref);
            v.regions.pop_back();
        }
        for (size_t i = 0; i < wanted.size(); ++i) {
            const bool create = i >= v.regions.size();
            if (create) v.regions.push_back(std::make_unique<Region>());
            setRegion(*v.regions[i], wanted[i], v, create);
            if (create) {
                player.addPlaybackRegion(v.regions[i]->ref);
                if (preview.isProvided()) preview.addPlaybackRegion(v.regions[i]->ref);
            }
        }
    }

    AraArchive archiveOf(const std::vector<const Version*>& versions, bool withSources) const {
        AraArchive a;
        archive(versions, withSources, a);
        return a;
    }

    static void keepUsable(Version& v, std::shared_ptr<const AraArchive> archive, AraArchive::Entry entry) {
        v.usable = std::move(archive);
        v.usableEntry = std::move(entry);
    }

    static std::vector<AraArchive> lastUsable(const std::vector<Version*>& versions) {
        std::vector<AraArchive> out;
        std::vector<const AraArchive*> from;
        for (const Version* v : versions) {
            if (!v->usable) continue;
            const auto at = std::find(from.begin(), from.end(), v->usable.get());
            if (at != from.end()) {
                out[static_cast<size_t>(at - from.begin())].entries.push_back(v->usableEntry);
                continue;
            }
            from.push_back(v->usable.get());
            out.push_back({v->usable->formatId, {v->usableEntry}, v->usable->bytes});
        }
        return out;
    }

    // False, and without bytes, when the plug-in can't store them.
    bool archive(const std::vector<const Version*>& versions, bool withSources, AraArchive& a) const {
        a.formatId = factory().documentArchiveID;
        std::vector<ARA::ARAAudioSourceRef> sources;
        std::vector<ARA::ARAAudioModificationRef> modifications;
        for (const Version* v : versions) {
            const auto& audio = *v->shared->audio;
            a.entries.push_back(
                {v->shared->id, v->persistentId, audio.id(), audio.frames(), audio.sampleRate(), audio.channels()});
            modifications.push_back(v->ref);
        }
        if (withSources)
            for (const auto& s : sources_)
                if (std::any_of(versions.begin(), versions.end(), [&](const Version* v) {
                        return std::any_of(
                            s->versions.begin(), s->versions.end(), [&](const auto& x) { return x.get() == v; });
                    }))
                    sources.push_back(s->ref);
        const ARA::SizedStruct<ARA_STRUCT_MEMBER(ARAStoreObjectsFilter, audioModificationRefs)> filter{
            withSources ? ARA::kARATrue : ARA::kARAFalse, sources.size(), sources.data(), modifications.size(),
            modifications.data()};
        AraArchiveWriter writer{&a.bytes};
        if (dc_.storeObjectsToArchive(AraArchiveWriter::hostRef(&writer), &filter)) return true;
        a.bytes.clear();
        return false;
    }

    // The plug-in couldn't read its edits, and it has none of its own since: only the stored ones count.
    bool onlyStored(const Version& v) const { return v.unread && archiveOf({&v}, false).bytes == v.untouched; }

    // One version's edits, for another version to start with.
    AraArchive editsOf(const Version& v, bool withSources) const {
        if (onlyStored(v))
            for (const auto& a : stored_)
                if (std::find(a.entries.begin(), a.entries.end(), *v.unread) != a.entries.end())
                    return {a.formatId, {*v.unread}, a.bytes};
        AraArchive a;
        if (!archive({&v}, withSources, a) && v.usable) return {v.usable->formatId, {v.usableEntry}, v.usable->bytes};
        return a;
    }

    static Restore copyRestore(const AraArchive& archive, Version& to) {
        Restore r{&archive, {}, {}, {}, {}, {}, {}};
        addVersion(r, archive.entries.front(), to);
        return r;
    }

    static void addVersion(Restore& r, AraArchive::Entry from, Version& to) {
        r.versionFrom.push_back(from.key);
        r.versionTo.push_back(to.persistentId);
        from.versionId = to.shared->id;
        r.entries.push_back(std::move(from));
        r.versions.push_back(&to);
    }

    // Finds the loaded edits for a version. A recording whose samples were rewritten since has
    // another id; it is still taken when nothing else in the archive could be meant.
    // A copy of a version that is still only stored leaves that one's edits where they are.
    // The first match is the latest one, also when it turns out that the plug-in can't read it.
    void claim(const dsp::AraVersion& shared, Version& v, std::vector<Restore>& restores,
        const dsp::AraVersion* copied = nullptr) {
        const int32_t id = copied != nullptr ? copied->id : shared.id;
        const auto& audio = *shared.audio;
        for (auto& a : stored_) {
            const auto matches = [&](const AraArchive::Entry& e, bool exact) {
                return e.versionId == id && (exact ? e.audioId == audio.id()
                                                   : e.frames == audio.frames() && e.channels == audio.channels() &&
                                                         e.sampleRate == audio.sampleRate());
            };
            auto it = std::find_if(a.entries.begin(), a.entries.end(), [&](const auto& e) { return matches(e, true); });
            if (it == a.entries.end() && std::count_if(a.entries.begin(), a.entries.end(),
                                             [&](const auto& e) { return matches(e, false); }) == 1)
                it = std::find_if(a.entries.begin(), a.entries.end(), [&](const auto& e) { return matches(e, false); });
            if (it == a.entries.end()) continue;
            auto r = std::find_if(restores.begin(), restores.end(), [&](const auto& x) { return x.archive == &a; });
            if (r == restores.end()) r = restores.insert(restores.end(), Restore{&a, {}, {}, {}, {}, {}, {}});
            if (std::find(r->sourceTo.begin(), r->sourceTo.end(), audio.id()) == r->sourceTo.end()) {
                r->sourceFrom.push_back(it->audioId);
                r->sourceTo.push_back(audio.id());
            }
            addVersion(*r, *it, v);
            if (copied == nullptr) claimed_.emplace_back(static_cast<size_t>(&a - stored_.data()), *it);
            return;
        }
    }

    void restore(const std::vector<Restore>& restores) {
        for (const auto& r : restores) {
            if (r.archive->bytes.empty()) continue;
            const auto sf = pointers(r.sourceFrom), st = pointers(r.sourceTo);
            const auto vf = pointers(r.versionFrom), vt = pointers(r.versionTo);
            const ARA::SizedStruct<ARA_STRUCT_MEMBER(ARARestoreObjectsFilter, audioModificationCurrentIDs)> filter{
                r.sourceFrom.empty() ? ARA::kARAFalse : ARA::kARATrue, sf.size(), sf.data(), st.data(), vf.size(),
                vf.data(), vt.data()};
            AraArchiveReader reader{&r.archive->bytes, r.archive->formatId.c_str()};
            if (reads(r.archive->formatId) &&
                dc_.restoreObjectsFromArchive(AraArchiveReader::hostRef(&reader), &filter)) {
                const auto read = std::make_shared<const AraArchive>(*r.archive);
                for (size_t i = 0; i < r.versions.size(); ++i) keepUsable(*r.versions[i], read, r.entries[i]);
                continue;
            }
            std::fprintf(stderr,
                "[nota plugin] '%s' couldn't read its saved edits of %d clip version(s); they are kept\n",
                factory().plugInName, static_cast<int>(r.versions.size()));
            unread_.push_back({r.archive->formatId, r.entries, r.archive->bytes});
            for (size_t i = 0; i < r.versions.size(); ++i) {
                r.versions[i]->unread = r.entries[i];
                r.versions[i]->untouched.clear();
                r.versions[i]->settling = true;
            }
        }
    }

    // After dropClaimed(), outside an edit: edits that couldn't be read are stored again as they were.
    void keepUnread() {
        if (unread_.empty()) return;
        // Before any older ones of the same versions.
        stored_.insert(
            stored_.begin(), std::make_move_iterator(unread_.begin()), std::make_move_iterator(unread_.end()));
        unread_.clear();
        for (auto& s : sources_)
            for (auto& v : s->versions)
                if (v->unread && v->settling) v->untouched = archiveOf({v.get()}, false).bytes;
    }

    // Only once the restore has read them.
    void dropClaimed() {
        for (const auto& [archive, entry] : claimed_) std::erase(stored_[archive].entries, entry);
        claimed_.clear();
        std::erase_if(stored_, [](const auto& a) { return a.entries.empty(); });
    }

    bool analysing(const Source& s) const {
        if (s.status.failed.load(std::memory_order_relaxed)) return false;
        const auto& f = factory();
        for (size_t i = 0; i < f.analyzeableContentTypesCount; ++i)
            if (dc_.isAudioSourceContentAnalysisIncomplete(s.ref, f.analyzeableContentTypes[i])) return true;
        return s.status.running.load(std::memory_order_relaxed);
    }

    bool refreshStates() {
        bool changed = false;
        for (auto& s : sources_) {
            const bool busy = analysing(*s);
            const float progress = busy ? s->status.progress.load(std::memory_order_relaxed) : 1.0f;
            const auto ready = s->status.failed.load(std::memory_order_relaxed) ? dsp::AraClipState::Failed
                               : busy                                           ? dsp::AraClipState::Analysing
                                                                                : dsp::AraClipState::Playing;
            for (auto& v : s->versions) {
                // One that already plays goes on while the plug-in looks at it again.
                const auto was = v->shared->state.load(std::memory_order_relaxed);
                const auto state = v->regions.empty() ? dsp::AraClipState::AsRecorded
                                   : was == dsp::AraClipState::Playing && ready == dsp::AraClipState::Analysing ? was
                                                                                                                : ready;
                changed |= state != was || v->shared->progress.load(std::memory_order_relaxed) != progress;
                v->shared->progress.store(progress, std::memory_order_relaxed);
                v->shared->state.store(state, std::memory_order_release);
            }
        }
        return changed;
    }

    juce::ARAFactoryWrapper factory_; // keeps the plug-in's module loaded
    std::unique_ptr<juce::ARAHostDocumentController> controller_;
    DocumentController& dc_;
    AraMusicalContent& content_; // both owned by the controller
    AraTransport& transport_;
    const ARA::ARAPlugInExtensionInstance* extension_ = nullptr;
    ARA::ARAMusicalContextRef context_ = nullptr;
    ARA::ARARegionSequenceRef sequence_ = nullptr;
    std::string trackName_;
    std::vector<std::unique_ptr<Source>> sources_;
    std::vector<AraArchive> stored_;
    std::vector<std::pair<size_t, AraArchive::Entry>> claimed_;
    std::vector<AraArchive> unread_; // while a restore goes on
    mutable bool unsaved_ = false;   // the last store() had to take older edits, or none
};

} // namespace

std::unique_ptr<AraDocument> AraDocument::bind(IHostedPluginInstance& plugin) {
    auto* instance = static_cast<juce::AudioPluginInstance*>(plugin.nativeJuceInstance());
    if (instance == nullptr || instance->getVST3Client() == nullptr) return nullptr;
    juce::ARAFactoryWrapper factory;
    juce::createARAFactoryAsync(*instance, [&](juce::ARAFactoryWrapper f) { factory = std::move(f); });
    // Archives of single objects came with the final ARA 2; earlier plug-ins stay ordinary effects.
    if (factory.get() == nullptr || factory.get()->highestSupportedApiGeneration < ARA::kARAAPIGeneration_2_0_Final)
        return nullptr;

    auto content = std::make_unique<AraMusicalContent>();
    auto transport = std::make_unique<AraTransport>();
    auto& contentRef = *content;
    auto& transportRef = *transport;
    auto controller = juce::ARAHostDocumentController::create(factory, "Nota", std::make_unique<AraAudioAccess>(),
        std::make_unique<AraArchiving>(), std::move(content), std::make_unique<AraModelUpdates>(),
        std::move(transport));
    if (controller == nullptr) return nullptr;
    auto document = std::make_unique<Document>(std::move(factory), std::move(controller), contentRef, transportRef);
    if (!document->attach(*instance)) return nullptr;
    return document;
}

} // namespace nota::pluginhost::detail
