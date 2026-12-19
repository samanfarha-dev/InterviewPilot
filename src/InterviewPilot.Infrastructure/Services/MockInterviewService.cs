using System.Text.RegularExpressions;
using InterviewPilot.Application.Interfaces;
using InterviewPilot.Application.Models;
using InterviewPilot.Domain.ValueObjects;

namespace InterviewPilot.Infrastructure.Services;

/// <summary>
/// A free, offline evaluator for Phase 2. It scores an answer by checking
/// which of the question's key points it mentions, plus simple communication
/// checks (length and filler words). It's a rough stand-in: it can't judge
/// whether an explanation is actually correct. Phase 3 replaces it with
/// AzureOpenAIInterviewService behind the same interface, using the key
/// points as the grading rubric.
///
/// Scoring: up to 8 points for key-point coverage, 1 for a suitable length,
/// 1 for clean delivery (few filler words).
/// </summary>
public sealed partial class MockInterviewService : IInterviewService
{
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "and", "or", "of", "to", "in", "on", "for", "with", "by", "is", "are", "be",
        "it", "its", "as", "at", "from", "that", "this", "your", "you", "not", "no", "vs", "per", "one",
        "all", "each", "how", "what", "why", "when", "use", "using", "into", "out", "first", "only"
    };

    private static readonly string[] Fillers =
        ["um", "uh", "basically", "actually", "you know", "kind of", "sort of", "i mean", "like"];

    public const int MinWords = 35;
    public const int MaxWords = 260;

    public Task<AnswerEvaluation> EvaluateAnswerAsync(EvaluationRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var answer = request.Answer ?? string.Empty;
        var answerTokens = Tokenize(answer);
        var normalizedAnswer = " " + string.Join(' ', answerTokens) + " ";

        var covered = new List<string>();
        var missed = new List<string>();
        foreach (var point in request.KeyPoints)
        {
            if (IsCovered(point, normalizedAnswer, answerTokens)) covered.Add(point);
            else missed.Add(point);
        }

        var wordCount = answerTokens.Count;
        var fillerCount = CountFillers(normalizedAnswer);
        // Follow-ups target one or two points, so a shorter answer is fine there.
        var minWords = request.IsFollowUp ? MinWords / 2 : MinWords;

        double coverage = request.KeyPoints.Count == 0 ? 1.0 : (double)covered.Count / request.KeyPoints.Count;
        var lengthOk = wordCount >= minWords && wordCount <= MaxWords;
        var deliveryOk = wordCount > 0 && fillerCount <= Math.Max(1, wordCount / 40);

        var score = wordCount == 0 ? 0
            : (int)Math.Round(coverage * 8) + (lengthOk ? 1 : 0) + (deliveryOk ? 1 : 0);
        score = Math.Clamp(score, 0, 10);

        var strengths = new List<string>();
        if (covered.Count > 0) strengths.Add($"Covered: {string.Join(", ", covered)}.");
        if (lengthOk) strengths.Add("Good length for a spoken answer.");
        if (HasExample(normalizedAnswer)) strengths.Add("Used a concrete example.");

        var improvements = new List<string>();
        if (missed.Count > 0) improvements.Add($"Also mention: {string.Join(", ", missed)}.");
        if (wordCount < minWords) improvements.Add("Too short. Add how it works and one example from your project.");
        if (wordCount > MaxWords) improvements.Add("Too long. Aim for 60 to 90 seconds: definition, example, trade-off, then stop.");
        if (!deliveryOk) improvements.Add($"Cut filler words ({fillerCount} found, such as 'basically' or 'like').");
        if (!HasExample(normalizedAnswer) && !request.IsFollowUp)
            improvements.Add("Add a real scenario: 'In my last project we...'.");

        string? followUp = missed.Count == 0 ? null : BuildFollowUp(request, missed);

        return Task.FromResult(new AnswerEvaluation(score, covered, missed, strengths, improvements, followUp));
    }

    private static string BuildFollowUp(EvaluationRequest request, List<string> missed)
    {
        var topic = Shorten(request.Question);
        return missed.Count == 1
            ? $"You didn't mention \"{missed[0]}\". How does it fit into your answer to \"{topic}\"?"
            : $"Let's go deeper on \"{topic}\". What about \"{missed[0]}\" and \"{missed[1]}\"? Explain how they fit in, with an example.";
    }

    /// <summary>
    /// A key point counts as covered if the answer contains the whole phrase, or
    /// every significant word of it (matched on the first 5 letters, so
    /// "indexes" matches "index" and "caching" matches "cache").
    /// </summary>
    internal static bool IsCovered(string keyPoint, string normalizedAnswer, IReadOnlyCollection<string> answerTokens)
    {
        var pointTokens = Tokenize(keyPoint);
        if (pointTokens.Count == 0) return true;

        if (normalizedAnswer.Contains(" " + string.Join(' ', pointTokens) + " ", StringComparison.Ordinal))
            return true;

        var significant = pointTokens.Where(t => !StopWords.Contains(t)).ToList();
        if (significant.Count == 0) return false;

        return significant.All(p => answerTokens.Any(a => SameStem(a, p)));
    }

    private static bool SameStem(string a, string b)
    {
        if (a == b) return true;
        // Short tokens (like "sql", "jwt", "o(n)") must match exactly.
        if (a.Length < 4 || b.Length < 4) return false;
        var n = Math.Min(5, Math.Min(a.Length, b.Length));
        return a.AsSpan(0, n).SequenceEqual(b.AsSpan(0, n));
    }

    internal static List<string> Tokenize(string text) =>
        TokenPattern().Matches(text.ToLowerInvariant()).Select(m => m.Value.Trim('.')).Where(t => t.Length > 0).ToList();

    private static int CountFillers(string normalizedAnswer) =>
        Fillers.Sum(f => Regex.Matches(normalizedAnswer, $" {Regex.Escape(f)} ").Count);

    private static bool HasExample(string normalizedAnswer) =>
        ExamplePattern().IsMatch(normalizedAnswer);

    private static string Shorten(string text) => text.Length <= 70 ? text.TrimEnd('?', '.') : text[..67].TrimEnd() + "...";

    // Words, plus tokens like c#, .net, o(n), 401, x++ (dots inside are kept).
    [GeneratedRegex(@"[a-z0-9#+.()²]+")]
    private static partial Regex TokenPattern();

    [GeneratedRegex(@" (for example|for instance|e g|in my (last |current )?project|we used|we had|in production|i built|i used|scenario) ")]
    private static partial Regex ExamplePattern();
}
