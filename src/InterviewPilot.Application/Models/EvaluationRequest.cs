namespace InterviewPilot.Application.Models;

/// <summary>Everything an evaluator needs to score one answer.</summary>
public sealed record EvaluationRequest(
    string Role,
    string Difficulty,
    string Topic,
    string Question,
    string Answer,
    IReadOnlyList<string> KeyPoints,
    bool IsFollowUp,
    IReadOnlyList<ConversationEntry> History);

/// <summary>One earlier question and answer, so an AI evaluator can see context.</summary>
public sealed record ConversationEntry(string Question, string Answer, int? Score);
