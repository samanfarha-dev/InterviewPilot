using InterviewPilot.Domain.Entities;

namespace InterviewPilot.Application.Services;

/// <summary>Summary shown at the end of an interview.</summary>
public sealed record InterviewReport(
    int QuestionsAnswered,
    double? AverageScore,
    IReadOnlyList<TopicScore> Topics,
    IReadOnlyList<string> PointsToRevise,
    string Readiness)
{
    public static InterviewReport From(InterviewSession session)
    {
        var evaluated = session.EvaluatedTurns.ToList();

        var topics = session.AverageScoreByTopic
            .Select(kv => new TopicScore(kv.Key, Math.Round(kv.Value, 1),
                evaluated.Count(t => t.Topic == kv.Key)))
            .OrderBy(t => t.Average)
            .ToList();

        // A point missed on a question but covered in its follow-up doesn't need revising.
        var covered = evaluated.SelectMany(t => t.Evaluation!.CoveredPoints)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var toRevise = evaluated.SelectMany(t => t.Evaluation!.MissedPoints)
            .Where(p => !covered.Contains(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(15)
            .ToList();

        var avg = session.AverageScore;
        var readiness = avg switch
        {
            null => "Not enough answers to judge yet.",
            >= 8 => "Interview ready. Keep practising out loud to stay sharp.",
            >= 6 => "Nearly there. Revise the weak topics below, then do another round.",
            >= 4 => "Getting there. Focus on the weakest topics and add real examples to your answers.",
            _ => "Early days. Read the model answers for these topics, then try again."
        };

        return new InterviewReport(evaluated.Count, avg is null ? null : Math.Round(avg.Value, 1),
            topics, toRevise, readiness);
    }
}

public sealed record TopicScore(string Topic, double Average, int Answers);
