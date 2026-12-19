namespace InterviewPilot.Domain.ValueObjects;

/// <summary>
/// The result of evaluating one answer. A record, so it is immutable and
/// compares by value. This is the same shape the Azure OpenAI evaluator will
/// return as structured JSON in Phase 3.
/// </summary>
public sealed record AnswerEvaluation
{
    public int Score { get; }
    public IReadOnlyList<string> CoveredPoints { get; }
    public IReadOnlyList<string> MissedPoints { get; }
    public IReadOnlyList<string> Strengths { get; }
    public IReadOnlyList<string> Improvements { get; }
    public string? FollowUpQuestion { get; }

    public AnswerEvaluation(
        int score,
        IReadOnlyList<string>? coveredPoints = null,
        IReadOnlyList<string>? missedPoints = null,
        IReadOnlyList<string>? strengths = null,
        IReadOnlyList<string>? improvements = null,
        string? followUpQuestion = null)
    {
        if (score is < 0 or > 10)
            throw new ArgumentOutOfRangeException(nameof(score), score, "Score must be between 0 and 10.");

        Score = score;
        CoveredPoints = coveredPoints ?? [];
        MissedPoints = missedPoints ?? [];
        Strengths = strengths ?? [];
        Improvements = improvements ?? [];
        FollowUpQuestion = string.IsNullOrWhiteSpace(followUpQuestion) ? null : followUpQuestion.Trim();
    }
}
