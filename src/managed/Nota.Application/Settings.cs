// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// App settings contract. The interface + data live in Application (ViewModels
// depend on them); the JSON-on-disk implementation is SettingsService in
// Infrastructure.

using System.Collections.Generic;

namespace Nota.Application;

public enum ToolbarSide { Left, Right }

/// <summary>Which side of the clip editor its side panel sits on (specs/125, FR-007).</summary>
public enum ClipPanelSide { Left, Right }

/// <summary>Which side of the main window the browser panel sits on (specs/139, #624).
/// Left is the default and the behaviour before this setting; stored as a number; read it
/// through <see cref="BrowserSides.Of"/>, which turns an unknown value into Left.</summary>
public enum BrowserSide { Left = 0, Right = 1 }

public static class BrowserSides
{
    /// <summary>The side in effect: Right only when stored exactly so, else Left.</summary>
    public static BrowserSide Of(Settings s) =>
        s.BrowserSide == BrowserSide.Right ? BrowserSide.Right : BrowserSide.Left;
}

/// <summary>Where the docked Detail panel (and the docked Mixer above it) sits in the main
/// window (specs/138): across the body's full width, or under the main view only with the
/// browser running full height. Stored as a number; read it through
/// <see cref="DetailPlacements.Of"/>, which turns an unknown value into Bottom.</summary>
public enum DetailPlacement { Bottom = 0, Center = 1 }

public static class DetailPlacements
{
    /// <summary>The placement in effect: Center only when stored exactly so, else Bottom.</summary>
    public static DetailPlacement Of(Settings s) =>
        s.DetailPanelPlacement == DetailPlacement.Center ? DetailPlacement.Center : DetailPlacement.Bottom;
}

/// <summary>The clip editor side panel's section ids, as stored in settings (specs/125).</summary>
public static class ClipPanelSections
{
    public const string Clip = nameof(Clip), Notes = nameof(Notes), Scale = nameof(Scale), Display = nameof(Display),
        Generate = nameof(Generate), Playback = nameof(Playback), Warp = nameof(Warp), Adsr = nameof(Adsr),
        Points = nameof(Points), Transform = nameof(Transform), Shapes = nameof(Shapes), CleanUp = nameof(CleanUp);
}

/// <summary>How the browser's Projects tab orders projects (spec 092, #582).</summary>
public enum ProjectsSortOrder { Date, Name }

/// <summary>The appearance before colour themes (spec 011). Still written, in step with
/// the chosen theme's kind, so an older Nota opening this settings file gets a sensible
/// variant; read only to migrate (see <see cref="Appearance"/>).</summary>
public enum AppTheme { Dark, Light, System }

public sealed class Settings
{
    public ToolbarSide ToolbarSide { get; set; } = ToolbarSide.Left;
    /// <summary>Legacy appearance (Dark / Light / System). Kept in step with
    /// <see cref="ColourTheme"/> for older versions; read only when ColourTheme is empty.</summary>
    public AppTheme Theme { get; set; } = AppTheme.Dark;
    /// <summary>The colour theme the UI wears — a theme id such as "studio-dark", or
    /// "system" to follow the OS with <see cref="SystemDarkTheme"/> / <see cref="SystemLightTheme"/>.
    /// Empty until first resolved from the legacy <see cref="Theme"/>. Studio Dark by default —
    /// a DAW is used in dark rooms for long sessions.</summary>
    public string ColourTheme { get; set; } = "";
    /// <summary>Theme worn while following the OS and it is in dark mode (a dark theme).</summary>
    public string SystemDarkTheme { get; set; } = Appearance.StudioDark;
    /// <summary>Theme worn while following the OS and it is in light mode (a light theme).</summary>
    public string SystemLightTheme { get; set; } = Appearance.StudioLight;
    /// <summary>The accent colour (spec 084, Settings → Appearance): empty for Orange, a preset
    /// id, or "custom" for <see cref="CustomAccent"/>. One choice, worn in every theme. An
    /// unknown value reads as Orange (<see cref="AccentSettings.Resolve"/>).</summary>
    public string Accent { get; set; } = "";
    /// <summary>The last custom accent, #RRGGBB — kept while a preset is worn, so Custom
    /// offers it again.</summary>
    public string CustomAccent { get; set; } = "";
    /// <summary>The look (spec 091, Settings → Appearance): empty or "new" for the current look,
    /// "classic" for 0.59's colours, corners and Geist Mono values. Worn over every theme. An
    /// unknown value reads as New and is never rewritten on read (<see cref="Nota.Application.Looks.Resolve"/>).</summary>
    public string Look { get; set; } = "";
    /// <summary>How Arrangement clips are drawn (spec 091, Settings → Appearance → Clips): empty to
    /// follow the look (Classic → solid, New → tinted), or the user's pick, "solid" or "tinted",
    /// which wins over the look (<see cref="Nota.Application.Looks.ClipStyleOf"/>).</summary>
    public string ClipStyle { get; set; } = "";
    /// <summary>Whether Session view shows its inspector column (toolbar toggle). On by default;
    /// folding it gives the clip grid its width back on small windows.</summary>
    public bool SessionInspectorOpen { get; set; } = true;
    /// <summary>Which way the Session grid runs (specs/108, Settings → Editing → Session, or the
    /// Session toolbar): "down" — a scene per row, a track per column (the default) — or
    /// "across" — a scene per column, a track per row. Anything else reads as "down". An app
    /// setting on this computer, never in the project; Nota Remote / Nota NX can follow it.</summary>
    public string SessionGrid { get; set; } = "down";
    /// <summary>Browser sample library folder ("" = default ~/Music/Nota Samples). M7-4.
    /// Since spec 092 a mirror of the default <see cref="SampleFolders"/> entry, rewritten on
    /// every save: older versions and Nota Mosaic's <c>samples:</c> refs read it.</summary>
    public string SamplesFolder { get; set; } = "";
    /// <summary>The sample folders the browser's Files tab shows (spec 092, #346 / #268), in
    /// order; exactly one is the default (packs install there). Null in settings written by
    /// older versions — migrated from <see cref="SamplesFolder"/> on load.</summary>
    public List<SampleFolderEntry>? SampleFolders { get; set; }
    /// <summary>The Files tab shows the file-system browse view instead of the folder tree
    /// (spec 092, #580).</summary>
    public bool FilesBrowseMode { get; set; }
    /// <summary>The folder the Files tab's browse view showed last ("" = the default folder).</summary>
    public string FilesBrowseFolder { get; set; } = "";
    /// <summary>The Projects tab's order: newest first (the default) or by name (#582).</summary>
    public ProjectsSortOrder ProjectsSort { get; set; } = ProjectsSortOrder.Date;
    /// <summary>Browser projects folder ("" = default ~/Documents/Nota Projects). M7-4.</summary>
    public string ProjectsFolder { get; set; } = "";
    /// <summary>Last app version whose "What's New" the user has already seen ("" = never).
    /// Compared against the running app version on launch to show the changelog once.</summary>
    public string LastSeenVersion { get; set; } = "";
    /// <summary>Recently opened/saved project bundle paths, most-recent first. Shown on the
    /// welcome screen; capped and pruned of missing folders when displayed.</summary>
    public List<string> RecentProjects { get; set; } = new();
    /// <summary>Instruments added most recently, most-recent first (spec 034): "Add track ▸
    /// Recent". Rules in <see cref="Nota.Application.RecentInstruments"/>.</summary>
    public List<RecentInstrument> RecentInstruments { get; set; } = new();
    /// <summary>Show the welcome screen (recent projects launcher) on startup. On by default;
    /// toggled from the welcome screen's "Show on startup" checkbox.</summary>
    public bool ShowWelcomeOnStartup { get; set; } = true;
    /// <summary>Look for a newer Nota release on launch and once a day while running (#58).
    /// On by default; Settings → Updates. Help → Check for updates… works either way, and
    /// nothing downloads until the user clicks Update.</summary>
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>The Mixer window's view: "strips" or "map" (the Stereo Map, specs/008).
    /// A per-user preference, remembered between openings.</summary>
    public string MixerView { get; set; } = "strips";
    /// <summary>Where the Mixer lives (specs/054): false = docked as a bottom panel in the main
    /// window, true = its own window. Toggled from the panel / window and View → Mixer in its
    /// own window.</summary>
    public bool MixerFloating { get; set; }
    /// <summary>Last normal Modular window bounds; x/y are screen pixels, dimensions design units.</summary>
    public double ModularWindowWidth { get; set; } = 1200;
    public double ModularWindowHeight { get; set; } = 800;
    public int? ModularWindowX { get; set; }
    public int? ModularWindowY { get; set; }
    /// <summary>Modular's timeline (specs/164): on show under the graph, and its height (0 = the default).</summary>
    public bool ModularTimelineShown { get; set; } = true;
    public double ModularTimelineHeight { get; set; }
    /// <summary>The Mixer was shown when the user last showed or hid it; restored on launch
    /// (specs/054). Quitting the app does not count as hiding it.</summary>
    public bool MixerShown { get; set; }
    /// <summary>The Assistant panel (specs/098) was shown when the user last showed or hid it;
    /// restored on launch, like <see cref="MixerShown"/>.</summary>
    public bool AssistantShown { get; set; }
    /// <summary>Width of the Assistant panel in design units, set by dragging its left edge
    /// (specs/098). Clamped 280 – 560; 360 by default.</summary>
    public double AssistantWidth { get; set; } = 360;
    /// <summary>The Scripts panel (specs/127 FR-005a) was shown in the right-hand area when the
    /// user last showed or hid it; restored on launch. It shares the area's width with the
    /// Assistant (<see cref="AssistantWidth"/>).</summary>
    public bool ScriptsShown { get; set; }
    /// <summary>Scripts' share of the right-hand area's height when Scripts and the Assistant
    /// are both shown (specs/127), 0.2 – 0.8; 0.55 by default.</summary>
    public double ScriptsSplit { get; set; } = 0.55;
    /// <summary>The Generate audio panel (specs/152) was shown in the right-hand area when the user
    /// last showed or hid it; restored on launch.</summary>
    public bool GenerateShown { get; set; }
    /// <summary>The model picked for Generate audio; empty for the default one. It stays picked
    /// while it is not installed, so a removed model comes back into use when it returns.</summary>
    public string GenerateModel { get; set; } = "";
    /// <summary>Model terms the user accepted, by model id (specs/152 FR-030).</summary>
    public Dictionary<string, AcceptedTerms> GenerateTerms { get; set; } = new();
    /// <summary>Where the Assistant's answers come from (specs/124): search only (specs/098),
    /// the user's Ollama or OpenAI-compatible server, or a bundled model.</summary>
    public Nota.Application.Assistant.Model.ModelSourceKind AssistantSource { get; set; }
    /// <summary>The Ollama server's address; its usual local one by default.</summary>
    public string AssistantOllamaAddress { get; set; } = "http://localhost:11434";
    /// <summary>The OpenAI-compatible server's address (LM Studio, llama-server…); empty until set.</summary>
    public string AssistantOpenAiAddress { get; set; } = "";
    /// <summary>The model picked per source ("Ollama" → "qwen2.5:7b"), so switching sources keeps
    /// each one's choice. The server's key is never here: it lives in the system's secret store.</summary>
    public Dictionary<string, string> AssistantModels { get; set; } = new();
    /// <summary>Hosts not on this computer the user agreed to send questions to (specs/124 FR-006).</summary>
    public List<string> AssistantConfirmedHosts { get; set; } = new();
    /// <summary>Whether a model can call tools, learned when the server doesn't say:
    /// "&lt;address&gt;|&lt;model&gt;" → true / false. Cleared by Refresh.</summary>
    public Dictionary<string, bool> AssistantToolSupport { get; set; } = new();
    /// <summary>Height of the docked Mixer panel in design units, set by dragging its top edge
    /// (specs/054). 0 = its natural height (full strips), clamped to what the window fits.</summary>
    public double MixerDockHeight { get; set; }
    /// <summary>The on-screen controller (specs/151) was shown when the user last showed or hid
    /// it; restored on launch. Quitting the app does not count as hiding it.</summary>
    public bool ControllerShown { get; set; }
    /// <summary>Where the controller lives: false = a bottom panel of the main window, true = its own window.</summary>
    public bool ControllerFloating { get; set; }
    /// <summary>Height of the docked controller in design units, set by dragging its top edge;
    /// at least 190. A short window shows it lower without changing this.</summary>
    public double ControllerHeight { get => _controllerHeight; set => _controllerHeight = Math.Max(190, value); }
    private double _controllerHeight = 390;
    /// <summary>The controller window's content, at least 340 × 190 design units; x/y are screen pixels.</summary>
    public double ControllerWindowWidth { get => _controllerWindowWidth; set => _controllerWindowWidth = Math.Max(340, value); }
    private double _controllerWindowWidth = 980;
    public double ControllerWindowHeight { get => _controllerWindowHeight; set => _controllerWindowHeight = Math.Max(190, value); }
    private double _controllerWindowHeight = 420;
    public int? ControllerWindowX { get; set; }
    public int? ControllerWindowY { get; set; }
    /// <summary>The controller's picked tab; one it does not offer at its size means the first.</summary>
    public string ControllerTab { get; set; } = "";
    /// <summary>What the controller's keyboard shows: "keys", "scale" or "chords"; anything else is "keys".</summary>
    public string ControllerMode { get => _controllerMode; set => _controllerMode = value is "scale" or "chords" ? value : "keys"; }
    private string _controllerMode = "keys";
    /// <summary>The controller's keys show the computer keys that play them.</summary>
    public bool ControllerKeyLetters { get; set; } = true;
    /// <summary>The controller goes along with the selected track and device.</summary>
    public bool ControllerFollow { get; set; } = true;
    /// <summary>Manual Clip/Pattern dock height in design units. Zero uses the tab default.</summary>
    public double ClipDockHeight { get; set; }
    public bool DetailTabText { get; set; }
    /// <summary>The Mixer's strip layout (specs/070): false = regular strips, true = compact
    /// 72 px strips. Shared by the docked panel and the pop-out window.</summary>
    public bool MixerCompact { get; set; }
    /// <summary>The Mixer's MIDI routes panel is open (specs/115).</summary>
    public bool MixerMidiRoutes { get; set; }
    /// <summary>Record a project version on every save (the History tab). On by default.</summary>
    public bool KeepVersionHistory { get; set; } = true;
    /// <summary>Bars of metronome count-in before Play / Record from stop (0 = off). Set from
    /// the metronome button's right-click menu.</summary>
    public int CountInBars { get; set; }
    /// <summary>Loop record mode (#29): false = Overdub (every loop pass adds to the MIDI take),
    /// true = Replace (a new pass you play on replaces the earlier ones). Set from the transport
    /// toggle next to Loop, ⌘⇧R, or the Transport menu.</summary>
    public bool LoopRecordReplace { get; set; }
    /// <summary>Run the built-in MCP server so an AI (Claude Desktop / Claude Code) can drive the
    /// live app. Off by default; loopback-only. Toggled in Preferences.</summary>
    public bool McpEnabled { get; set; }
    /// <summary>Loopback TCP port for the MCP HTTP server.</summary>
    public int McpPort { get; set; } = 3900;
    /// <summary>Nota Remote: serve the phone controller on the local network. Off by default;
    /// phones pair with a code from the QR. See Settings → Remote.</summary>
    public bool RemoteEnabled { get; set; }
    /// <summary>TCP port Nota Remote listens on (all interfaces).</summary>
    public int RemotePort { get; set; } = 7788;
    /// <summary>The network interface whose address the Connect phone link and QR show (#85),
    /// by its system name (en0, eth0, "Wi-Fi"); null = Automatic (a USB link first, then
    /// Wi-Fi, then Ethernet). An interface that isn't up falls back to Automatic.</summary>
    public string? RemoteInterface { get; set; }
    /// <summary>What a phone may do: 0 play notes only, 1 also control the project (mixer,
    /// transport, macros, XY, Session).</summary>
    public int RemoteAccess { get; set; } = 1;

    /// <summary>Use a connected gamepad as a live note source. Off by default; the
    /// pads play through the armed/audition instrument track like the computer
    /// keyboard. See Preferences → Gamepads.</summary>
    public bool GamepadEnabled { get; set; }
    /// <summary>Base-octave shift for gamepad notes, in semitones ÷ 12 (d-pad
    /// up/down live-shifts this)</summary>
    public int GamepadOctave { get; set; }

    /// <summary>Controller auto-mapping choices (specs/051), keyed by MIDI port uid: which
    /// profile (automatic by default), whether Nota drives the controller, and pickup.</summary>
    public Dictionary<string, ControllerChoice> Controllers { get; set; } = new();

    // --- snap grid (specs/003-adaptive-snap-grid) ------------------------------
    // App-wide, one per editor, never written to project files: opening a project
    // doesn't change how the user likes to snap.
    /// <summary>The arrangement's grid: Auto · Medium, snap on by default.</summary>
    public Nota.Application.Editing.GridSetting ArrangementGrid { get; set; } = Nota.Application.Editing.GridSetting.DefaultArrangement;
    /// <summary>The piano roll's grid, independent of the arrangement's.</summary>
    public bool AutoExpandMidiClip { get; set; }
    public Nota.Application.Editing.GridSetting PianoRollGrid { get; set; } = Nota.Application.Editing.GridSetting.DefaultPianoRoll;
    /// <summary>The piano roll's Quantize (and clip tools') step — its own value, so the
    /// result never depends on the zoom. 1/16 by default.</summary>
    public Nota.Application.Editing.GridStep QuantizeStep { get; set; } = Nota.Application.Editing.GridStep.Of(1, false);

    // --- command palette (⌘⇧P) ----------------------------------------------
    /// <summary>How often and when each palette / browser item was last applied, by palette
    /// id — frecency for the ranking (CP-15).</summary>
    public Dictionary<string, Nota.Application.Palette.PaletteUse> PaletteUsage { get; set; } = new();
    /// <summary>The last items applied from the palette, most recent first (its Recent section).</summary>
    public List<string> PaletteRecent { get; set; } = new();

    // --- keyboard shortcuts (specs/096, #61) ------------------------------------------------
    /// <summary>The user's custom keys, by key-action id (<see cref="Input.KeyActionCatalog"/>).
    /// Only actions that differ from their default have an entry, so a new default in a later
    /// version still reaches everyone who never touched that key.</summary>
    public Dictionary<string, KeyBindingOverride> KeyBindings { get; set; } = new();

    /// <summary>Adding a plug-in by hand (browser, drag & drop, palette) opens its editor window
    /// right away (#250). On by default; Preferences → Plug-ins.</summary>
    public bool OpenPluginWindowOnInsert { get; set; } = true;
    public HashSet<string> DisabledPluginIds { get; set; } = [];
    /// <summary>Plug-in formats turned off (#306), by format id: neither scanned nor offered for adding.
    /// The ones that are off are kept, so a format a later version hosts starts on.</summary>
    public HashSet<string> DisabledPluginFormats { get; set; } = [];
    public List<string> PluginFormatPriority { get; set; } = [];

    // --- browser view options (the ⋮ button next to the browser search) ------
    /// <summary>Show each row's type as a quiet tag on the right edge of the browser list.</summary>
    public bool BrowserShowTypeTags { get; set; } = true;
    /// <summary>Group the device tabs into BUILT-IN and PLUG-INS sections with counts.</summary>
    public bool BrowserGroupBySource { get; set; } = true;
    /// <summary>Show the category chips above the device lists (Synths, Dynamics…).</summary>
    public bool BrowserCategoryChips { get; set; } = true;
    /// <summary>Float favorited devices to the top of their section.</summary>
    public bool BrowserFavoritesFirst { get; set; } = true;
    /// <summary>The browser is folded down to its icon rail.</summary>
    public bool BrowserCollapsed { get; set; }
    /// <summary>Files tab player: selecting a sample auditions it.</summary>
    public bool BrowserPreviewAuto { get; set; } = true;
    /// <summary>Files tab player: loop the audition until stopped.</summary>
    public bool BrowserPreviewLoop { get; set; }
    /// <summary>Files tab player: fader position 0..1 (gain = v², so 0.7 ≈ −6 dB, 1 = 0 dB).</summary>
    public double BrowserPreviewVolume { get; set; } = 0.7;
    /// <summary>Browser player: the demo track effect presets are heard through — a track id
    /// ("drums", "house" …), "auto" (chosen per effect) or "sample" (the Files tab's sample).</summary>
    public string BrowserPreviewFxTrack { get; set; } = "auto";
    /// <summary>Browser player on the Instr / FX / MIDI / Presets tabs: selecting a preset or
    /// device plays it. Off by default (Files has its own, BrowserPreviewAuto).</summary>
    public bool BrowserPresetPreviewAuto { get; set; }
    /// <summary>Browser player: the well shows the live spectrum instead of the waveform.</summary>
    public bool BrowserPreviewSpectrum { get; set; }

    // --- smart samples (Files tab ⋮ menu) ------------------------------------
    /// <summary>A loop dropped on the arrangement is warped to the project tempo from the tempo
    /// the sample index knows; a one-shot never is.</summary>
    public bool SamplesWarpLoops { get; set; } = true;
    /// <summary>A loop with a known key dropped on the arrangement is transposed to the project
    /// key (the shorter way, ±6 semitones; one-shots keep their pitch). Off by default — it
    /// changes the sound.</summary>
    public bool SamplesMatchKey { get; set; }

    // --- arrangement view options (View menu) --------------------------------
    /// <summary>How many clips print their name on the lane: 0 every clip, 1 the head of each
    /// run (default — a repeated pattern then reads as one block), 2 none.</summary>
    public int ArrangementClipLabels { get; set; } = 1;
    /// <summary>Show the song-structure (sections) lane over the ruler.</summary>
    public bool ArrangementShowSections { get; set; } = true;
    /// <summary>Show the time signature track over the ruler. Off by default: meter changes
    /// still apply while it is hidden (View ▸ Toggle time signature track shows it).</summary>
    public bool ArrangementShowMeterTrack { get; set; }
    public ClickSounds MetronomeSounds { get; set; } = new();
    public Dictionary<string, ClickPatternPreset> MetronomePatterns { get; set; } = new();
    /// <summary>The arrangement's track-header column sits on the right of the lanes (#72);
    /// off = on the left. View ▸ Track headers on the right, or Settings → Appearance.</summary>
    public bool ArrangementHeadersRight { get; set; }
    /// <summary>Windows / Linux: the in-window menu row (File, Edit, View…) is shown (#518).
    /// Off — the default — the Menu key at the start of the transport bar gives the whole menu,
    /// and Alt / F10 open it. View ▸ Show menu bar, or Settings → Appearance. Ignored on macOS.</summary>
    public bool ShowMenuBar { get; set; }
    /// <summary>How audio clips draw their waveform on the lanes (Settings → Appearance):
    /// 0 smooth — the peak outline around its RMS body (default; was bars before #267, so a
    /// saved 0 moves to the new default), 1 solid — one column per pixel, 2 bars — spaced
    /// peak strokes.</summary>
    public int ArrangementWaveform { get; set; }
    /// <summary>A heavier grid line every this many bars across the arrangement's lanes and
    /// ruler, counted from bar 1 (Settings → Appearance, #517): 0 off (default), 4, 8, 16 or
    /// 32. Anything else reads as off (<see cref="Editing.PhraseLines.Normalize"/>).</summary>
    public int ArrangementPhraseBars { get; set; }
    /// <summary>Splitting an audio clip writes a short fade at the cut (issue #286). On by
    /// default; a missing key in an older settings file stays on. MIDI clips are left alone.
    /// The command palette and the clip menu can still fade a join when this is off.</summary>
    public bool SplitFades { get; set; } = true;
    /// <summary>Default instrument on a newly added instrument track (#451, Settings -> Editing):
    /// "volt" (Nota Volt, the default) or "none" (empty instrument track). Anything else reads as "volt".</summary>
    public string DefaultNewInstrument { get; set; } = "volt";
    /// <summary>Interface scale in percent (Settings → Appearance, spec 027): one of
    /// <see cref="Application.InterfaceScale.Presets"/>; anything else reads as 100.</summary>
    public int InterfaceScale { get; set; } = Application.InterfaceScale.Default;
    /// <summary>Text size step in points (Settings → Appearance, spec 038): one of
    /// <see cref="UI.TextSize.Steps"/>; anything else reads as 0.</summary>
    public int TextSize { get; set; } = UI.TextSize.Default;
    /// <summary>The interface font family name (Settings → Appearance): any family installed on
    /// this computer, worn over the app's Geist faces like a skin's font.family. Empty (default) or
    /// an uninstalled name reads as the app's own font; applied live.</summary>
    public string UiFont { get; set; } = "";
    /// <summary>Interface language code, lower-case (Settings → Appearance, spec 068): "en" or
    /// "fr". Read at start-up, so a change applies after a restart. An empty, unknown or
    /// hand-edited value reads as English (<see cref="Localization.UiLanguage.Normalize"/>).</summary>
    public string Language { get; set; } = Localization.UiLanguage.Default;
    /// <summary>How Nota draws (Settings → Graphics, spec 121): "" (Automatic), "angle", "wgl",
    /// "metal", "opengl", "egl", "glx", "vulkan" or "cpu". Read at start-up, before the UI starts,
    /// so a change applies after a restart. An empty, unknown or other-OS value reads as Automatic
    /// (<see cref="Graphics.GraphicsChoice.Resolve"/>).</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(Graphics.LenientStringConverter))]
    public string GraphicsRendering { get; set; } = "";
    /// <summary>Which graphics card, Windows only (spec 121): "" (Automatic), "power-saving" or
    /// "high-performance". Anything else reads as Automatic.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(Graphics.LenientStringConverter))]
    public string GraphicsCard { get; set; } = "";
    /// <summary>How frames reach the screen, Windows only (spec 121): "" (Automatic),
    /// "low-latency" or "compatibility". Anything else reads as Automatic.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(Graphics.LenientStringConverter))]
    public string GraphicsPresentation { get; set; } = "";
    /// <summary>Piano-roll note audition (#46): notes sound while they are placed, clicked or
    /// dragged. The speaker chip in the clip editor's header; on by default.</summary>
    public bool PianoRollAudition { get; set; } = true;

    public bool DetachedDetailShowDevices { get; set; } = true;
    /// <summary>Piano-roll notes in their articulation's colour instead of the track's (specs/085,
    /// FR-015). The palette chip in the clip editor's header; off by default.</summary>
    public bool PianoRollNoteColorByArticulation { get; set; }
    /// <summary>Logical lane heights keyed by velocity, MPE dimension or MIDI controller.</summary>
    public Dictionary<string, double> PianoRollLaneHeights { get; set; } = new();
    /// <summary>The lane area under the notes folded into its handle (#1231 4): the velocity,
    /// expression and controller lanes start hidden, leaving the notes the room.</summary>
    public bool PianoRollLanesCollapsed { get; set; }
    /// <summary>Step height of the Pattern grid's rows in px (specs/123): 18 normal (8 rows fit the default
    /// docked panel) or 34 tall, the default — room to set a velocity by where you click.</summary>
    public int PatternRowHeight { get; set; } = 34;
    /// <summary>Audio I/O setup per capture device (specs/086): switched-off inputs and their
    /// names, keyed by <see cref="InputSetups.KeyOf"/>. A device never set up has no entry.</summary>
    public Dictionary<string, InputSetup> InputSetups { get; set; } = new();
    /// <summary>Output setup per playback device (specs/089): Main and Cue pairs and where the
    /// click goes, keyed by <see cref="OutputSetups.KeyOf"/>. A device never set up has no entry.</summary>
    public Dictionary<string, OutputSetup> OutputSetups { get; set; } = new();
    /// <summary>Shift + wheel over a note in the piano roll (specs/063): false — wheel up raises
    /// the velocity; true — wheel up lowers it.</summary>
    public bool PianoRollVelocityWheelReversed { get; set; }
    /// <summary>Velocity steps per wheel notch, 0–2 (<see cref="Editing.VelocityWheel"/>); 0 turns
    /// the gesture off and Shift + wheel only scrolls.</summary>
    public double PianoRollVelocityWheelMultiplier { get; set; } = 1.0;
    /// <summary>Clip editor track mode (specs/059, #49): the piano roll shows every MIDI clip of
    /// the edited track on the arrangement's timeline. The Clip | Track switch at the top of
    /// the clip editor's inspector; off (clip mode) by default.</summary>
    public bool ClipEditorTrackMode { get; set; }
    /// <summary>The clip editor's side panel (specs/125): on the left by default, on the right
    /// from Preferences › Layout.</summary>
    public ClipPanelSide ClipPanelSide { get; set; } = ClipPanelSide.Left;
    /// <summary>Where the Detail panel docks (specs/138, Preferences › Layout).</summary>
    public DetailPlacement DetailPanelPlacement { get; set; } = DetailPlacement.Bottom;
    /// <summary>Which side of the main window the browser panel sits on (specs/139, #624,
    /// Preferences › Layout): on the left by default, on the right from the page.</summary>
    public BrowserSide BrowserSide { get; set; } = BrowserSide.Left;
    /// <summary>Whether the MIDI / audio clip editor shows its side panel (the header's panel
    /// toggle and the rail's hide button, specs/125).</summary>
    public bool MidiClipPanelShown { get; set; } = true;
    public bool AudioClipPanelShown { get; set; } = true;
    /// <summary>Audio clip editor: stack left and right channel waveforms vertically instead of combined (#462).</summary>
    public bool AudioClipSplitChannels { get; set; } = false;
    /// <summary>The side panel's picked section per editor kind (specs/125): MIDI — Clip, Notes,
    /// Scale, Display, Generate; audio — Clip, Playback, Warp, Display. An unknown name reads as
    /// the default.</summary>
    public string MidiClipPanelSection { get; set; } = ClipPanelSections.Notes;
    public string AudioClipPanelSection { get; set; } = ClipPanelSections.Clip;
    /// <summary>The clip editor's secondary tool (specs/125, FR-014a): held with Tab, set by a
    /// right-click on the palette or Shift + its number. The primary tool is session-only.</summary>
    public Nota.Application.Editing.EditTools.EditTool ClipSecondaryTool { get; set; } = Nota.Application.Editing.EditTools.EditTool.Draw;
    /// <summary>Each tool's options next to the palette (specs/125, FR-013).</summary>
    public Nota.Application.Editing.EditTools.SelectOptions ClipSelectOptions { get; set; } = new();
    public Nota.Application.Editing.EditTools.DrawOptions ClipDrawOptions { get; set; } = new();
    public Nota.Application.Editing.EditTools.EraseOptions ClipEraseOptions { get; set; } = new();
    public Nota.Application.Editing.EditTools.PaintOptions ClipPaintOptions { get; set; } = new();
    public Nota.Application.Editing.EditTools.LineOptions ClipLineOptions { get; set; } = new();
    public Nota.Application.Editing.EditTools.SplitOptions ClipSplitOptions { get; set; } = new();
    /// <summary>Keep drawn notes in the scale (specs/125, US5): placing snaps to the clip's scale. Off by default.</summary>
    public bool ClipKeepInScale { get; set; }
    /// <summary>Arm-on-select (#332): selecting an instrument track arms it alone, so the
    /// keyboard plays the track you're on. Transport ▸ Auto-arm selected track; off by default.</summary>
    public bool ArmOnSelect { get; set; }
    /// <summary>Open the Detail panel on select (#308): selecting a track or clip opens a closed
    /// Detail panel, as before #308. Off by default — a selection only follows an open panel and
    /// a double-click opens it. Settings → Appearance.</summary>
    public bool OpenDetailOnSelect { get; set; }
    /// <summary>The XL panel's height above the device chain (specs/085, #540): the Devices
    /// panel's splitter sizes it while a device is in XL. 0 = the default (460).</summary>
    public double XlPanelHeight { get; set; }

    /// <summary>Experimental features turned on in Settings › Experimental, by flag id
    /// (Features.FeatureFlags; specs/127 FR-040). Absent = off. Read when Nota starts.</summary>
    public Dictionary<string, bool> ExperimentalFeatures { get; set; } = new();

    /// <summary>Label every note of the piano-roll keyboard: the keys column
    /// shows all note names (C, C#, D …) instead of only C. Off by default; a beginner aid
    /// set from Settings → Appearance.</summary>
    public bool PianoRollLabelAllNotes { get; set; } = false;

    /// <summary>A single click on empty piano-roll grid adds a note with the Select tool. Off by
    /// default: it takes a double-click, so a click that only clears the selection adds nothing.
    /// The Draw tool always adds with one click. Settings → Editing.</summary>
    public bool PianoRollSingleClickAddsNote { get; set; }
}

/// <summary>Which version of a model's terms the user accepted, and when.</summary>
public sealed class AcceptedTerms
{
    public string Version { get; set; } = "";
    public DateTimeOffset At { get; set; }
}

/// <summary>One sample folder in <see cref="Settings.SampleFolders"/>. <see cref="Path"/> is
/// absolute and normalised; <see cref="Name"/> is only the label Nota shows (null = the
/// folder's name) — renaming never touches the disk.</summary>
public sealed class SampleFolderEntry
{
    public string Path { get; set; } = "";
    public string? Name { get; set; }
    public bool IsDefault { get; set; }
}

/// <summary>A sample folder as the UI sees it: list index, absolute path, label, default
/// flag, and whether the folder could be found at the last look.</summary>
public sealed record ResolvedSampleFolder(int Index, string Path, string Label, bool IsDefault, bool Available);

public enum SampleFolderOutcome { Added, AlreadyPresent, Inside, Contains, NotADirectory }

/// <summary>What adding a folder did; <see cref="Other"/> is the index of the entry it clashed with (−1 otherwise).</summary>
public readonly record struct SampleFolderResult(SampleFolderOutcome Outcome, int Other = -1)
{
    public bool Ok => Outcome == SampleFolderOutcome.Added;
}

/// <summary>The user's choice for one controller port (specs/051). <see cref="ProfileId"/>
/// null = pick the profile automatically; "none" = plain MIDI; otherwise a profile id.</summary>
public sealed class ControllerChoice
{
    public string? ProfileId { get; set; }
    public bool Enabled { get; set; } = true;
    public bool PickupOn { get; set; } = true;
}

public interface ISettingsService
{
    Settings Current { get; }
    void Save();
    /// <summary>Fired after Save() so views can re-apply settings live.</summary>
    event Action? Changed;

    /// <summary>The default sample folder (resolved, created) — where packs install and what
    /// Nota Mosaic's <c>samples:</c> refs resolve against. M7-4; spec 092.</summary>
    string ResolvedSamplesFolder();

    // --- sample folders (spec 092) -------------------------------------------------------
    // Defaults keep simple implementations (test doubles) working with one folder.

    /// <summary>Every sample folder, in list order. Never creates
    /// folders other than the default.</summary>
    IReadOnlyList<ResolvedSampleFolder> ResolvedSampleFolders()
    {
        var p = ResolvedSamplesFolder();
        return new[] { new ResolvedSampleFolder(0, p, System.IO.Path.GetFileName(p.TrimEnd('/', '\\')), true, System.IO.Directory.Exists(p)) };
    }
    SampleFolderResult AddSampleFolder(string path) => new(SampleFolderOutcome.NotADirectory);
    bool RemoveSampleFolder(int index) => false;
    void RenameSampleFolder(int index, string? name) { }
    void SetDefaultSampleFolder(int index) { }
    /// <summary>Raised after the list of sample folders changed (added, removed, renamed, default moved).</summary>
    event Action? SampleFoldersChanged { add { } remove { } }
    /// <summary>The projects folder to browse (resolved default, created). M7-4.</summary>
    string ResolvedProjectsFolder();
    /// <summary>App-managed presets folder (created). M7-4.</summary>
    string PresetsFolder();
}

/// <summary>One action's custom keys (specs/096): per slot, null keeps the default, "" leaves
/// it unassigned, anything else is the key in glyph notation ("⌘T", "⌥⇧↑", "Q").</summary>
public sealed class KeyBindingOverride
{
    public string? Primary { get; set; }
    public string? Alternative { get; set; }
}

public readonly record struct ClickPatternPreset(int ClickCount, ulong ClickAccents, ClickSounds? Sounds = null);

public sealed record ClickSounds(string? Normal = null, string? Strong = null);
