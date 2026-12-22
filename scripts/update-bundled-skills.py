#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
"""Copies the registry's genre and workflow skills into Nota, so they work offline from the start.

    python3 scripts/update-bundled-skills.py --registry <nota-skill-registry checkout> [--check]

The registry (nota-daw/nota-skill-registry) is their source: edit them there, then run this. The
opposite direction, Nota's device skills to the registry, is scripts/publish-device-skills.py.
--check changes nothing and exits 1 when the copies are out of date. The release skill runs it.
"""
import argparse
import pathlib
import sys

BUNDLED = pathlib.Path(__file__).resolve().parent.parent / "src/managed/Nota.Mcp/Skills/Bundled"
KINDS = ("genres", "workflow")
TYPES = (".md", ".json", ".txt")


def files(root):
    return {p.relative_to(root).as_posix(): p.read_bytes().replace(b"\r\n", b"\n")
            for kind in KINDS for p in sorted((root / kind).rglob("*")) if p.is_file() and p.suffix in TYPES}


def main():
    a = argparse.ArgumentParser(description="Copy the registry's genre and workflow skills into Nota.")
    a.add_argument("--registry", type=pathlib.Path, required=True)
    a.add_argument("--check", action="store_true")
    a = a.parse_args()
    if not all((a.registry / k).is_dir() for k in KINDS):
        print(f"{a.registry} is not a nota-skill-registry checkout", file=sys.stderr)
        return 2
    new, old = files(a.registry), files(BUNDLED)
    changed = sorted(k for k in new.keys() | old.keys() if new.get(k) != old.get(k))
    for k in changed:
        print(f"- {k}: " + ("new" if k not in old else "removed" if k not in new else "changed"))
        if a.check:
            continue
        path = BUNDLED / k
        if k in new:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(new[k])
        else:
            path.unlink()
            if not any(path.parent.iterdir()):
                path.parent.rmdir()
    print(f"Bundled skills: {len(changed)} of {len(new)} files differ." if changed else f"Bundled skills: {len(new)} files, up to date.")
    return 1 if a.check and changed else 0


if __name__ == "__main__":
    sys.exit(main())
