<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Research: advanced envelope editing

## R1 The selection travels with the points

**Decision**: the editor holds `EnvelopeItem(Point, Selected)` in time order. Reading the clip
again carries the selection over to equal points; a point that is gone leaves it.

**Rationale**: points have no identity in the engine, and an undo or MCP edit replaces the list.
Flags survive sorting, insertion and removal with no index bookkeeping.

**Rejected**: a set of indices (every edit has to remap it); ids in the engine (format and ABI change).

## R2 A move is computed from the press, not from the last step

**Decision**: each pointer move applies the whole travel to the points as they were at the press.
Time and value are limited separately, each for the whole group. Equal times keep their old order.

**Rationale**: no rounding builds up, and a group that hit a limit returns with its shape (SC-003).

## R3 Travel is unclamped and may be scaled

**Decision**: the pointer's steps are summed, a quarter of each while Ctrl or ⌘ is held, and turned
into beats and values linearly. A gesture starts after 3 px. The grid applies to the held point's
time only if it moved sideways, and not with Alt or fine.

**Rationale**: a clamped pointer cannot tell that a limit was passed. Switching to fine mid-drag
must not jump. A purely vertical drag must not pull an off-grid point onto the grid.

## R4 Focus and keys

**Decision**: a new key scope, Envelope. The canvas takes focus on a press in Envelope mode and
handles its keys itself. It consumes the shared Edit keys even with nothing to act on. The window's
command binding asks `EnvelopeKeys` first, which covers the macOS menu and rebound menu keys.

**Rationale**: Delete with an empty selection must not reach the clip behind (FR-026). One hook in
`BindCommands` replaces a branch in each menu handler.

**Rejected**: reusing the piano roll's move actions: their names speak of notes, and a rebinding
there would change envelopes.

## R5 Steps for the arrow keys

**Decision**: time moves by the grid's step (also with snap off), value by 2 % of the range; with
Shift a quarter of both. Each press is one undo step.

## R6 Reset writes no points

**Decision**: reset sets an empty point list through the ordinary setter. Reset all is one undo
group. The Reset menu and the right-click menu are built from the same list of envelopes.

**Rationale**: the renderer already skips an empty envelope, so it is identical to one never edited (FR-021).

## R7 Scaling, tilt, reverse and flip (US3)

**Decision**: port the mockup's `transform`: scale around an anchor in dB for Volume, silence stays
silent, and the largest share of the change that fits the limits is found by bisection. Reverse
swaps the order and negates bends. Linear for Pan and Velocity.

## R8 Range, paste, shapes and clean up (US4, US5, US7, US8)

**Decision**: edges are pairs of points one `ControllerStroke.Junction` apart, as in
`AutomationRangeShift`; the cutting code is shared, not copied. Copied points live in one
app-wide `EnvelopeClipboard`, as normalised heights with their source kind. Simplify is
Ramer-Douglas-Peucker on the drawn curve, its tolerance 0…30 % of the range for 0…100 %, so FR-019
is its definition. Smooth is a Gaussian over points resampled to the line.

## R9 Architecture ceilings

**Decision**: the envelope's target picker, Reset button and loading move out of
`AudioClipEditorView` into `EnvelopeMenus` and `ClipEnvelopes`; choosing what a press does for each tool moves out
of `WaveformView` into `ClipEnvelopeEditor`, and drawing into `ClipEnvelopeDrawing`.

**Rationale**: the three host types are at their ceilings, which may only fall.

## R10 Points on exactly the same time

**Finding**: the native setters sort with an unstable sort, so two points on one time may swap in a
large envelope. **Decision**: commands that need an order (steps, range edges) keep a junction gap.
Moving a group onto another point's time is left as it is: the editor reads back what the engine
stored, so picture and sound agree.
