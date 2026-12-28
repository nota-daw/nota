// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

static partial class Cases
{
    static void Policy()
    {
        try
        {
            CompilerInputs.Read(Path.GetRandomFileName(), "Nota.App", [], "test").ToArray();
            throw new InvalidOperationException("Missing inputs were accepted");
        }
        catch (DirectoryNotFoundException) { Console.WriteLine("[PASS] Missing inputs fail closed"); }
        var item = new Finding("SIZE", "Panel", "", 502, "A.cs", 1, 502);
        var limits = new Dictionary<string, int> { [item.Key] = 501 };
        Expect(BaselinePolicy.Growth([item], limits).Any(), "SIZE rejects increased baseline");
        Expect(BaselinePolicy.Growth([item with { Owner = "Other", Value = 501 }], limits).Any(),
            "SIZE rejects owner changes");
        var trusted = new Snapshot(1, "Enforce", limits);
        var widened = new Snapshot(1, "Enforce", new() { [item.Key] = 502 });
        var report = new Report("test", 1, [item]);
        Promotion(item, report, trusted, widened);
        Reject(() => BaselinePolicy.Validate(report, trusted, widened, [], false), "Reject widened ceilings");
        Reject(() => BaselinePolicy.Validate(report with { Findings = [] }, trusted, trusted, [], false),
            "Require removal of obsolete ceilings");
        Expect(BaselinePolicy.Validate(report, trusted, trusted, [], false).Length == 1,
            "Report growth by exact key");
        Reject(() => BaselinePolicy.Validate(report, trusted, trusted, [], true), "Reject nonempty final debt");
        var empty = new Snapshot(1, "Enforce", new());
        Expect(BaselinePolicy.Validate(report with { Findings = [] }, empty, empty, [], true).Length == 0,
            "Complete final fixture passes");
        var renamed = item with { Owner = "Renamed", Value = 501 };
        var mapped = new Snapshot(1, "Enforce", new() { [renamed.Key] = 501 },
            [new Rename(item.Key, renamed.Key, "reviewer")]);
        Expect(BaselinePolicy.Validate(report with { Findings = [renamed] }, trusted, mapped, [], false).Length == 0,
            "Allow a reviewed rename within its original ceiling");
        Reject(() => BaselinePolicy.Validate(report, trusted, mapped with { Renames = null }, [], false),
            "Require a mapping for renamed debt");
        var waiver = new ExceptionEntry("SIZE", item.Key, 502, "pending extraction", "#1247", "reviewer",
            DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1), "abc");
        Reject(() => BaselinePolicy.Validate(report with { Findings = [] }, empty, empty, [waiver], false),
            "Reject unused exceptions");
        Expect(waiver.Covers(item, "abc") && !waiver.Covers(item with { Owner = "Other" }, "abc")
            && !waiver.Covers(item, "changed") && !waiver.Covers(item with { Value = 503 }, "abc"),
            "Exceptions apply only to a reviewed target and bound");
        Expect(!(waiver with { Expires = DateOnly.MinValue }).Covers(item, "abc")
            && !(waiver with { Key = "*" }).Covers(item, "abc"), "Reject expired and broad exceptions");
    }

    static void Promotion(Finding item, Report growth, Snapshot strict, Snapshot higher)
    {
        var previous = strict with { Mode = "Report" };
        var clean = growth with { Findings = [item with { Value = 501 }] };
        Expect(BaselinePolicy.Validate(clean, previous, strict, [], false).Length == 0,
            "Promotion accepts existing debt within its ceiling");
        var result = BaselinePolicy.Enforce(growth, previous, strict, [], false, out var increases);
        Expect(BaselinePolicy.ExitCode(previous, increases) == 0 && result == 1,
            "The same growth blocks on the promotion itself");
        Reject(() => BaselinePolicy.Enforce(clean, previous, previous, [], false, out _),
            "The promotion build cannot keep both snapshots in Report");
        Reject(() => BaselinePolicy.Validate(clean, strict, previous, [], false), "Reject Enforce to Report");
        Reject(() => BaselinePolicy.Validate(clean, strict, strict with { Mode = "Bootstrap" }, [], false),
            "Reject Bootstrap re-entry");
        Reject(() => BaselinePolicy.Validate(growth, previous, higher, [], false),
            "Promotion cannot widen a limit");
        Reject(() => BaselinePolicy.Validate(clean, higher, higher, [], false),
            "A smaller type requires a smaller ceiling");
        Expect(BaselinePolicy.Validate(clean, higher, strict, [], false).Length == 0,
            "Accept the exact reduction from 502 to 501");
        Reject(() => BaselinePolicy.Validate(clean, previous, strict, [], true),
            "Promotion cannot skip to final validation");
    }

    static void Reject(Action run, string description)
    {
        try { run(); }
        catch (InvalidDataException) { Expect(true, description); return; }
        throw new InvalidOperationException(description);
    }
}
