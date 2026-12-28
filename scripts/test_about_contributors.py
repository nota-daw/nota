# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

import subprocess
import tempfile
import unittest
from pathlib import Path

from about_contributors import build_credits, contributors_from_shortlog


def shortlog(*rows):
    return "\r\n\r\n".join(
        "{} <{}> ({}):\r\n  {}".format(name, email, len(commits), "\r\n  ".join(commits))
        for name, email, *commits in rows
    )


class AboutContributorsTests(unittest.TestCase):
    def test_merge_shared_names_and_addresses_and_omit_automated_identities(self):
        log = shortlog(
            ("Zoë Test", "z@example.org", "1", "2"),
            ("Z", "z@example.org", "3"),
            ("ZOE\u0308 TEST", "work@example.org", "1"),
            ("Amy", "a@example.org", "4"),
            ("bot[bot]", "bot@example.org", "5"),
            ("mail@example.org", "m@example.org", "6"),
            ("Cursor Agent", "cursor@example.org", "7"),
            ("Claude Opus", "noreply@anthropic.com", "8"),
        )
        self.assertEqual(contributors_from_shortlog(log), [("Zoë Test", 3), ("Amy", 1)])

    def test_aliases_rank_by_distinct_commits_then_by_name(self):
        log = shortlog(
            ("CHRIS", "other@example.org", "1", "2"),
            ("Chris Laupama", "c@example.org", "1"),
            ("Хиндикайнен Егор", "alt@example.org", "3", "4", "5"),
            ("Egor Khindikaynen", "e@example.org", "3"),
            ("frozenkopf", "f@example.org", "6"),
            ("amand", "a@example.org", "7"),
        )
        self.assertEqual(contributors_from_shortlog(log), [
            ("Egor Khindikaynen", 3), ("amand", 2), ("Chris Laupama", 2),
        ])

    def test_shared_address_can_join_two_earlier_rows(self):
        log = shortlog(
            ("Sam", "work@example.org", "1", "2", "3"),
            ("sampler", "personal@example.org", "2", "4"),
            ("Sam", "personal@example.org", "3"),
        )
        self.assertEqual(contributors_from_shortlog(log), [("Sam", 4)])

    def test_authors_resolves_public_names_and_logins_for_people_with_commits(self):
        authors = "# Example (@ignored)\n  Public Name (@their-login)\n  Absent (@missing)\n  frozenkopf (@frozenkopf)"
        log = shortlog(
            ("Their-Login", "someone@example.org", "a", "b"),
            ("Old Name", "123+their-login@users.noreply.github.com", "b", "c"),
            ("Other", "their-login@users.noreply.github.com", "d"),
            ("Public Name", "another@example.org", "c"),
            ("frozenkopf", "123+frozenkopf@users.noreply.github.com", "e"),
            ("Newcomer", "chris@users.noreply.github.com", "f"),
        )
        self.assertEqual(contributors_from_shortlog(log, authors), [
            ("Public Name", 4), ("amand", 1), ("Newcomer", 1),
        ])

    def test_build_follows_head_and_clears_stale_credits_without_full_history(self):
        with tempfile.TemporaryDirectory(prefix="nota credits ") as folder:
            temporary = Path(folder)
            output = temporary / "credits.txt"
            root = temporary / "project"
            root.mkdir()

            def git(*args):
                subprocess.run(["git", *args], cwd=root, check=True,
                               stdout=subprocess.PIPE, stderr=subprocess.PIPE)

            def commit(author, message):
                git("-c", "user.name=" + author, "-c", "user.email=" + author + "@example.org",
                    "commit", "--no-gpg-sign", "--allow-empty", "-m", message)

            def generate(source=root):
                build_credits(source, output)
                return output.read_bytes()

            git("init")
            commit("Zed", "First\n\nCo-authored-by: Ann <ann@example.org>")
            self.assertEqual(generate(), b"Ann\nZed")
            commit("Kim", "Second\n\nCo-authored-by: Zed <zed@example.org>")
            self.assertEqual(generate(), b"Zed\nAnn\nKim")
            modified = output.stat().st_mtime_ns
            self.assertEqual(generate(), b"Zed\nAnn\nKim")
            self.assertEqual(output.stat().st_mtime_ns, modified)
            (root / "AUTHORS").write_text("  Zed Smith (@zed)\n", encoding="utf-8")
            self.assertEqual(generate(), b"Zed Smith\nAnn\nKim")

            shallow = temporary / "shallow"
            git("clone", "--depth=1", root.as_uri(), str(shallow))
            self.assertEqual(generate(shallow), b"")
            self.assertEqual(generate(), b"Zed Smith\nAnn\nKim")
            self.assertEqual(generate(temporary), b"")
