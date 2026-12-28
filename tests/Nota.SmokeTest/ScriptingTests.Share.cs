// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Sharing user tools (specs/127 T134, US9): a tool exported here and imported by a Nota with
// an empty data folder is listed but off until allowed, then runs the same; a project's copy
// whose library twin has other text offers Update library / Update project, each one way.
// The custom-device half is DeviceLibraryTests.

using Nota.Scripting;
using Nota.Scripting.Library;
using Nota.Application.Scripts;

namespace Nota.SmokeTest;

internal static partial class ScriptingTests
{
    private static IEnumerable<(bool, string)> RunShare(ScriptingService s, Nota.Engine.Engine e, string dir)
    {
        var tool = s.Create("Shared tool", "log('shared');");
        string file = Path.Combine(dir, "shared" + ScriptExchange.Extension);
        yield return (ScriptingService.Export(tool, file) is null && File.Exists(file), "share: Export writes one .notatool file");

        // Another Nota: an empty data folder, its own trust store.
        string otherDir = Path.Combine(dir, "other-nota");
        var (other, _) = Make(e, otherDir);
        try
        {
            var (imported, why) = other.Import(file);
            yield return (imported is { Name: "Shared tool", Origin: ScriptOrigin.Library } && why is null
                          && other.TrustOf(imported) == ScriptTrustState.Untrusted,
                "share: an imported tool is in the library and off until allowed");
            other.Allow(imported!);
            yield return (other.TrustOf(imported!) == ScriptTrustState.Allowed && imported!.Source == tool.Source,
                "share: once allowed it is the same tool");
            var (again, _) = other.Import(file);
            yield return (again is not null && again.Id != imported.Id && again.Name != imported.Name,
                $"share: importing it twice keeps both, renamed ({again?.Name})");
            File.WriteAllText(file, "{ \"format\": \"nota.device\" }");
            var (none, notTool) = other.Import(file);
            yield return (none is null && notTool is not null, $"share: a file that is not a tool file is refused ({notTool})");
        }
        finally { other.Dispose(); }

        const string ProjectText = "export default tool({ name: 'Renamed in project', can: 'read', run() { return 1; } });";
        // A project that embeds the tool with other text: never chosen silently.
        var project = new Nota.Application.ProjectScript(tool.Id, "script", "Shared tool", ProjectText, 3, "", "", true);
        ((Nota.Application.IProjectScripts)s).Apply([project]);
        var embedded = s.Find(tool.Id)!;
        bool offered = embedded.Origin == ScriptOrigin.Project && s.LibraryTwin(embedded)?.Source == "log('shared');";
        yield return (offered && embedded.Source == ProjectText, "share: the project's copy is used, and its library twin is offered");
        s.UpdateProject(embedded);
        yield return (embedded.Source == "log('shared');" && s.LibraryTwin(embedded) is null, "share: Update project takes the library's text");
        ((Nota.Application.IProjectScripts)s).Apply([project]);
        embedded = s.Find(tool.Id)!;
        s.Allow(embedded);   // allowed here, so the library copy declares its tool from the new text
        s.UpdateLibrary(embedded);
        var library = new ScriptLibrary(dir).Load().FirstOrDefault(i => i.Id == tool.Id);
        yield return (library?.Source == ProjectText && s.LibraryTwin(embedded) is null, "share: Update library writes the project's text to the library");
        ((Nota.Application.IProjectScripts)s).Apply([]);
        yield return (s.Find(tool.Id)?.Tool?.Name == "Renamed in project",
            $"share: after Update library the library's tool is declared from the new text ({s.Find(tool.Id)?.Tool?.Name})");
        s.Delete(s.Find(tool.Id)!);
    }
}
