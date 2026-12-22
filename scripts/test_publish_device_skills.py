# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

import contextlib
import importlib.util
import io
import json
import pathlib
import tempfile
import unittest

HERE = pathlib.Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("publish_device_skills", HERE / "publish-device-skills.py")
p = importlib.util.module_from_spec(spec)
spec.loader.exec_module(p)


class PublishTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        root = pathlib.Path(tmp.name)
        self.devices, self.registry = root / "Devices", root / "registry"
        (self.devices / "Profiles").mkdir(parents=True)
        (self.registry / "tools").mkdir(parents=True)
        (self.registry / "tools/check.py").write_text("")
        self.addCleanup(setattr, p, "DEVICES", p.DEVICES)
        p.DEVICES = self.devices
        self.skill("nota-a", "1.0.0")

    def skill(self, sid, version, body="text", raw=("Rate",)):
        folder = self.devices / "Skills" / sid
        folder.mkdir(parents=True, exist_ok=True)
        (folder / "SKILL.md").write_bytes(f"---\nname: {sid}\nversion: {version}\n---\n{body}\n".encode())
        (self.devices / "Profiles" / f"{sid}.json").write_text(json.dumps({"id": sid, "raw": raw}))

    def run_it(self, nota="1.0.0", *extra):
        out = io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(out):
            code = p.main(["--registry", str(self.registry), "--nota-version", nota, *extra])
        return code, out.getvalue()

    def read(self, sid, name):
        return (self.registry / "devices" / sid / name).read_text(encoding="utf-8")

    def test_new_skill_then_nothing_new(self):
        self.assertEqual(0, self.run_it("1.0.0")[0])
        self.assertEqual("1.0.0", json.loads(self.read("nota-a", "profile.json"))["nota"])
        # Another release alone must not touch a published skill.
        code, out = self.run_it("2.0.0")
        self.assertEqual((0, True), (code, "nothing new" in out))
        self.assertEqual("1.0.0", json.loads(self.read("nota-a", "profile.json"))["nota"])

    def test_line_endings_are_not_a_change(self):
        self.run_it()
        md = self.devices / "Skills/nota-a/SKILL.md"
        md.write_bytes(md.read_bytes().replace(b"\n", b"\r\n"))
        self.assertIn("nothing new", self.run_it()[1])

    def test_a_change_needs_a_new_version(self):
        self.run_it()
        for change in ({"body": "other"}, {"raw": ("Rate", "Mix")}):
            self.skill("nota-a", "1.0.0", **change)
            self.skill("nota-b", "1.0.0")
            code, out = self.run_it("2.0.0")
            self.assertEqual((1, True), (code, "nota-a: changed since 1.0.0" in out))
            self.assertFalse((self.registry / "devices/nota-b").exists(), "nothing is written on an error")
        self.skill("nota-a", "1.1.0", body="other")
        self.assertIn("nota-a: 1.0.0 -> 1.1.0", self.run_it("2.0.0")[1])
        self.assertIn("other", self.read("nota-a", "SKILL.md"))
        self.assertEqual("2.0.0", json.loads(self.read("nota-a", "profile.json"))["nota"])

    def test_rerunning_an_old_release_changes_nothing(self):
        self.skill("nota-a", "1.10.0", body="newer")
        self.skill("nota-b", "1.0.0")
        self.run_it("2.0.0")
        self.skill("nota-a", "1.9.0", body="older")
        for f in (self.devices / "Skills/nota-b/SKILL.md", self.devices / "Profiles/nota-b.json"):
            f.unlink()
        (self.devices / "Skills/nota-b").rmdir()
        code, out = self.run_it("1.0.0")
        self.assertEqual(1, code)
        self.assertIn("nota-a: the registry has 1.10.0, newer than 1.9.0", out)
        self.assertIn("nota-b: published from Nota 2.0.0, newer than 1.0.0", out)
        self.assertIn("newer", self.read("nota-a", "SKILL.md"))
        self.assertTrue((self.registry / "devices/nota-b").exists())

    def test_version_order(self):
        versions = ["1.0.0-alpha", "1.0.0-alpha.2", "1.0.0-alpha.10", "1.0.0-rc.1", "1.0.0", "1.9.0", "1.10.0"]
        self.assertEqual(versions, sorted(reversed(versions), key=p.order))
        self.assertIsNone(p.order("3cabbed9"))

    def test_a_removed_device_is_removed(self):
        self.skill("nota-b", "1.0.0")
        self.run_it()
        for f in (self.devices / "Skills/nota-b/SKILL.md", self.devices / "Profiles/nota-b.json"):
            f.unlink()
        (self.devices / "Skills/nota-b").rmdir()
        self.assertIn("nota-b: removed", self.run_it()[1])
        self.assertFalse((self.registry / "devices/nota-b").exists())

    def test_check_writes_nothing(self):
        self.assertIn("nota-a: new", self.run_it("1.0.0", "--check")[1])
        self.assertFalse((self.registry / "devices").exists())


if __name__ == "__main__":
    unittest.main()
