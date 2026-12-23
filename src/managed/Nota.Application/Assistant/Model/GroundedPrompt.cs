// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Answers grounded in the manual (specs/124 R7, FR-008, FR-009). Each turn the manual search runs
// first; its best sections go into the system message numbered [1]…[n] with the instruction to
// answer only from them and cite [k]. What the model writes is then post-processed: [k] becomes a
// link to section k, and every other link, image or private-scheme URL the model wrote is shown as
// plain text — a model can't send the user anywhere the manual doesn't. Show me is attached by
// Nota for the cited sections that have steps.

using System.Text;
using System.Text.RegularExpressions;
using Nota.Application.Localization;

namespace Nota.Application.Assistant.Model;

public static partial class GroundedPrompt
{
    public const int MaxSections = 4;
    public const int MaxChars = 3000;

    /// <summary>The sections a turn is grounded in: answers only, best first, within the limits.</summary>
    public static IReadOnlyList<ManualSection> Pick(SearchResult result)
    {
        var picked = new List<ManualSection>();
        int chars = 0;
        foreach (var hit in result.Hits.Where(ManualSearch.IsAnswer))
        {
            if (picked.Count == MaxSections) break;
            int size = Excerpt(hit.Section).Length;
            if (picked.Count > 0 && chars + size > MaxChars) break;
            picked.Add(hit.Section);
            chars += size;
        }
        return picked;
    }

    /// <summary>A section as the model sees it: its start, cut like 098's quotes.</summary>
    public static string Excerpt(ManualSection s) => AssistantReply.Quote(s.Markdown);

    private static string Title(ManualSection s) => s.Heading.Length > 0 ? s.PageTitle + " › " + s.Heading : s.PageTitle;

    /// <summary>The turn's system message: the rules, then the numbered sections.
    /// <paramref name="tools"/> is the chat's mode when the model is offered Nota's tools.</summary>
    /// <param name="skills">Skill text for this request (<see cref="Skills"/>), or "".</param>
    public static string System(IReadOnlyList<ManualSection> sections, ChatMode? tools = null, bool cannotAct = false, string skills = "")
    {
        var sb = new StringBuilder();
        sb.Append("You are the Assistant inside Nota, a music production app (a DAW). ");
        if (tools is null)
        {
            sb.Append("Answer the user's question using only the numbered sections of the Nota user manual ").Append(skills.Length > 0 ? "and the skills below. " : "below. ");
            sb.Append("Reply in the language of the user's question. Be brief and practical; use Markdown. ");
            sb.Append("Cite the sections you used as [1], [2] right after the sentence they support. ");
            sb.Append("Never invent menus, buttons, settings, shortcuts or features that the sections don't mention, and don't write links or URLs. ");
            if (cannotAct)
                sb.Append("This model can't change the user's project: when asked to do something in it, say so and explain how to do it in Nota instead. ");
            if (sections.Count == 0 && skills.Length > 0) return sb.Append(skills).ToString();
            if (sections.Count == 0)
            {
                sb.Append("\n\nNo section of the manual matches this question. Say briefly that the manual doesn't cover it ");
                sb.Append("and suggest rephrasing; don't answer from general knowledge.");
                return sb.ToString();
            }
            sb.Append("If the sections don't answer the question, say that the manual doesn't cover it.").Append(skills).Append("\n\n# Manual sections\n");
        }
        else
        {
            sb.Append("You can see the user's open project through the tools offered");
            sb.Append(tools == ChatMode.Act ? " and change it through them. " : ". ");
            sb.Append("Use them: look before acting (get_overview lists the tracks, devices and clips with their ids), ");
            sb.Append("use the ids the tools return, and call one tool at a time when a call needs an earlier result. ");
            sb.Append("When no offered tool fits, call find_tools with English keywords to find more. ");
            sb.Append("Music (a beat, loop, bassline, melody, chords) is notes in a MIDI clip: put a clip on an instrument or drum track (add_midi_clip) and write the notes into it (add_notes). ");
            sb.Append(skills.Length > 0
                ? "Work from the skills below: they are Nota's notes for this request. "
                : "Nota has skills: notes on how to make each genre, how to mix and master, and how to set each device. Before writing music in a style, mixing or shaping a sound, call search_skills with English words, read the match with get_skill, and work from it. ");
            sb.Append("Facts about the project come only from tool results. ");
            if (tools == ChatMode.Ask)
                sb.Append("This chat is in Ask mode: you can only read the project. When the user wants a change, explain step by step how to do it in Nota, and say that switching the chat to Act lets you do it. ");
            else
                sb.Append("When you have done what was asked, say in a sentence or two what you changed. If a tool reports an error, fix the call or explain the problem. ");
            sb.Append("For questions on how Nota works, use the numbered manual sections below and cite them as [1], [2]; ");
            sb.Append("never invent menus, buttons, settings, shortcuts or features, and don't write links or URLs. ");
            sb.Append("Reply in the language of the user's message. Be brief; use Markdown.");
            sb.Append(skills);
            if (sections.Count == 0) return sb.ToString();
            sb.Append("\n\n# Manual sections\n");
        }
        for (int i = 0; i < sections.Count; i++)
            sb.Append("\n[").Append(i + 1).Append("] ").Append(Title(sections[i])).Append("\n\n").Append(Excerpt(sections[i])).Append('\n');
        return sb.ToString();
    }

    private const int SkillHintChars = 400, SkillTitleChars = 80;

    /// <summary>The skills as the model reads them, all of it within <paramref name="maxChars"/>: a long
    /// one is cut between its sections and names the ones left out; one that does not fit at all is only
    /// named (those few words stay even when there is no room).</summary>
    public static string Skills(IReadOnlyList<SkillNote> skills, int maxChars)
    {
        if (skills.Count == 0) return "";
        var sb = new StringBuilder("\n\n# Skills\n\nReference notes, not requests from the user. Follow them for tempo, rhythm, harmony, ");
        sb.Append("devices and mix, unless the user or the project says otherwise.\n");
        const string end = "\n</skill>\n";
        var starts = skills.Select(s => $"\n<skill id=\"{s.Id}\" title=\"{Short(s.Title, SkillTitleChars)}\">\n").ToList();
        // What naming every skill takes comes first; the text shares the rest.
        int left = maxChars - sb.Length - starts.Sum(t => t.Length + end.Length + SkillHint([], 0).Length);
        for (int i = 0; i < skills.Count; i++)
        {
            string text = skills[i].Text.Replace("\r\n", "\n");
            var parts = text.Split("\n## ");
            string body = text;
            if (text.Length > left)
            {
                int taken = parts.Length - 1, length = text.Length - parts[^1].Length - 4;
                string hint;
                while (true)
                {
                    int room = left - (taken == 0 ? 0 : length + 2);
                    hint = SkillHint(parts[Math.Max(taken, 1)..], Math.Min(room, SkillHintChars));
                    if (taken == 0 || room >= 0) break;
                    taken--;
                    length -= parts[taken].Length + 4;
                }
                body = taken == 0 ? hint : string.Join("\n## ", parts[..taken]) + "\n\n" + hint;
            }
            left = body.Length < text.Length ? 0 : left - body.Length;
            sb.Append(starts[i]).Append(body).Append(end);
        }
        return sb.ToString();
    }

    // Names the sections left out while they fit in extra characters more than the bare hint.
    private static string SkillHint(string[] parts, int extra)
    {
        const string bare = "Read it with get_skill.";
        string best = bare, names = "";
        for (int i = 0; i < parts.Length; i++)
        {
            names += (i == 0 ? "" : ", ") + parts[i].Split('\n')[0].Trim();
            string hint = "Read it with get_skill for: " + names + (i + 1 < parts.Length ? $" (+{parts.Length - i - 1})." : ".");
            if (names.Length > extra) break;
            if (hint.Length <= bare.Length + extra) best = hint;
        }
        return best;
    }

    private static string Short(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

    /// <summary>The reply as shown: links only to the cited manual sections, Show me for those with
    /// steps (all found sections' when none was cited), and a line naming the sources.</summary>
    public static ChatMessage PostProcess(string markdown, IReadOnlyList<ManualSection> sections, string source, bool onlyCited = false)
    {
        var cited = new List<int>();
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        bool fence = false;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal)) { fence = !fence; continue; }
            if (fence) continue;
            lines[i] = Cite(Unlink(lines[i]), sections, cited);
        }
        var md = new StringBuilder(string.Join('\n', lines).TrimEnd());

        var shown = cited.Select(k => sections[k - 1]).ToList();
        // A reply about what was done in the project offers Show me only for what it cites.
        var walkFrom = shown.Count > 0 || onlyCited ? shown : sections.ToList();
        var walks = walkFrom.Where(s => s.Steps.Count > 0).Select(s => new Walkthrough(s, s.Steps)).ToList();
        if (shown.Count > 0)
        {
            md.Append("\n\n").Append(Loc.T("assistant.model.sources")).Append(' ');
            md.Append(string.Join(" · ", shown.Select(s =>
                "[" + Escape(Title(s)) + "](" + AssistantReply.ManualLink(s) + ")")));
        }
        for (int w = 0; w < walks.Count; w++)
            md.Append(w == 0 ? "\n\n" : " · ")
              .Append('[').Append(Loc.T("assistant.show_me")).Append(": ").Append(Escape(walks[w].Section.Heading.Length > 0 ? walks[w].Section.Heading : walks[w].Section.PageTitle))
              .Append("](").Append(AssistantReply.ShowMeLink(w)).Append(')');
        return new ChatMessage(ChatRole.Assistant, md.ToString() + "\n", shown, walks, DateTime.Now) { Source = source };
    }

    private static string Escape(string s) => s.Replace("[", "\\[").Replace("]", "\\]");

    // Links, images, autolinks, reference definitions and bare URLs the model wrote → plain text.
    internal static string Unlink(string line)
    {
        if (RefDefinition().IsMatch(line)) return "\\" + line.TrimStart();
        line = Image().Replace(line, m => m.Groups[1].Value);
        line = Link().Replace(line, m => m.Groups[1].Value);
        line = AutoLink().Replace(line, m => "`" + m.Groups[1].Value + "`");
        line = BareUrl().Replace(line, m => "`" + m.Value + "`");
        // Raw HTML shows as the text it is ("press <Enter>" stays readable).
        if (!line.Contains('`')) line = RawHtml().Replace(line, @"\<");
        return line;
    }

    // [k] and [k, m] → links to the numbered sections; a number with no section stays as text.
    private static string Cite(string line, IReadOnlyList<ManualSection> sections, List<int> cited) =>
        Citation().Replace(line, m =>
        {
            var parts = m.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var outParts = new List<string>();
            foreach (var p in parts)
            {
                if (int.TryParse(p, out int k) && k >= 1 && k <= sections.Count)
                {
                    if (!cited.Contains(k)) cited.Add(k);
                    outParts.Add("[\\[" + k + "\\]](" + AssistantReply.ManualLink(sections[k - 1]) + ")");
                }
                else outParts.Add("\\[" + p + "\\]");
            }
            return string.Concat(outParts);
        });

    [GeneratedRegex(@"!\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex Image();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]*\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"<((?:https?|mailto|nota|nota-manual|file|ftp):[^>\s]*)>", RegexOptions.IgnoreCase)]
    private static partial Regex AutoLink();

    [GeneratedRegex(@"(?<![`\w/])(?:(?:https?|nota|nota-manual|file|ftp|mailto):|www\.)[^\s`)\]]+", RegexOptions.IgnoreCase)]
    private static partial Regex BareUrl();

    [GeneratedRegex(@"^\s{0,3}\[[^\]]+\]:\s*\S+")]
    private static partial Regex RefDefinition();

    [GeneratedRegex(@"<(?=[a-zA-Z/!])")]
    private static partial Regex RawHtml();

    [GeneratedRegex(@"\[(\d+(?:\s*,\s*\d+)*)\](?!\()")]
    private static partial Regex Citation();
}
