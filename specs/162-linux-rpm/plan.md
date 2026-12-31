# Implementation Plan: An RPM with each Linux release

**Branch**: `feat/linux-rpm` | **Date**: 2026-12-30 | **Spec**: [spec.md](spec.md)

## Summary

`scripts/package-linux.sh` already assembles everything the package needs in `dist/Nota.AppDir`. A
second script, `scripts/package-rpm.sh`, packs that folder with `rpmbuild` and `scripts/nota.spec`,
as `package-win.ps1` does with `nota.iss`. The Linux release job runs it after the glibc check.

## Technical Context

**Language/Version**: Bash and an RPM spec file.

**Primary Dependencies**: `rpmbuild`, a build tool from the release container's own distribution.

**Audio-Thread Impact**: None: packaging only.

**Testing**: Build in the release container; install, start and remove on Fedora and openSUSE.

**Target Platform**: Fedora, RHEL 8+ and openSUSE, x86_64 and aarch64.

## Decisions

- **Name `nota-daw`** for the package and its command, because KDE's editor is `nota`. The icon is
  already `notadaw` for the same reason (#1436).
- **Files in `/usr/lib64/nota-daw`**, with `/usr/bin/nota-daw` as a link to the app inside.
- **Requirements by soname.** `rpmbuild` finds the linked libraries. The ones loaded at run time
  (Avalonia's X11, Wayland and GL, .NET's ICU and OpenSSL) are listed in the spec file.
- **Bundled libraries stay private**: they are neither provided to nor requested from the system.
- **A separate script**, so the AppImage script and the documented container commands stay as they are.

**Alternatives considered**: nfpm, which would be a new tool to download and pin and does not find
linked libraries by itself; building from source in the spec file, which would ship different
binaries from the AppImage.

## Constitution Check

| Principle | Status | Note |
|---|---|---|
| 0. Issue First | Pass | #1593 |
| I–II. Audio safety, boundaries | Pass | No engine or app code touched |
| III. Licensing Hygiene | Pass | SPDX headers; licence texts ship in the package |
| V. One Logical Change | Pass | Packaging, its release job and its docs |
| VI. Documentation in Sync | Pass | README, BUILD, FEATURES, CHANGELOG, release skill |

## Project Structure

```text
scripts/
├── nota.spec              # new
├── package-rpm.sh         # new
└── release-verify.sh      # expects the two RPMs
.github/workflows/release.yml
```
