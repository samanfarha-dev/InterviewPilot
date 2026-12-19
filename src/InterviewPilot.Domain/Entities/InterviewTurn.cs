using InterviewPilot.Domain.ValueObjects;

namespace InterviewPilot.Domain.Entities;

/// <summary>
/// One question-and-answer exchange. A turn is either a primary question
/// (from the question bank) or a follow-up that probes a primary question.
/// Only <see cref="InterviewSession"/> can create or change turns, so the
/// state machine rules cannot be bypassed.
/// </summary>
public sealed class InterviewTurn
{
    public Guid Id { get; }
    public int Number { get; }
    public string QuestionId { get; }
    public string Topic { get; }
    public string Level { get; }
    public string QuestionText { get; }
    public IReadOnlyList<string> KeyPoints { get; }

    /// <summary>For a follow-up: the primary turn it belongs to. Null for primary questions.</summary>
    public Guid? ParentTurnId { get; }
    public bool IsFollowUp => ParentTurnId is not null;

    public DateTime AskedAt { get; }
    public string? Answer { get; private set; }
    public DateTime? AnsweredAt { get; private set; }
    public AnswerEvaluation? Evaluation { get; private set; }

    public bool IsAnswered => Answer is not null;
    public bool IsEvaluated => Evaluation is not null;

    internal InterviewTurn(
        int number,
        string questionId,
        string topic,
        string level,
        string questionText,
        IReadOnlyList<string> keyPoints,
        Guid? parentTurnId,
        DateTime askedAt)
    {
        Id = Guid.NewGuid();
        Number = number;
        QuestionId = questionId;
        Topic = topic;
        Level = level;
        QuestionText = questionText;
        KeyPoints = keyPoints;
        ParentTurnId = parentTurnId;
        AskedAt = askedAt;
    }

    internal void RecordAnswer(string answer, DateTime answeredAt)
    {
        Answer = answer;
        AnsweredAt = answeredAt;
    }

    internal void RecordEvaluation(AnswerEvaluation evaluation) => Evaluation = evaluation;
}
