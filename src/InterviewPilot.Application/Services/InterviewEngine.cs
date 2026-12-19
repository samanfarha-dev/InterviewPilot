using InterviewPilot.Application.Interfaces;
using InterviewPilot.Application.Models;
using InterviewPilot.Domain.Entities;

namespace InterviewPilot.Application.Services;

/// <summary>
/// Orchestrates the interview: picks questions, sends answers to the
/// evaluator, decides on follow-ups and ends the interview. The engine is
/// stateless; the InterviewSession holds all state, so the engine can be
/// registered as scoped and later the session can be saved to a database.
/// </summary>
public sealed class InterviewEngine
{
    private readonly IQuestionBank _bank;
    private readonly IQuestionSelectionStrategy _strategy;
    private readonly IInterviewService _evaluator;
    private readonly FollowUpPolicy _followUpPolicy;

    public InterviewEngine(
        IQuestionBank bank,
        IQuestionSelectionStrategy strategy,
        IInterviewService evaluator,
        FollowUpPolicy followUpPolicy)
    {
        _bank = bank;
        _strategy = strategy;
        _evaluator = evaluator;
        _followUpPolicy = followUpPolicy;
    }

    /// <summary>Creates and starts an interview and asks the first question.</summary>
    public InterviewSession Start(InterviewProfile profile)
    {
        var unknown = profile.Topics.Where(t => _bank.GetByTopic(t).Count == 0).ToList();
        if (unknown.Count > 0)
            throw new ArgumentException($"No questions for topic(s): {string.Join(", ", unknown)}.", nameof(profile));

        var session = new InterviewSession(profile.ToSettings());
        session.Start();

        if (!TryAskNextPrimary(session))
            session.Complete();

        return session;
    }

    /// <summary>Evaluates the answer, then asks a follow-up, the next question, or completes.</summary>
    public async Task<TurnResult> SubmitAnswerAsync(
        InterviewSession session,
        string answer,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        session.SubmitAnswer(answer);
        var turn = session.CurrentTurn!;

        var request = new EvaluationRequest(
            session.Settings.Role,
            session.Settings.Difficulty,
            turn.Topic,
            turn.QuestionText,
            turn.Answer!,
            turn.KeyPoints,
            turn.IsFollowUp,
            session.Turns
                .Where(t => t.Id != turn.Id && t.IsAnswered)
                .Select(t => new ConversationEntry(t.QuestionText, t.Answer!, t.Evaluation?.Score))
                .ToList());

        var evaluation = await _evaluator.EvaluateAnswerAsync(request, cancellationToken);
        session.RecordEvaluation(evaluation);

        InterviewTurn? next = null;

        if (_followUpPolicy.ShouldAskFollowUp(session, evaluation))
        {
            // Probe the points that were missed; fall back to the original key points.
            var focus = evaluation.MissedPoints.Count > 0 ? evaluation.MissedPoints.Take(2).ToList() : turn.KeyPoints;
            next = session.AskFollowUp(evaluation.FollowUpQuestion!, focus);
        }
        else if (!session.HasReachedQuestionLimit && TryAskNextPrimary(session))
        {
            next = session.CurrentTurn;
        }
        else
        {
            session.Complete();
        }

        return new TurnResult(turn, evaluation, next, session.IsFinished);
    }

    /// <summary>The candidate chose to stop early.</summary>
    public void Finish(InterviewSession session) => session.Complete();

    private bool TryAskNextPrimary(InterviewSession session)
    {
        var question = _strategy.SelectNext(session, _bank);
        if (question is null) return false;

        session.AskQuestion(question.Id, question.Topic, question.Level, question.Text, question.KeyPoints);
        return true;
    }
}
