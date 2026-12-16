// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A custom device's card drawn in the Card view (specs/127 T131, contracts/patch-format.md § card):
// controls placed freely on the card's body, on an 8 px grid. A control shows a parameter (knob,
// value bar, switch, segments, dropdown, number), a tap the device writes (meter, scope), a label, or
// is a section: a pressed-in frame with a title that groups what sits on it. The card keeps them as
// `card.controls` (positions in body pixels), next to the older `card.sections`, which list knobs
// per section with no positions: such a card is read as a free layout laid out in columns.

using System.Text.Json.Nodes;

namespace Nota.Application.Patches;

/// <summary>What a control on a card is.</summary>
public static class CardControlTypes
{
    public const string Knob = "knob", ValueBar = "slider", Switch = "switch", Segments = "segments", Menu = "menu",
        Number = "number", Label = "label", Section = "section", Meter = "meter", Scope = "scope";

    /// <summary>Every type, in the order the Card view lists them.</summary>
    public static readonly IReadOnlyList<string> All = [Knob, ValueBar, Switch, Segments, Menu, Number, Label, Section, Meter, Scope];

    /// <summary>Whether the control shows a parameter.</summary>
    public static bool ShowsParam(string type) => type is Knob or ValueBar or Switch or Segments or Menu or Number;

    /// <summary>Whether the control shows a tap.</summary>
    public static bool ShowsTap(string type) => type is Meter or Scope;

    /// <summary>Whether the control is resized by its width and height (the rest by size, or not at all).</summary>
    public static bool Resizable(string type) => type is Section or Scope or ValueBar or Meter or Label;

    /// <summary>The control that suits a parameter of this kind (number, toggle, choice).</summary>
    public static string For(string paramKind, int choices) => paramKind switch
    {
        "toggle" => Switch,
        "choice" => choices <= 4 ? Segments : Menu,
        _ => Knob,
    };
}

/// <summary>One control on a card. Positions and sizes are body pixels; <see cref="Size"/> is a
/// knob's diameter (24, 34, 36 or 44).</summary>
public sealed record CardControl(
    string Type, double X, double Y, double W = 0, double H = 0,
    string? Param = null, int Tap = 0, string Text = "", int Size = 36, bool ShowValue = true)
{
    /// <summary>The control's box on the card (what the Card view selects and moves).</summary>
    public (double W, double H) Extent => Type switch
    {
        CardControlTypes.Knob => (Math.Max(Size + 16, 52), Size + (ShowValue ? 30 : 18)),
        CardControlTypes.Switch => (W > 0 ? W : 48, 30),
        CardControlTypes.Segments => (W > 0 ? W : 132, 36),
        CardControlTypes.Menu => (W > 0 ? W : 112, 40),
        CardControlTypes.Number => (W > 0 ? W : 64, 40),
        _ => (W, H),
    };

    public JsonObject ToJson()
    {
        var o = new JsonObject { ["type"] = Type, ["x"] = X, ["y"] = Y };
        if (W > 0) o["w"] = W;
        if (H > 0) o["h"] = H;
        if (Param is not null) o["param"] = Param;
        if (CardControlTypes.ShowsTap(Type)) o["tap"] = Tap;
        if (Text.Length > 0) o[Type is CardControlTypes.Section ? "title" : Type is CardControlTypes.Label ? "text" : "label"] = Text;
        if (Type == CardControlTypes.Knob) o["size"] = Size;
        if (!ShowValue) o["showValue"] = false;
        return o;
    }

    public static CardControl? FromJson(JsonObject o)
    {
        string type = (string?)o["type"] ?? CardControlTypes.Knob;
        if (!CardControlTypes.All.Contains(type)) return null;
        double D(string k) => o[k] is JsonValue v && v.TryGetValue(out double d) ? d : 0;
        int size = o["size"] is JsonValue s && s.TryGetValue(out int si) ? si : 36;
        int tap = o["tap"] is JsonValue t && t.TryGetValue(out int ti) ? ti : 0;
        string text = (string?)o["title"] ?? (string?)o["text"] ?? (string?)o["label"] ?? "";
        bool show = o["showValue"] is not JsonValue sv || !sv.TryGetValue(out bool b) || b;
        return new CardControl(type, D("x"), D("y"), D("w"), D("h"), (string?)o["param"], tap, text, size, show);
    }
}

public static class FreeCard
{
    /// <summary>The card's body: 700 wide, the card height less its header.</summary>
    public const double Width = 700, Height = 238, Grid = 8;

    /// <summary>Whether the card is laid out freely (it has placed controls).</summary>
    public static bool IsFree(JsonNode? card) => card?["controls"] is JsonArray;

    /// <summary>The card's controls: its placed ones, or for a card of sections or none, a layout
    /// in columns of the parameters (<paramref name="paramsInOrder"/>: name, kind, choice count).</summary>
    public static List<CardControl> Read(JsonNode? card, IReadOnlyList<(string Name, string Kind, int Choices)> paramsInOrder)
    {
        if (card?["controls"] is JsonArray placed)   // empty too: a card cleared in the Card view stays empty
            return placed.OfType<JsonObject>().Select(CardControl.FromJson).OfType<CardControl>().ToList();
        return Arrange(CardSections.Read(card), paramsInOrder);
    }

    /// <summary>Sections side by side, each a column block of its parameters' controls; parameters no
    /// section names follow in a section of their own.</summary>
    public static List<CardControl> Arrange(IReadOnlyList<CustomCardSection>? sections, IReadOnlyList<(string Name, string Kind, int Choices)> ps)
    {
        var groups = new List<(string Title, List<(string Name, string Kind, int Choices)> Members)>();
        var placed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in sections ?? [])
            groups.Add((s.Title, s.Params.Select(n => ps.FirstOrDefault(p => p.Name == n)).Where(p => p.Name is not null && placed.Add(p.Name)).ToList()));
        var rest = ps.Where(p => !placed.Contains(p.Name)).ToList();
        if (rest.Count > 0) groups.Add((groups.Count > 0 ? "" : "", rest));

        var list = new List<CardControl>();
        double x = Grid;
        foreach (var (title, members) in groups)
        {
            int cols = Math.Clamp((int)Math.Ceiling(members.Count / 3.0), 1, 4);
            double w = Math.Max(cols * 64 + 16, 96);
            if (x + w > Width - Grid) w = Math.Max(Width - Grid - x, 64);
            if (w < 64) break;
            list.Add(new CardControl(CardControlTypes.Section, x, Grid, w, Height - 2 * Grid, Text: title));
            for (int i = 0; i < members.Count; i++)
            {
                var (name, kind, choices) = members[i];
                string type = CardControlTypes.For(kind, choices);
                double cx = x + 8 + i % cols * 64, cy = Grid + 22 + i / cols * 72;
                if (cy + 60 > Height) break;
                list.Add(new CardControl(type, Snap(cx), Snap(cy), Param: name, Size: 34));
            }
            x += w + Grid;
        }
        return list;
    }

    /// <summary>The card a patch carries for these controls: the previous card's other keys are
    /// kept; its sections give way to the placed controls.</summary>
    public static JsonObject Card(IEnumerable<CardControl> controls, JsonObject? previous = null)
    {
        var card = (JsonObject?)previous?.DeepClone() ?? new JsonObject();
        card.Remove("sections");
        card["controls"] = new JsonArray(controls.Select(c => (JsonNode)c.ToJson()).ToArray());
        return card;
    }

    /// <summary>The control moved to (x, y), kept on the card; one larger than the card sits at its
    /// top left.</summary>
    public static CardControl At(CardControl c, double x, double y)
    {
        var (w, h) = c.Extent;
        return c with
        {
            X = Math.Clamp(x, 0, Math.Max(0, Width - Math.Max(w, 8))),
            Y = Math.Clamp(y, 0, Math.Max(0, Height - Math.Max(h, 8))),
        };
    }

    /// <summary>The control at this size, no larger than the card.</summary>
    public static CardControl Sized(CardControl c, double w, double h) =>
        At(c with
        {
            W = Math.Clamp(w, 8, Width),
            H = CardControlTypes.Resizable(c.Type) ? Math.Clamp(h, 8, Height) : c.H,
        }, c.X, c.Y);

    /// <summary>A value on the card's grid.</summary>
    public static double Snap(double v) => Math.Round(v / Grid) * Grid;
}
