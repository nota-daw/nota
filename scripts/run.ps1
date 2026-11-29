# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

$ErrorActionPreference = 'Stop'
$dotnetArgs = @('run', '--project', 'src/managed/Nota.App', '-c', 'Release', '--') + $args

Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    & dotnet @dotnetArgs
    exit $LASTEXITCODE
} finally {
    Pop-Location
}
