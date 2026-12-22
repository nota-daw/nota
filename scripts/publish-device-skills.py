#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
"""Copies Nota's device skills into a checkout of nota-daw/nota-skill-registry (specs/143 R6).

    python3 scripts/publish-device-skills.py --registry <checkout> [--nota-version X.Y.Z] [--check]

Each src/managed/Nota.Mcp/Devices/Skills/<id>/ becomes devices/<id>/, with its profile
(Devices/Profiles/<id>.json) as profile.json plus the Nota version it was published from.
A skill with nothing new keeps its files, that version included: the registry never replaces a
published archive. For the same reason a skill that changed must have a new `version:`; the
script names those that don't and writes nothing.

--check only reports. The publish-skills workflow runs this when a release is published.
"""
import argparse
import json
import pathlib
import re
import shutil
import sys

DEVICES = pathlib.Path(__file__).resolve().parent.parent / "src/managed/Nota.Mcp/Devices"


def text_of(data):
    return data.replace(b"\r\n", b"\n")


def version_of(skill_md):
    header = skill_md.decode("utf-8").split("\n---", 1)[0]
    m = re.search(r"^version:\s*[\"']?([^\s\"'#]+)", header, re.M)
    if not m:
        raise ValueError("SKILL.md has no version")
    return m[1]


def source(devices):
    """{id: {relative path: bytes}}, the profile without a Nota version."""
    out = {}
    for folder in sorted(p for p in (devices / "Skills").iterdir() if p.is_dir()):
        files = {p.relative_to(folder).as_posix(): text_of(p.read_bytes()) for p in folder.rglob("*") if p.is_file()}
        files["profile.json"] = text_of((devices / "Profiles" / f"{folder.name}.json").read_bytes())
        out[folder.name] = files
    return out


def published(folder):
    files = {p.relative_to(folder).as_posix(): text_of(p.read_bytes()) for p in folder.rglob("*") if p.is_file()}
    return files


def profile(data):
    p = json.loads(data)
    p.pop("nota", None)
    return p


def same(new, old):
    return new.keys() == old.keys() and all(
        profile(new[k]) == profile(old[k]) if k == "profile.json" else new[k] == old[k] for k in new)


def plan(devices, registry):
    """(changes, problems): changes is [(id, old version or None, new version or None, files)]."""
    skills, base = source(devices), registry / "devices"
    changes, problems = [], []
    for sid, files in skills.items():
        new = version_of(files["SKILL.md"])
        old_files = published(base / sid) if (base / sid).is_dir() else None
        if old_files is None:
            changes.append((sid, None, new, files))
        elif not same(files, old_files):
            old = version_of(old_files["SKILL.md"])
            if new == old:
                problems.append(f"{sid}: changed since {old} was published; raise `version:` in its SKILL.md")
            changes.append((sid, old, new, files))
    for folder in sorted(base.iterdir()) if base.is_dir() else []:
        if folder.is_dir() and folder.name not in skills:
            changes.append((folder.name, version_of(text_of((folder / "SKILL.md").read_bytes())), None, {}))
    return changes, problems


def write(changes, registry, nota_version):
    for sid, _, new, files in changes:
        folder = registry / "devices" / sid
        if folder.exists():
            shutil.rmtree(folder)
        for rel, data in files.items() if new else ():
            if rel == "profile.json":
                p = {**json.loads(data), "nota": nota_version}
                data = (json.dumps(p, indent=2, ensure_ascii=False) + "\n").encode("utf-8")
            path = folder / rel
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)


def main(argv=None):
    a = argparse.ArgumentParser(description="Copy Nota's device skills into the skill registry.")
    a.add_argument("--registry", type=pathlib.Path, required=True)
    a.add_argument("--nota-version")
    a.add_argument("--check", action="store_true")
    a = a.parse_args(argv)
    if not (a.registry / "tools/check.py").is_file():
        print(f"{a.registry} is not a nota-skill-registry checkout", file=sys.stderr)
        return 2
    changes, problems = plan(DEVICES, a.registry)
    for sid, old, new, _ in changes:
        print(f"- {sid}: " + (f"new, {new}" if old is None else f"removed (was {old})" if new is None else f"{old} -> {new}"))
    if not changes:
        print("Device skills: nothing new.")
    for p in problems:
        print(f"error: {p}", file=sys.stderr)
    if problems:
        return 1
    if not a.check:
        write(changes, a.registry, a.nota_version or (DEVICES.parents[3] / "VERSION").read_text().strip())
    return 0


if __name__ == "__main__":
    sys.exit(main())
