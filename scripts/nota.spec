# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
#
# RPM spec for the Nota Linux package. Driven by scripts/package-rpm.sh, which passes
# nota_version, nota_root (the repository) and nota_appdir (the AppDir that
# scripts/package-linux.sh assembled). It packs those files and compiles nothing.
#
# The package and its command are "nota-daw": KDE's Nota editor already owns "nota".

%global appdir %{_libdir}/nota-daw

# The payload is a finished .NET publish: stripping or rewriting its files breaks it.
%global debug_package %{nil}
%global __os_install_post %{nil}
%global _build_id_links none

# The bundled libraries are private to Nota, so other packages must not resolve to them,
# and Nota must not ask the system for them. liblttng-ust is only used by .NET's optional
# tracing, and distributions ship different versions of it.
%global __provides_exclude_from ^%{appdir}/.*$
%global __requires_exclude ^lib(nota_|mscor|coreclr|clr|host|System\\.|SkiaSharp|HarfBuzzSharp|lttng-ust\\.so).*$

Name:           nota-daw
Version:        %{nota_version}
Release:        1
Summary:        Digital audio workstation
License:        AGPL-3.0-only
URL:            https://github.com/nota-daw/nota
Vendor:         Nota DAW Team

# rpmbuild finds the linked libraries by itself. These are loaded at run time, so they are
# named here, by soname where there is one so that Fedora, RHEL and openSUSE all resolve them.
Requires:       hicolor-icon-theme
Requires:       libicu
Requires:       (libssl.so.3()(64bit) or libssl.so.1.1()(64bit))
Requires:       libEGL.so.1()(64bit)
Requires:       libGL.so.1()(64bit)
Requires:       libICE.so.6()(64bit)
Requires:       libSM.so.6()(64bit)
Requires:       libX11.so.6()(64bit)
Requires:       libXcursor.so.1()(64bit)
Requires:       libXext.so.6()(64bit)
Requires:       libXi.so.6()(64bit)
Requires:       libXrandr.so.2()(64bit)
Requires:       libwayland-client.so.0()(64bit)
Requires:       libxkbcommon.so.0()(64bit)
Recommends:     libpulse.so.0()(64bit)
Recommends:     xdg-desktop-portal
Recommends:     xdg-utils

%description
Nota is a free, open-source digital audio workstation. Record a band, build beats,
perform live and mix your tracks, with built-in instruments and effects and hosting for
VST3, VST2, CLAP and LV2 plug-ins.

%prep

%build

%install
install -d "%{buildroot}%{appdir}" "%{buildroot}%{_bindir}" "%{buildroot}%{_datadir}/applications"
cp -R "%{nota_appdir}/usr/bin/." "%{buildroot}%{appdir}/"
# rpmbuild only reads the requirements of libraries that are executable.
find "%{buildroot}%{appdir}" -name '*.so' -exec chmod 755 {} +
ln -s %{appdir}/Nota.App "%{buildroot}%{_bindir}/nota-daw"

desktop="%{buildroot}%{_datadir}/applications/io.github.nota_daw.Nota.desktop"
sed 's/^Exec=Nota\.App$/Exec=nota-daw/' \
  "%{nota_appdir}/usr/share/applications/io.github.nota_daw.Nota.desktop" > "$desktop"
grep -qx 'Exec=nota-daw' "$desktop"

for size in 16 24 32 48 64 128 256 512; do
  install -Dpm 644 "%{nota_root}/assets/icons/linux/nota-$size.png" \
    "%{buildroot}%{_datadir}/icons/hicolor/${size}x${size}/apps/notadaw.png"
done

install -d "%{buildroot}%{_datadir}/licenses/nota-daw"
cp -R "%{nota_root}/LICENSE" "%{nota_root}/LICENSES" "%{buildroot}%{_datadir}/licenses/nota-daw/"
chmod -R u=rwX,go=rX "%{buildroot}"

%files
%license %{_datadir}/licenses/nota-daw
%{_bindir}/nota-daw
%{appdir}
%{_datadir}/applications/io.github.nota_daw.Nota.desktop
%{_datadir}/icons/hicolor/*/apps/notadaw.png
