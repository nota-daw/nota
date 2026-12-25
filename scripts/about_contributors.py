# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

# Name in Git → preferred display name in About Nota.
ALIASES = {
    "Хиндикайнен Егор": "Egor Khindikaynen",
    "Chris": "Chris Laupama",
    "frozenkopf": "amand",
}

import re
import subprocess
import sys
import unicodedata
from pathlib import Path


_AUTOMATED_NAMES = re.compile(
    r"@|\[bot\]$|^(cursor agent|openhands|copilot|dependabot|github-actions)$",
    re.IGNORECASE,
)
_AUTOMATED_EMAILS = re.compile(r"\[bot\]@|^noreply@anthropic\.com$")
_GITHUB_EMAIL = re.compile(r"(?:[0-9]+\+)?([\w-]+)@users\.noreply\.github\.com", re.ASCII)


def display_names(authors):
    names = {}
    logins = {}
    for line in authors.splitlines():
        match = re.fullmatch(r"([^#@<>]+?)\s+\(@([\w-]+)\)", line.strip())
        if match:
            name, login = match.groups()
            name = unicodedata.normalize("NFC", name)
            names[name.casefold()] = name
            names[login.casefold()] = name
            logins[login.casefold()] = name
    for alias, preferred in ALIASES.items():
        names[alias.casefold()] = preferred
        names[preferred.casefold()] = preferred
    return names, logins


class Contributor:
    def __init__(self, name):
        self.name = name
        self.preferred_name = None
        self.commits = set()
        self.keys = set()


def alphabetical_key(name):
    letters = unicodedata.normalize("NFD", name.casefold())
    return "".join(char for char in letters if not unicodedata.combining(char))


def contributors_from_shortlog(log, authors=""):
    names, logins = display_names(authors)
    identities = {}
    for group in re.split(r"\r?\n\r?\n", log.strip()):
        header, *commits = group.splitlines() or [""]
        match = re.fullmatch(r"([^<>]+) <([^<>]+)> \([0-9]+\):", header)
        if not match:
            continue
        name, email = match.groups()
        name = unicodedata.normalize("NFC", name.strip())
        email = email.lower()
        if not name or _AUTOMATED_NAMES.search(name) or _AUTOMATED_EMAILS.search(email):
            continue

        # An address only supplies a login when that login appears in AUTHORS.
        github_email = _GITHUB_EMAIL.fullmatch(email)
        public_name = logins.get(github_email[1], name) if github_email else name
        preferred = names.get(public_name.casefold())
        key = (preferred or name).casefold()
        by_email = identities.get(email)
        person = identities.get(key) or by_email or Contributor(name)
        if by_email is not None and by_email is not person:
            person.commits.update(by_email.commits)
            person.keys.update(by_email.keys)
            person.preferred_name = person.preferred_name or by_email.preferred_name
        person.preferred_name = person.preferred_name or preferred
        person.keys.update((key, email))
        for identity in person.keys:
            identities[identity] = person
        # Authors and co-authors can both be credited on the same commit.
        person.commits.update(commit.strip() for commit in commits if commit.strip())

    people = [(person.preferred_name or person.name, len(person.commits))
              for person in dict.fromkeys(identities.values())]
    return sorted(people, key=lambda person: (-person[1], alphabetical_key(person[0])))


def git(root, *args):
    return subprocess.check_output(
        ["git", "-c", "i18n.logOutputEncoding=UTF-8", *args],
        cwd=root, stdin=subprocess.DEVNULL, stderr=subprocess.PIPE,
        encoding="utf-8", errors="replace",
    )


def build_credits(root, output):
    names = []
    # A source archive may itself be unpacked inside another Git repository.
    if (root / ".git").exists():
        try:
            if git(root, "rev-parse", "--is-shallow-repository").strip() == "false":
                log = git(root, "shortlog", "-ne", "--format=%H", "-w0,2,2",
                          "--group=author", "--group=trailer:co-authored-by", "HEAD")
                authors = root / "AUTHORS"
                directory = authors.read_text(encoding="utf-8") if authors.is_file() else ""
                names = [name for name, _ in contributors_from_shortlog(log, directory)]
        except (OSError, subprocess.CalledProcessError):
            print("Git history or AUTHORS unavailable. Omitting About credits.", file=sys.stderr)

    content = "\n".join(names).encode("utf-8")
    if not output.is_file() or output.read_bytes() != content:
        output.write_bytes(content)


if __name__ == "__main__":
    build_credits(Path(__file__).resolve().parent.parent, Path(sys.argv[1]))
