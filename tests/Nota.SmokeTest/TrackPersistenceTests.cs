// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class TrackPersistenceTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        using var engine = new Nota.Engine.Engine();
        var group = engine.Tracks.AddGroup();
        var child = engine.Tracks.AddAudio();
        engine.Tracks.SetGroup(child, group);
        var warnings = new List<string>();
        var doc = ProjectService.Capture(engine.Project(), new TransportState(120, 0, false, false), warnings);
        engine.Tracks.AddAudio();
        var restored = ProjectService.Apply(doc, engine.Project(), Path.GetTempPath());
        var after = ProjectService.Capture(engine.Project(), new TransportState(120, 0, false, false), warnings);
        yield return (warnings.Count == 0 && restored.Count == 0 &&
            doc.Tracks.Any(t => t.GroupId >= 0) &&
            doc.Tracks.Select(t => (t.Type, t.GroupId)).SequenceEqual(after.Tracks.Select(t => (t.Type, t.GroupId))),
            "track persistence: project open replaces the song and restores group relationships");
    }
}
