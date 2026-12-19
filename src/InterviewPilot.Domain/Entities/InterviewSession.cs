using InterviewPilot.Domain.Enums;
using InterviewPilot.Domain.Exceptions;
using InterviewPilot.Domain.ValueObjects;

namespace InterviewPilot.Domain.Entities;

/// <summary>
/// The interview aggregate root. Every change goes through a method that
/// checks the current <see cref="InterviewStatus"/>, so the interview can
/// never get into an invalid state (for example two unanswered questions).
/// </summary>
public sealed class InterviewSession
{
    private readonly List<InterviewTurn> _turns = [];
    private readonly Func<DateTime> _clock;

    public Guid Id { get; }
    public InterviewSettings Settings { get; }
    public InterviewStatus Status { get; private set; } = InterviewStatus.NotStarted;
    public DateTime CreatedAt { get; }
    public DateTime? StartedAt { get; private set; }
    public DateTime? EndedAt { get; private set; }

    public IReadOnlyList<InterviewTurn> Turns => _turns;

    /// <summary>The latest turn, or null before the first question.</summary>
    public InterviewTurn? CurrentTurn => _turns.Count == 0 ? null : _turns[^1];

    public int PrimaryQuestionsAsked => _turns.Count(t => !t.IsFollowUp);
    public bool HasReachedQuestionLimit => PrimaryQuestionsAsked >= Settings.PrimaryQuestionCount;
    public bool IsFinished => Status is InterviewStatus.Completed or InterviewStatus.Abandoned;

    /// <param name="clock">Injectable clock so tests can control time. Defaults to UTC now.</param>
    public InterviewSession(InterviewSettings settings, Func<DateTime>? clock = null)
    {
        Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _clock = clock ?? (() => DateTime.UtcNow);
        Id = Guid.NewGuid();
        CreatedAt = _clock();
    }

    // ---------- State transitions ----------

    public void Start()
    {
        EnsureStatus("start the interview", InterviewStatus.NotStarted);
        StartedAt = _clock();
        Status = InterviewStatus.ReadyForNextQuestion;
    }

    /// <summary>Asks a primary question from the question bank.</summary>
    public InterviewTurn AskQuestion(string questionId, string topic, string level, string questionText, IReadOnlyList<string> keyPoints)
    {
        EnsureStatus("ask a question", InterviewStatus.ReadyForNextQuestion);
        if (HasReachedQuestionLimit)
            throw new InvalidOperationException($"All {Settings.PrimaryQuestionCount} questions have been asked.");

        return AddTurn(questionId, topic, level, questionText, keyPoints, parentTurnId: null);
    }

    /// <summary>
    /// Asks a follow-up that probes the most recent primary question.
    /// Follow-ups don't count towards <see cref="InterviewSettings.PrimaryQuestionCount"/>.
    /// </summary>
    public InterviewTurn AskFollowUp(string questionText, IReadOnlyList<string> keyPoints)
    {
        EnsureStatus("ask a follow-up", InterviewStatus.ReadyForNextQuestion);

        var root = CurrentPrimaryTurn
            ?? throw new InvalidOperationException("A follow-up needs a primary question first.");
        if (FollowUpsFor(root.Id) >= Settings.MaxFollowUpsPerQuestion)
            throw new InvalidOperationException("The follow-up limit for this question has been reached.");

        return AddTurn($"{root.QuestionId}-fu{FollowUpsFor(root.Id) + 1}",
            root.Topic, root.Level, questionText, keyPoints, parentTurnId: root.Id);
    }

    public void SubmitAnswer(string answer)
    {
        EnsureStatus("submit an answer", InterviewStatus.AwaitingAnswer);
        if (string.IsNullOrWhiteSpace(answer))
            throw new ArgumentException("The answer cannot be empty.", nameof(answer));

        CurrentTurn!.RecordAnswer(answer.Trim(), _clock());
        Status = InterviewStatus.AwaitingEvaluation;
    }

    public void RecordEvaluation(AnswerEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        EnsureStatus("record an evaluation", InterviewStatus.AwaitingEvaluation);

        CurrentTurn!.RecordEvaluation(evaluation);
        Status = InterviewStatus.ReadyForNextQuestion;
    }

    /// <summary>
    /// Ends the interview normally. Allowed between questions, or while a
    /// question is waiting for an answer (the candidate chose to stop early;
    /// the unanswered question is kept but not scored).
    /// </summary>
    public void Complete()
    {
        EnsureStatus("complete the interview", InterviewStatus.ReadyForNextQuestion, InterviewStatus.AwaitingAnswer);
        EndedAt = _clock();
        Status = InterviewStatus.Completed;
    }

    public void Abandon()
    {
        if (IsFinished) throw new InvalidInterviewStateException("abandon the interview", Status);
        EndedAt = _clock();
        Status = InterviewStatus.Abandoned;
    }

    // ---------- Queries ----------

    /// <summary>The primary question the current conversation is about.</summary>
    public InterviewTurn? CurrentPrimaryTurn
    {
        get
        {
            var current = CurrentTurn;
            if (current is null) return null;
            return current.IsFollowUp ? _turns.First(t => t.Id == current.ParentTurnId) : current;
        }
    }

    public int FollowUpsFor(Guid primaryTurnId) => _turns.Count(t => t.ParentTurnId == primaryTurnId);

    public IReadOnlySet<string> AskedQuestionIds =>
        _turns.Where(t => !t.IsFollowUp).Select(t => t.QuestionId).ToHashSet();

    public IEnumerable<InterviewTurn> EvaluatedTurns => _turns.Where(t => t.IsEvaluated);

    public double? AverageScore
    {
        get
        {
            var scores = EvaluatedTurns.Select(t => t.Evaluation!.Score).ToList();
            return scores.Count == 0 ? null : scores.Average();
        }
    }

    /// <summary>Average score per topic, including follow-ups.</summary>
    public IReadOnlyDictionary<string, double> AverageScoreByTopic =>
        EvaluatedTurns
            .GroupBy(t => t.Topic)
            .ToDictionary(g => g.Key, g => g.Average(t => t.Evaluation!.Score));

    public int PrimaryQuestionsAskedIn(string topic) => _turns.Count(t => !t.IsFollowUp && t.Topic == topic);

    // ---------- Helpers ----------

    private InterviewTurn AddTurn(string questionId, string topic, string level, string text,
        IReadOnlyList<string> keyPoints, Guid? parentTurnId)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Question text is required.", nameof(text));

        var turn = new InterviewTurn(_turns.Count + 1, questionId, topic, level, text.Trim(),
            keyPoints ?? [], parentTurnId, _clock());
        _turns.Add(turn);
        Status = InterviewStatus.AwaitingAnswer;
        return turn;
    }

    private void EnsureStatus(string operation, params InterviewStatus[] allowed)
    {
        if (!allowed.Contains(Status)) throw new InvalidInterviewStateException(operation, Status);
    }
}
