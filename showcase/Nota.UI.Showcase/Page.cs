// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia.Controls;

namespace Nota.UI.Showcase;

/// <summary>One page of the gallery.</summary>
/// <param name="Group">Its heading in the page list.</param>
/// <param name="Name">Its name.</param>
/// <param name="Icon">Its icon in the page list.</param>
/// <param name="Words">More words the search finds it by.</param>
/// <param name="Lead">The line under the heading.</param>
/// <param name="Controls">The library's controls it presents.</param>
/// <param name="Build">Makes what is on it, new each time it opens.</param>
public sealed record Page(string Group, string Name, GlyphKind Icon, string Words, string Lead, Type[] Controls, Func<IEnumerable<Control>> Build)
{
    private const string Guideline = "Guideline", Family = "Controls";

    /// <summary>Every page, in the order of the list.</summary>
    public static IReadOnlyList<Page> All { get; } =
    [
        new(Guideline, "Overview", GlyphKind.Home, "home start theme",
            "Controls, styles and colour themes from Nota, as one Avalonia library. Pick a theme below; every page follows it.", [], Pages.Overview.Build),
        new(Guideline, "Colours", GlyphKind.Palette, "palette theme token brush",
            "Every colour is a key with a value in each theme. Click a swatch to copy its key.", [], Pages.Colours.Build),
        new(Guideline, "Type", GlyphKind.CardLabel, "font geist text size weight",
            "One typeface, Geist, with fixed-width digits so a changing value never shifts.", [], Pages.TypeScale.Build),
        new(Guideline, "Text states", GlyphKind.Doc, "ink disabled danger",
            "State is told by ink, never by opacity. Each ink is shown on the surfaces it is used on.", [], Pages.TextStates.Build),
        new(Guideline, "Shapes and depth", GlyphKind.LayoutPanels, "corner radius shadow spacing",
            "Corners run from 9 on cards to 2 on the smallest parts. The shell is flat; depth belongs inside device cards.", [typeof(RuleSection)], Pages.Shapes.Build),
        new(Guideline, "Icons", GlyphKind.Star, "glyph symbol",
            "One set, drawn on a 24-unit grid with a 1.6 pen. Click an icon to copy its name.", [typeof(Glyph)], Pages.Icons.Build),
        new(Family, "Buttons", GlyphKind.CardSection, "button icon chip pill toggle track mute solo arm record",
            "Buttons have no border. Picked is a soft tint; solid orange means something is live.", [typeof(TrackMixKey)], Pages.Buttons.Build),
        new(Family, "Switches and segments", GlyphKind.CardSwitch, "switch toggle segments checkbox check box",
            "On is light grey in the shell and orange inside a device.", [typeof(ToggleSwitch), typeof(SwitchTrack), typeof(Segments)], Pages.Switches.Build),
        new(Family, "Fields", GlyphKind.CardNumber, "text field dropdown search number combobox colour picker color",
            "Fields sit on the same faint well as buttons. Focus is a 1 px orange outline.", [typeof(SearchField), typeof(DragNumber), typeof(ColourPicker)], Pages.Fields.Build),
        new(Family, "Knobs", GlyphKind.CardKnob, "knob dial rotary pan send",
            "Drag up or down. Hold Shift for fine steps, double-click to reset. The value is always on screen.", [typeof(Knob), typeof(PanKnob)], Pages.Knobs.Build),
        new(Family, "Sliders and faders", GlyphKind.Sliders, "slider fader volume range wheel pitch modulation pan bar",
            "A click never jumps the value. Drag along the bar, or up and down.",
            [typeof(SliderTrack), typeof(ValueBar), typeof(PanBar), typeof(RangeSliderTrack), typeof(MiniFader), typeof(VFader), typeof(PerformWheel)], Pages.Sliders.Build),
        new(Family, "Meters", GlyphKind.CardMeter, "level peak volume gain reduction compressor",
            "Green below −6 dB, amber up to 0 dBFS, red at a clip. Meters are never animated between readings.",
            [typeof(MeterBar), typeof(MeterFader), typeof(GrMeter)], Pages.Meters.Build),
        new(Family, "Menus and dialogs", GlyphKind.CardMenu, "menu dialog tooltip context shortcut",
            "A hovered item fills with orange. Deleting comes last, in the danger ink.", [], Pages.Menus.Build),
        new(Family, "Tabs and lists", GlyphKind.List, "tabs list scroll bar row",
            "A selected row gets the well and a 2 px orange tick.", [typeof(ThinScrollBar)], Pages.Lists.Build),
        new(Family, "Graphs", GlyphKind.CardScope, "plot filter response spectrum waveform curve axis",
            "One graph window for every plot: grid, title and corner labels. Only the selected point is orange.", [], Pages.Graphs.Build),
    ];

    /// <summary>The page with <paramref name="address"/>, or null.</summary>
    public static Page? Find(string address) => All.FirstOrDefault(p => p.Address.Equals(address, StringComparison.OrdinalIgnoreCase));

    /// <summary>Its name in a web address, such as "tabs-and-lists".</summary>
    public string Address => Name.ToLowerInvariant().Replace(' ', '-');

    private int? _count;

    /// <summary>How many examples it has, or icons on the page of icons.</summary>
    public int Count => _count ??= Name == "Icons" ? Enum.GetValues<GlyphKind>().Length : IsFamily ? Build().OfType<Example>().Count() : 0;

    /// <summary>Whether it is a control family, not a guideline page.</summary>
    public bool IsFamily => Group == Family;

    /// <summary>Whether the search finds it.</summary>
    public bool Matches(string query) =>
        $"{Name} {Words} {string.Join(' ', Controls.Select(c => c.Name))}".Contains(query.Trim(), StringComparison.OrdinalIgnoreCase);
}
