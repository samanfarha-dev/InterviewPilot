using InterviewPilot.Domain.Entities;
using InterviewPilot.Domain.ValueObjects;

namespace InterviewPilot.Application.Services;

/// <summary>
/// Decides whether to dig deeper with a follow-up or move on.
/// A follow-up is asked when the answer was incomplete (score below the
/// threshold), the evaluator suggested one, and the per-question limit
/// hasn't been reached.
/// </summary>
public sealed class FollowUpPolicy
{
    public int ScoreThreshold { get; }

    public FollowUpPolicy(int scoreThreshold = 7)
    {
        if (scoreThreshold is < 0 or > 10) throw new ArgumentOutOfRangeException(nameof(scoreThreshold));
        ScoreThreshold = scoreThreshold;
    }

    public bool ShouldAskFollowUp(InterviewSession session, AnswerEvaluation evaluation)
    {
        if (evaluation.FollowUpQuestion is null) return false;
        if (evaluation.Score >= ScoreThreshold) return false;

        var root = session.CurrentPrimaryTurn;
        return root is not null && session.FollowUpsFor(root.Id) < session.Settings.MaxFollowUpsPerQuestion;
    }
}
