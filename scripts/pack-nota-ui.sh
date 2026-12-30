#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
#
# Makes the Nota.UI package in dist/nota-ui/, checks what is in it, and tries it in an empty app
# that follows the package's README (specs/157 FR-021, FR-022). Publishes nothing.
#
#   scripts/pack-nota-ui.sh
set -euo pipefail
cd "$(dirname "$0")/.."

version="$(tr -d '[:space:]' < VERSION)"
out=dist/nota-ui
try="$out/empty-app"
package="$out/Nota.UI.$version.nupkg"
python="$(command -v python3 || command -v python)"
mkdir -p "$try"
rm -f "$package"

echo "==> Packing Nota.UI $version"
dotnet pack src/managed/Nota.UI/Nota.UI.csproj -c Release -p:PackNotaUI=true -o "$out" --nologo -v quiet

echo "==> Checking the package and copying the README's XAML"
"$python" - "$package" "$version" "$try" <<'PY'
import re, sys, zipfile
package, version, folder = sys.argv[1:]
with zipfile.ZipFile(package) as z:
    names = set(z.namelist())
    spec = z.read("Nota.UI.nuspec").decode("utf-8-sig")
    readme = z.read("README.md").decode("utf-8")
wanted = {f"lib/net10.0/{n}.{e}" for n in ("Nota.UI", "Nota.UI.Core") for e in ("dll", "xml")}
wanted |= {"README.md", "CHANGELOG.md", "licenses/AGPL-3.0-only.txt", "licenses/OFL-1.1-Geist.txt"}
problems = [f"missing: {n}" for n in sorted(wanted - names)]
problems += [f"not expected: {n}" for n in sorted(names) if n.startswith("lib/") and n not in wanted]
if f"<version>{version}</version>" not in spec: problems.append("the version is not Nota's")
needs = sorted(re.findall(r'<dependency id="([^"]+)"', spec))
if needs != ["Avalonia", "Avalonia.Themes.Fluent"]: problems.append(f"depends on {needs}")
for name, kind in (("App", "Application"), ("MainWindow", "Window")):
    blocks = [b for b in re.findall(r"```xml\n(.*?)```", readme, re.S) if f'x:Class="MyApp.{name}"' in b]
    if len(blocks) != 1: problems.append(f"the README has {len(blocks)} examples of {name}"); continue
    with open(f"{folder}/{name}.axaml", "w", encoding="utf-8") as f: f.write(blocks[0])
if problems: sys.exit("The package is wrong:\n  " + "\n  ".join(problems))
print(f"  {len(names)} files, needs {', '.join(needs)}")
PY

echo "==> Trying it in an empty app"
cp showcase/Nota.UI.EmptyApp/EmptyApp.csproj showcase/Nota.UI.EmptyApp/Program.cs "$try/"
# Stand alone: none of the repository's build settings.
echo '<Project />' > "$try/Directory.Build.props"
echo '<Project />' > "$try/Directory.Build.targets"
cat > "$try/nuget.config" <<XML
<configuration>
  <packageSources>
    <clear />
    <add key="made-here" value=".." />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="made-here"><package pattern="Nota.UI" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
XML
# The package goes to a folder of its own, not to the shared cache: a second run with the same
# version must not get the first run's files. Everything else comes from the shared cache.
cache="$(dotnet nuget locals global-packages --list | sed 's/^global-packages: *//')"
if [ -d "$cache/nota.ui/$version" ]; then cache=""; fi   # another copy of this version would win
rm -rf "$try/packages/nota.ui" "$try/obj" "$try/bin"
here="$(cd "$try" && (pwd -W 2>/dev/null || pwd))"   # -W: a path .NET understands under Git Bash
dotnet run --project "$try/EmptyApp.csproj" -c Release -p:NotaUIVersion="$version" \
  -p:RestorePackagesPath="$here/packages" -p:RestoreFallbackFolders="$cache" -- "$out/empty-app.png"
echo "==> $package"
