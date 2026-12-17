// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

static partial class Cases
{
    static void FinalMode()
    {
        var row = new Review("A.cs", "Panel", "005-detail", "seed", "unreviewed", "-", "-", "-", "-");
        var done = row with { Status = "verified", Owner = "Panel", Case = "T1", Evidence = "checks.md", Disposition = "retained" };
        bool Valid(bool final, params Review[] rows) =>
            !InventoryCheck.Errors(rows, ["A.cs"], ["A.cs"], final).Any();
        Expect(Valid(false, row) && !Valid(true, row), "Pending review blocks only final mode");
        Expect(Valid(true, done) && Valid(false, done), "Complete review passes both modes");
        Expect(!Valid(false) && !Valid(true, done with { Owner = "-" }) &&
            !Valid(false, done with { Evidence = "-" }) && !Valid(true, done, row with { Scope = "Panel.Edit" }),
            "Reject uncovered, unowned, unverified and mixed pending decisions");
        var edit = done with { Scope = "Panel.Edit" };
        Expect(InventoryCheck.Errors([done], ["A.cs"], ["A.cs"], false, [done, edit]).Any(),
            "Reject a dropped decision even when the file is still registered");
        Expect(Valid(true, done, edit with { Disposition = "moved:A.cs#Panel" }),
            "Allow a moved decision while its original file remains active");
        var moved = done with { Disposition = "moved:B.cs#Panel" };
        var target = done with { Path = "B.cs", Origin = "added" };
        Expect(!InventoryCheck.Errors([moved, target], ["B.cs"], ["A.cs"], true).Any() &&
            InventoryCheck.Errors([moved, target with { Scope = "Other" }], ["B.cs"], ["A.cs"], true).Any(),
            "Resolve moved decisions by path and symbol");
        Expect(!InventoryCheck.Errors([done with { Disposition = "retired" }], [], ["A.cs"], true).Any()
            && InventoryCheck.Errors([done], [], ["A.cs"], true).Any(), "Require retirement for stale paths");
    }
}
