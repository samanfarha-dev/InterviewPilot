namespace InterviewPilot.Application.Models;

/// <summary>
/// A question from the question bank, with the key points a strong answer covers and the
/// model answer from the learner's prep guide (<paramref name="ReferenceAnswer"/>), which
/// explanations are based on.
/// </summary>
public sealed record BankQuestion(
    string Id,
    string Topic,
    string Level,
    string Text,
    IReadOnlyList<string> KeyPoints,
    string ReferenceAnswer = "");

/// <summary>A topic in the question bank, such as "C# and .NET".</summary>
public sealed record BankTopic(string Name, string Description, int QuestionCount);
