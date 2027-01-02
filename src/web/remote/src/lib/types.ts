// SPDX-License-Identifier: AGPL-3.0-only
// The messages Nota sends (see Nota.Remote/RemoteHub.State.cs for the writer side).

export type TrackKind = 'drum' | 'inst' | 'audio' | 'group' | 'return';

export interface Track {
  id: number;
  name: string;
  color: string;
  kind: TrackKind;
  dev: string;
  grp: number;
  /** The instrument takes per-note expression (MPE): the Keys screen offers Expressive. */
  mpe?: boolean;
  /** Drum tracks: [note, name] per pad. */
  pads?: [number, string][];
}

/** What Nota tells the phone about colour (specs/014 contracts/theme-message.md). */
export interface ThemeMessage {
  t: 'theme';
  /** The theme Nota wears (Follow Nota). */
  on: string;
  /** The user's dark-mode and light-mode picks (Follow phone). */
  dark: string;
  light: string;
  /** The dark and light ink text on a solid fill is chosen from. */
  ink: [string, string];
  /** Each theme named above, once: token → CSS colour, and a skin's typeface and corner
   * radii (spec 087; specs/090 contracts/theme-message.md) — absent means Geist and the design scale. */
  th: Record<string, ThemeEntry>;
}

export interface ThemeEntry {
  name: string;
  dark: boolean;
  c: Record<string, string>;
  /** The skin's typeface family; the phone wears it when it has it, Geist otherwise. */
  font?: string;
  /** Every corner step in px as the desktop draws it under this skin. */
  r?: Partial<Record<RadiusStep, number>>;
}

export type RadiusStep = 'card' | 'group' | 'field' | 'cell' | 'valueBar' | 'switch' | 'fine';

export interface Project {
  host: string;
  /** Whether Nota's theme is dark — only read when Nota sends no theme (an older Nota). */
  dark: boolean;
  tracks: Track[];
  key: { root: number; minor: boolean; name: string } | null;
  scenes: number;
  sections: [string, number][];
  access: 'control' | 'play';
  /** The track Nota has this phone on. */
  you: number;
  follow: boolean;
}

export interface Transport {
  play: boolean;
  rec: boolean;
  loop: boolean;
  met: boolean;
  pos: number;
  bpm: number;
  ls: number;
  le: number;
  can: boolean;
}

/** [id, volume (0..1.5), pan, mute, solo, arm, meterL, meterR, held-by name, held-by connection]. */
export type MixRow = [number, number, number, number, number, number, number, number, string, number];

export interface Mixer {
  ch: MixRow[];
  /** [volume, meterL, meterR, held-by, held-by connection]. */
  m: [number, number, number, string, number];
}

export interface XyAxis {
  n?: string;
  d?: string;
  v?: number;
  txt?: string;
  map: string | null;
  tilt: string | null;
}

export interface Xy {
  id: number;
  ok: boolean;
  auto: boolean;
  x: XyAxis;
  y: XyAxis;
}

export interface MacroKnob {
  n?: string;
  v?: number;
  txt?: string;
  a?: boolean;
  map: string | null;
}

export interface Macros {
  id: number;
  di: number;
  devs: string[];
  /** The page of that device and the page names (specs/114); older Nota: absent. */
  pg?: number;
  pgs?: string[];
  /** Controller only: the track's modulation, 0..1 (specs/167). */
  mod?: number;
  k: MacroKnob[];
}

/** One LED display frame (specs/114, contracts/remote-led.md): RLE4 runs in base64. */
export interface Led {
  id: number;
  di: number;
  pg: number;
  w: number;
  h: number;
  seq: number;
  /** The dots, one level 0..15 each, decoded. */
  dots: Uint8Array;
}

/** Per scene: [state (0 empty, 1 filled, 2 queued, 3 playing, 4 recording), length beats, progress 0..1]. */
export interface SessionTrack {
  id: number;
  /** A group: its members' ids (every clip-holding track below it); it has no slots of its own. */
  k?: number[];
  c: [number, number, number][];
  /** The slot whose launch waits for its launch point — also a restart of the slot playing (issue 480). */
  w?: number;
}

export interface Session {
  n: number;
  tr: SessionTrack[];
  /** Rows with a launch waiting, including rows that queued only stops (issue 480). Older Nota: absent. */
  q?: number[];
  /** Nota's Session selection (specs/107): a slot, a scene row, or nothing. Older Nota: absent. */
  sel?: { id: number; i: number } | { row: number } | null;
  /** Nota's Session grid runs scenes across (specs/108); absent: scenes down, or an older Nota. */
  ax?: 'across';
}

/** What a hardware controller's knobs are on in Nota (specs/107, contracts/remote-focus.md). */
export interface Focus {
  on: true;
  ctl: string;
  mode: 'device' | 'volume' | 'pan' | 'send';
  send?: number;
  id: number;
  tn: string;
  dev: string | null;
  md: number | null;
  pg: number;
  pn: number;
  pgn: string;
  bank: [number, number];
}

export interface Learn {
  on: boolean;
  pend: string | null;
}

export interface Articulations {
  id: number;
  maps: { id: number; track: string; name: string }[];
  count?: number;
  current?: number;
  revision?: string;
  items?: { id: number; name: string; color: string; default: boolean }[];
}

export type Screen = 'Controller' | 'Scenes' | 'Mixer' | 'Pads' | 'Keys' | 'XY' | 'CC' | 'Macros';
/** The screens on the tabs, and the ones the menu beside them opens (specs/167). */
export const TABS: Screen[] = ['Controller', 'Scenes', 'Mixer'];
export const MORE: Screen[] = ['Pads', 'Keys', 'XY', 'CC', 'Macros'];

/** ok · weak (> 50 ms) · lost (was connected, retrying) · down (Nota unreachable) · expired (needs a code). */
export type LinkState = 'connecting' | 'ok' | 'weak' | 'lost' | 'down' | 'expired' | 'left';

/** One Session slot's content as the desktop slot draws it (issue 557; specs/090
 * contracts/clips-message.md): notes in 1/64 of the clip's length, or 48 peaks 0–99. */
export interface ClipPreview {
  /** Track id and scene index. */
  id: number;
  i: number;
  /** 'n' notes, 'p' peaks, 'x' the slot is empty now. */
  k: 'n' | 'p' | 'x';
  nm?: string;
  col?: string;
  len?: number;
  n?: [number, number, number][];
  p?: number[];
  rec?: boolean;
}

export interface ClipsMessage {
  t: 'clips';
  /** The first batch of a full send: forget previews not in it. */
  all: boolean;
  s: ClipPreview[];
}
