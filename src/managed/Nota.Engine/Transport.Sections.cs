// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;
using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class Transport
{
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

    public bool MoveSection(int index, int toBoundary) =>
        NativeMethods.SectionMove(_engine.Handle, index, toBoundary) == EngineResult.Ok;

    public bool DuplicateSectionWithContent(int index) =>
        NativeMethods.SectionDuplicateWithContent(_engine.Handle, index) == EngineResult.Ok;

    public bool DeleteSectionWithContent(int index) =>
        NativeMethods.SectionDeleteWithContent(_engine.Handle, index) == EngineResult.Ok;

    public bool SectionOverlaps(int index) =>
        NativeMethods.SectionOverlaps(_engine.Handle, index) != 0;
}

/// <summary>A named span of arrangement time stored in the engine.</summary>
public readonly record struct ArrangementSection(double StartBeat, double LengthBeats, string Name);
