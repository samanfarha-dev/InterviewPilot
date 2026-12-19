using System.Text.RegularExpressions;
using InterviewPilot.Application.Models;

namespace InterviewPilot.Application.Services;

/// <summary>A piece of text: plain (<see cref="Term"/> is null) or a jargon term.</summary>
public sealed record TextSegment(string Text, JargonTerm? Term);

/// <summary>
/// Splits text into plain parts and jargon terms so the page can show each term in red
/// with its meaning on hover. Matching ignores case, only matches whole words, and also
/// matches simple plurals ("delegates" for "delegate"). Longer terms win, so
/// "dependency injection" is matched before "dependency".
/// </summary>
public static class JargonHighlighter
{
    public static IReadOnlyList<TextSegment> Split(string? text, IReadOnlyList<JargonTerm>? terms)
    {
        if (string.IsNullOrEmpty(text)) return [];

        var lookup = new Dictionary<string, JargonTerm>(StringComparer.OrdinalIgnoreCase);
        foreach (var term in terms ?? [])
        {
            var name = term.Term?.Trim();
            if (!string.IsNullOrEmpty(name)) lookup.TryAdd(name, term);
        }
        if (lookup.Count == 0) return [new TextSegment(text, null)];

        var alternatives = string.Join("|", lookup.Keys.OrderByDescending(k => k.Length).Select(Regex.Escape));
        var pattern = new Regex($@"(?<![\w])(?:{alternatives})(?:e?s)?(?![\w])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

        var segments = new List<TextSegment>();
        var last = 0;

        foreach (Match match in pattern.Matches(text))
        {
            var term = Resolve(match.Value, lookup);
            if (term is null) continue;

            if (match.Index > last) segments.Add(new TextSegment(text[last..match.Index], null));
            segments.Add(new TextSegment(match.Value, term));
            last = match.Index + match.Length;
        }

        if (last < text.Length) segments.Add(new TextSegment(text[last..], null));
        return segments;
    }

    /// <summary>
    /// The terms to highlight, with the prep guide's own meaning used wherever the guide's
    /// glossary has the term, so meanings match the guide's simple wording.
    /// </summary>
    public static IReadOnlyList<JargonTerm> WithGlossary(IEnumerable<JargonTerm>? terms, IReadOnlyDictionary<string, string>? glossary)
    {
        var result = new List<JargonTerm>();
        foreach (var t in terms ?? [])
        {
            if (string.IsNullOrWhiteSpace(t.Term)) continue;
            var meaning = glossary is not null && glossary.TryGetValue(t.Term.Trim(), out var g) ? g : t.Meaning;
            result.Add(new JargonTerm { Term = t.Term.Trim(), Meaning = meaning });
        }
        return result;
    }

    private static JargonTerm? Resolve(string matched, Dictionary<string, JargonTerm> lookup)
    {
        if (lookup.TryGetValue(matched, out var exact)) return exact;
        if (matched.Length > 1 && lookup.TryGetValue(matched[..^1], out var plural)) return plural;        // delegates
        if (matched.Length > 2 && lookup.TryGetValue(matched[..^2], out var pluralEs)) return pluralEs;    // classes
        return null;
    }
}
