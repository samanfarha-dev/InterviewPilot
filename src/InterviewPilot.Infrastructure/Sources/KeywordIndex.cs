using System.Text.RegularExpressions;

namespace InterviewPilot.Infrastructure.Sources;

/// <summary>A passage plus the book it came from, as the index stores it.</summary>
internal sealed record IndexedPassage(string BookId, string BookTitle, int Page, string Text);

/// <summary>
/// A small BM25 keyword search over book passages (the ranking method search engines
/// used before AI). It runs locally and instantly, so finding passages costs nothing.
/// Immutable: the library builds a new index when books change.
/// </summary>
internal sealed partial class KeywordIndex
{
    private const double K1 = 1.2;
    private const double B = 0.75;

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "and", "or", "but", "of", "to", "in", "on", "for", "with", "by", "at", "from", "as",
        "is", "are", "was", "were", "be", "been", "it", "its", "this", "that", "these", "those", "you", "your",
        "we", "our", "they", "their", "he", "she", "i", "me", "my", "not", "no", "do", "does", "did", "can",
        "will", "would", "should", "could", "has", "have", "had", "how", "what", "why", "when", "where", "which",
        "who", "vs", "versus", "explain", "difference", "between", "use", "used", "using", "tell", "about",
        "give", "example", "examples", "mean", "means", "into", "than", "then", "there", "so", "if", "also",
        "more", "most", "some", "any", "each", "other", "such", "only", "own", "same", "very", "just", "one"
    };

    private readonly IReadOnlyList<IndexedPassage> _passages;
    private readonly List<Dictionary<string, int>> _termCounts;
    private readonly int[] _lengths;
    private readonly Dictionary<string, int> _documentFrequency = new(StringComparer.Ordinal);
    private readonly double _averageLength;

    public static readonly KeywordIndex Empty = new([]);

    public KeywordIndex(IReadOnlyList<IndexedPassage> passages)
    {
        _passages = passages;
        _termCounts = new List<Dictionary<string, int>>(passages.Count);
        _lengths = new int[passages.Count];

        for (var i = 0; i < passages.Count; i++)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var token in Tokenize(passages[i].Text))
            {
                counts[token] = counts.GetValueOrDefault(token) + 1;
                _lengths[i]++;
            }
            _termCounts.Add(counts);
            foreach (var term in counts.Keys) _documentFrequency[term] = _documentFrequency.GetValueOrDefault(term) + 1;
        }

        _averageLength = passages.Count == 0 ? 0 : _lengths.Average();
    }

    public int Count => _passages.Count;

    /// <summary>
    /// The best-matching passages. A passage must match enough of the query's words to count,
    /// so a question the books don't cover returns nothing rather than random pages.
    /// When <paramref name="bookIds"/> has any ids, only passages from those books are returned.
    /// </summary>
    public IReadOnlyList<(IndexedPassage Passage, double Score)> Search(string query, int max, IReadOnlySet<string>? bookIds = null)
    {
        var onlyBooks = bookIds is { Count: > 0 } ? bookIds : null;
        var queryTerms = Tokenize(query).Distinct().Where(_documentFrequency.ContainsKey).ToList();
        if (queryTerms.Count == 0 || max <= 0) return [];

        var allQueryTerms = Tokenize(query).Distinct().Count();
        var minimumMatches = allQueryTerms <= 2 ? 1 : 2;

        var results = new List<(IndexedPassage, double)>();
        for (var i = 0; i < _passages.Count; i++)
        {
            if (onlyBooks is not null && !onlyBooks.Contains(_passages[i].BookId)) continue;

            double score = 0;
            var matched = 0;
            foreach (var term in queryTerms)
            {
                if (!_termCounts[i].TryGetValue(term, out var tf)) continue;
                matched++;
                var idf = Math.Log(1 + (_passages.Count - _documentFrequency[term] + 0.5) / (_documentFrequency[term] + 0.5));
                score += idf * tf * (K1 + 1) / (tf + K1 * (1 - B + B * _lengths[i] / _averageLength));
            }

            if (matched >= minimumMatches) results.Add((_passages[i], score));
        }

        return results.OrderByDescending(r => r.Item2).Take(max).ToList();
    }

    /// <summary>Lower-case words (keeping C#, .NET, async/await style tokens), without common words, lightly stemmed.</summary>
    internal static IEnumerable<string> Tokenize(string text)
    {
        foreach (Match m in TokenPattern().Matches(text.ToLowerInvariant()))
        {
            var token = m.Value.Trim('.', '-', '/');
            if (token.Length < 2 || StopWords.Contains(token)) continue;
            yield return Stem(token);
        }
    }

    /// <summary>Very light stemming so "queries", "query" and "querying" match.</summary>
    internal static string Stem(string token)
    {
        if (token.Length <= 4 || !char.IsLetter(token[^1])) return token;
        if (token.EndsWith("ies")) return token[..^3] + "y";
        if (token.EndsWith("ing") && token.Length > 6) return token[..^3];
        if (token.EndsWith("ed") && token.Length > 5) return token[..^2];
        if (token.EndsWith("es") && token.Length > 5 && "sxz".Contains(token[^3])) return token[..^2];
        if (token.EndsWith('s') && !token.EndsWith("ss")) return token[..^1];
        return token;
    }

    [GeneratedRegex(@"[a-z0-9][a-z0-9#+./-]*")]
    private static partial Regex TokenPattern();
}
