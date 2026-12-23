# Data Model — Modular View engine interface

- **Modulator endpoint** carries the numeric IDs and stable identities of the track
  and modulator. The empty source has both IDs -1 and both identities 0.
  A legacy missing source keeps its track and numeric modulator ID and carries
  modulator identity 0.
- **Input edit** supplies the target, typed port, observed source and requested source.
  Scope accepts A. Math accepts A and B. Requested sources are live or empty.
- **Input edit result** is Changed, Unchanged, Invalid, or Stale. Changed publishes a
  single snapshot. Stale includes an endpoint or current input that no longer matches.
- **Parameter CV route** retains source/target paths and stable cable identity, mode,
  depth and base. Existing bundles serialize these through the persistence owner.
- **Parameter CV edit** supplies the addressed endpoints and their observed track
  and object identities. An edit of an existing cable also includes the previously
  read route. The engine can return Duplicate when a reconnection would collide
  with another existing cable.
- **CV topology snapshot** carries resolved endpoint addresses and stable cable
  IDs plus the native modulator input slots and their observed sources. It
  includes Master and nested paths. Parameter port reads classify the directions
  supported at the same observed device identity.
- **Saved modulator state** contains a source's kind, settings and local input IDs.
  The persistence owner remaps input IDs after recreating sources and uses
  document positions for cross-track targets. Runtime signal state and transient
  cable and endpoint identities are excluded.
- **Scope trace** contains time-aligned samples and trigger state. A held recording
  can be redisplayed for a changed window or trigger without reading current signal.
  The desktop shares a held recording by track and modulator identity so another
  Scope that reuses a numeric ID starts with its own live trace.
