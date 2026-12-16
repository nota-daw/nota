# Tasks

- [x] T01 Verify header hit targets and route explicit Devices requests.
- [x] T02 Add a localized appearance preference and consistent tab rendering.
- [x] T03 Raise the Clip default and persist manual sizes.
- [x] T04 Verify with headless input and screenshots. Update user documentation and run scripts/build.sh.

The header, tab preference, persisted resize and reset checks passed. Two macOS runs exceeded the render pool burst budget (9 and 8 late blocks per 50 ms, limit 4). See the PR for subsequent build results.
