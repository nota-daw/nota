// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Application;

/// <summary>One theme in the community registry's index: its id, name and kind as listed, and
/// the theme file itself as JSON text. The app validates the file before it shows or installs it.</summary>
public sealed record RegistryTheme(string Id, string Name, string Kind, string Json);

/// <summary>The community theme registry (github.com/nota-daw/nota-themes-registry): one
/// index.json on GitHub Pages, cached for a day and used offline.</summary>
public interface IThemeRegistry
{
    Task<IReadOnlyList<RegistryTheme>> FetchAsync(bool refresh = false, CancellationToken ct = default);
}
