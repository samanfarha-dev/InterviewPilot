namespace InterviewPilot.Domain.Entities;

/// <summary>
/// How an interview is configured. Immutable once the interview is created.
/// </summary>
public sealed record InterviewSettings
{
    public string Role { get; }
    public string Difficulty { get; }
    public IReadOnlyList<string> Topics { get; }
    public int PrimaryQuestionCount { get; }
    public int MaxFollowUpsPerQuestion { get; }

    public InterviewSettings(
        string role,
        string difficulty,
        IEnumerable<string> topics,
        int primaryQuestionCount = 8,
        int maxFollowUpsPerQuestion = 1)
    {
        if (string.IsNullOrWhiteSpace(role)) throw new ArgumentException("Role is required.", nameof(role));
        if (string.IsNullOrWhiteSpace(difficulty)) throw new ArgumentException("Difficulty is required.", nameof(difficulty));

        var topicList = topics?.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().ToList() ?? [];
        if (topicList.Count == 0) throw new ArgumentException("Choose at least one topic.", nameof(topics));
        if (primaryQuestionCount is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(primaryQuestionCount), "Between 1 and 100 questions.");
        if (maxFollowUpsPerQuestion is < 0 or > 5)
            throw new ArgumentOutOfRangeException(nameof(maxFollowUpsPerQuestion), "Between 0 and 5 follow-ups.");

        Role = role.Trim();
        Difficulty = difficulty.Trim();
        Topics = topicList;
        PrimaryQuestionCount = primaryQuestionCount;
        MaxFollowUpsPerQuestion = maxFollowUpsPerQuestion;
    }
}
