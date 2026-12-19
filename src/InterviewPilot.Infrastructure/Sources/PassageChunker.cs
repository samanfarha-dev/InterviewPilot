using System.Text.RegularExpressions;

namespace InterviewPilot.Infrastructure.Sources;

/// <summary>A searchable piece of a book page.</summary>
internal sealed record StoredPassage(int Page, string Text);

/// <summary>
/// Cuts pages into passages of about 1,200 characters, ending at a sentence where possible,
/// with a small overlap so an idea split across two passages is still found.
/// </summary>
internal static partial class PassageChunker
{
    public const int TargetSize = 1200;
    public const int Overlap = 150;

    public static IEnumerable<StoredPassage> Chunk(IEnumerable<ExtractedPage> pages)
    {
        foreach (var page in pages)
        {
            var text = Whitespace().Replace(page.Text, " ").Trim();
            var start = 0;

            while (start < text.Length)
            {
                var end = Math.Min(start + TargetSize, text.Length);
                if (end < text.Length)
                {
                    // Prefer to end at a full stop in the last third of the passage, else at a space.
                    var sentenceEnd = text.LastIndexOf(". ", end, end - start - TargetSize / 3 * 2, StringComparison.Ordinal);
                    var space = text.LastIndexOf(' ', end - 1, end - start);
                    end = sentenceEnd > start ? sentenceEnd + 1 : space > start ? space : end;
                }

                var passage = text[start..end].Trim();
                if (passage.Length >= 40) yield return new StoredPassage(page.Number, passage);

                if (end >= text.Length) break;
                var next = end - Overlap;
                var nextSpace = text.IndexOf(' ', Math.Max(next, start + 1));
                start = nextSpace > start && nextSpace < end ? nextSpace + 1 : end;
            }
        }
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
