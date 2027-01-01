# Feature Specification: An RPM with each Linux release

**Feature Branch**: `feat/linux-rpm`

**Created**: 2026-12-30

**Status**: Implemented

**Input**: Issue [#1593](https://github.com/nota-daw/nota/issues/1593): "Linux: publish an RPM with each release"

## Nota Context

**Feature area**:

- [x] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`

**Nota docs to keep in mind**: [`CONTRIBUTING.md`](../../CONTRIBUTING.md),
[`BUILD.md`](../../BUILD.md), [`FEATURES.md`](../../FEATURES.md).

## User Scenarios & Testing

### User Story 1 - Install Nota with the package manager (Priority: P1)

A musician on Fedora, RHEL or openSUSE downloads the RPM from the release page and installs it
with `dnf` or `zypper`. Nota appears in the application menu with its icon and starts.

**Why this priority**: It is the whole feature.

**Independent Test**: Install the RPM on a clean system, then start `nota-daw`.

**Acceptance Scenarios**:

1. **Given** a clean Fedora system, **When** the RPM is installed, **Then** the package manager
   installs every library Nota needs, and Nota starts.
2. **Given** an installed RPM, **When** the package is removed, **Then** none of its files are left.
3. **Given** an installed RPM, **When** a newer Nota is released, **Then** Nota links to the release
   page and does not try to replace files the package manager owns.

### User Story 2 - The release carries the RPM (Priority: P1)

The maintainer pushes a release tag. The draft release has an x86_64 and an aarch64 RPM beside the
AppImages, with nothing extra to do.

**Independent Test**: Run the Release workflow by hand for Linux and look at its artifacts.

**Acceptance Scenarios**:

1. **Given** a release tag, **When** the workflow finishes, **Then** the draft has both RPMs.
2. **Given** a draft without an RPM, **When** `scripts/release-verify.sh` runs, **Then** it fails.

### Edge Cases

- KDE's Nota editor is also called `nota`: both must be installable together.
- Library packages have different names on Fedora and openSUSE.
- .NET's tracing library asks for a version of `liblttng-ust` that new distributions no longer ship.
- The RPM is built without the AppImage step having run: the script says so and stops.

## Requirements

### Functional Requirements

- **FR-001**: Every release MUST have an RPM for x86_64 and one for aarch64.
- **FR-002**: The RPM MUST carry the same binaries as the AppImage of that release.
- **FR-003**: The RPM MUST declare the system libraries Nota needs, including those loaded at run time,
  so that they resolve on both Fedora and openSUSE.
- **FR-004**: The RPM MUST install a menu entry, an icon, a command and the licence texts.
- **FR-005**: The package, its command and its files MUST NOT clash with KDE's Nota.
- **FR-006**: The other release files MUST NOT change.
- **FR-007**: The release check and the documentation MUST list the RPMs.

## Success Criteria

- **SC-001**: One command installs Nota on a clean Fedora system, and it starts.
- **SC-002**: A release needs no manual step to get its RPMs.

## Assumptions

- The RPM is not signed. Signing needs a key that only the maintainers can hold.
- There is no `dnf` repository: a new version is downloaded from the release page.

## Nota Compliance Checklist

- [x] Every new source file carries the AGPL-3.0-only SPDX header
- [x] No new dependency: `rpmbuild` is a build tool and nothing of it ships
- [x] No audio-thread, C ABI or native code change
- [x] No engine behaviour change, so no smoke-test change
- [x] `CHANGELOG.md`, `FEATURES.md`, `README.md` and `BUILD.md` updated
- [x] No UI change
