// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Application;

public static class TemplateNames
{
    public static string Normalize(string name)
    {
        var value = name.Trim();
        if (value is "" or "." or ".." || value.IndexOfAny(['/', '\\']) >= 0 || value.Any(char.IsControl))
            throw new ArgumentException(nameof(name));
        return value;
    }

    public static bool Same(string first, string second) =>
        string.Equals(first.Trim(), second.Trim(), StringComparison.OrdinalIgnoreCase);
}
