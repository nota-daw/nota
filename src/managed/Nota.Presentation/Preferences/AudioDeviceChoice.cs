// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Presentation.Preferences;

/// <summary>One selector owns its device snapshot. Row zero follows the system default.</summary>
public sealed class AudioDeviceChoice(IEnumerable<string> devices, string savedUid)
{
    private readonly string[] _uids = ["", .. devices];
    private string _current = savedUid;

    public int SelectedIndex => Math.Max(0, Array.IndexOf(_uids, _current));

    public void Select(int index, Func<string, bool> available, Action<string> stage, Action apply)
    {
        if ((uint)index >= (uint)_uids.Length || _uids[index] == _current) return;
        if (index != 0 && !available(_uids[index])) return;
        stage(_uids[index]);
        _current = _uids[index];
        apply();
    }
}
