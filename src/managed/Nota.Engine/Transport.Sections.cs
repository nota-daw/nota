// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;
using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class Transport
{
    /// <summary>Read the project's sections in start order.</summary>
    public IReadOnlyList<ArrangementSection> GetSections()
    {
        EngineHandle handle = _engine.Handle;
        int count = NativeMethods.SectionCount(handle);
        var sections = new ArrangementSection[Math.Max(0, count)];
        for (int i = 0; i < sections.Length; i++)
        {
            sections[i] = new ArrangementSection(
                NativeMethods.SectionStart(handle, i),
                NativeMethods.SectionLength(handle, i),
                NativeText.PtrToUtf8(NativeMethods.SectionName(handle, i)) ?? "");
        }
        return sections;
    }

    /// <summary>Replace the sections, sorting by start and dropping empty spans. An edit adds one
    /// undo step when <paramref name="checkpoint"/> is true and the stored sections change.</summary>
    public void SetSections(IReadOnlyList<ArrangementSection> sections, bool checkpoint = true)
    {
        ArgumentNullException.ThrowIfNull(sections);
        EngineHandle handle = _engine.Handle;
        var rows = new NativeMethods.NotaSection[sections.Count];
        try
        {
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = new NativeMethods.NotaSection(
                    sections[i].StartBeat,
                    sections[i].LengthBeats,
                    Marshal.StringToCoTaskMemUTF8(sections[i].Name ?? ""));
            }
            EngineException.Check(NativeMethods.SetSections(handle, rows, rows.Length, checkpoint ? 1 : 0), nameof(SetSections));
        }
        finally
        {
            foreach (var row in rows)
            {
                if (row.Name != IntPtr.Zero)
                    Marshal.FreeCoTaskMem(row.Name);
            }
        }
    }

    /// <summary>Move a section and its contents before the section at the destination boundary.
    /// Use the section count to move it to the end. The intervening sections shift by its length.
    /// A successful move adds one undo step. Returns false for an invalid index, an overlap
    /// at the source or destination, or an unchanged position.</summary>
    public bool MoveSection(int index, int toBoundary) =>
        NativeMethods.SectionMove(_engine.Handle, index, toBoundary) == EngineResult.Ok;

    /// <summary>Insert a copy of the section and its contents immediately after it, shifting
    /// later material. A successful edit adds one undo step.</summary>
    public bool DuplicateSectionWithContent(int index) =>
        NativeMethods.SectionDuplicateWithContent(_engine.Handle, index) == EngineResult.Ok;

    /// <summary>Delete the section and its contents, shifting later material earlier.
    /// A successful edit adds one undo step.</summary>
    public bool DeleteSectionWithContent(int index) =>
        NativeMethods.SectionDeleteWithContent(_engine.Handle, index) == EngineResult.Ok;

    /// <summary>Whether this section overlaps another, which disables edits that move its contents.</summary>
    public bool SectionOverlaps(int index) =>
        NativeMethods.SectionOverlaps(_engine.Handle, index) != 0;
}

/// <summary>A named span of arrangement time stored in the engine.</summary>
public readonly record struct ArrangementSection(double StartBeat, double LengthBeats, string Name);
