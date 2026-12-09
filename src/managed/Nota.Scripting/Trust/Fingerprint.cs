// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// What trust is keyed by (specs/127 research R11, FR-014): SHA-256 of the item's content, so the
// same text is trusted wherever it comes from and any outside change is noticed. Line ends are
// normalised (a checkout that rewrites CRLF is not a change). The declaration is read from the
// source, so the source alone decides.

using System.Security.Cryptography;
using System.Text;

namespace Nota.Scripting.Trust;

public static class Fingerprint
{
    public static string Of(string source)
    {
        string text = source.Replace("\r\n", "\n").Replace('\r', '\n');
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
