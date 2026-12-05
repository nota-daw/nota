# Verification of the Aurora parity smoke check

- Date 2026-12-02
- Result partial for the broader suite
- [Fix](fix.md)

The short fixture reported zero worker CPU time in six of eight Windows diagnostic runs while the finite and PCM equality checks passed. This diagnostic used the existing local engine binaries while `develop` was rebuilding.

With the rebuilt `develop` engine, `--poly-voice-parity` passed eight consecutive runs. Aurora had byte-identical, finite PCM with a 0.803 peak and 156.25 to 250 ms of worker CPU time. Twin and Consort also passed all eight runs. The Windows native and managed smoke-test builds passed.

Aurora also passed the broader `--perf` run with 359.375 ms of worker CPU time. That run still failed the hosted VST3 headroom check and the overloaded render-pool deadline check. Both checks also failed during the preceding PR #1125 Windows run.
