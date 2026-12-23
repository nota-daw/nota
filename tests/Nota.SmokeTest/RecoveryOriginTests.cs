// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The recovery snapshot names the bundle the next Save goes to. A Save As with no edit after it
// changes only that name, and the snapshot must follow it (#1036).

using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class RecoveryOriginTests
{
    public static IEnumerable<(bool, string)> Run(ProjectDocument doc, AudioIo audio)
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-recovery-" + Guid.NewGuid().ToString("N"));
        try
        {
            var svc = new RecoveryService(dir);
            svc.BeginSession();
            string? Origin() => new RecoveryService(dir).PendingRecovery()?.OriginalPath;
            string manifest = Path.Combine(dir, "project.nota", ProjectService.ManifestName);

            svc.Autosave(doc, audio, null);
            yield return (Origin() is null, "recovery: an untitled project has no Save destination");
            var written = File.GetLastWriteTimeUtc(manifest);
            yield return (svc.Autosave(doc, audio, "A.nota") && Origin() == "A.nota",
                "recovery: the first named save becomes the destination without an edit");
            yield return (svc.Autosave(doc, audio, "B.nota") && Origin() == "B.nota",
                "recovery: Save As without an edit moves the destination");
            yield return (File.GetLastWriteTimeUtc(manifest) == written, "recovery: …and the unchanged project isn't written again");
            yield return (!svc.Autosave(doc, audio, "B.nota"), "recovery: same project, same path — nothing to write");
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best-effort cleanup */ } }
    }
}
