using InterviewPilot.Application.Models;

namespace InterviewPilot.Application.Interfaces;

public interface IQuestionBank
{
    IReadOnlyList<BankTopic> Topics { get; }
    IReadOnlyList<BankQuestion> GetByTopic(string topic);
    BankQuestion? GetById(string id);
    int TotalQuestions { get; }

    /// <summary>The prep guide's jargon dictionary: term to plain meaning (case-insensitive).</summary>
    IReadOnlyDictionary<string, string> Glossary { get; }

    /// <summary>The bank question behind a turn, also for follow-ups (whose ids end in "-fu1", "-fu2"...).</summary>
    BankQuestion? FindForTurn(string questionId) =>
        GetById(questionId) ?? GetById(System.Text.RegularExpressions.Regex.Replace(questionId, @"-fu\d+$", ""));
}
