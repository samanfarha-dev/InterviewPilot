using InterviewPilot.Application.Interfaces;
using InterviewPilot.Application.Models;
using InterviewPilot.Domain.Entities;

namespace InterviewPilot.Application.Services;

/// <summary>
/// Question-selection strategy:
/// 1. Spread questions evenly across the chosen topics (fewest asked first).
/// 2. When topics are tied, probe the weakest one (lowest average score so far).
/// 3. Within a topic, pick a random question that hasn't been asked yet.
/// </summary>
public sealed class BalancedTopicStrategy : IQuestionSelectionStrategy
{
    private readonly Random _random;

    /// <param name="random">Pass a seeded Random in tests for repeatable results.</param>
    public BalancedTopicStrategy(Random? random = null) => _random = random ?? Random.Shared;

    public BankQuestion? SelectNext(InterviewSession session, IQuestionBank bank)
    {
        var asked = session.AskedQuestionIds;
        var scores = session.AverageScoreByTopic;

        var candidates = session.Settings.Topics
            .Select(topic => new
            {
                Topic = topic,
                Remaining = bank.GetByTopic(topic).Where(q => !asked.Contains(q.Id)).ToList(),
                Asked = session.PrimaryQuestionsAskedIn(topic),
                // Unscored topics sort as "unknown" (mid-scale) so they aren't skipped.
                Score = scores.TryGetValue(topic, out var s) ? s : 5.0,
                TieBreak = _random.Next()
            })
            .Where(c => c.Remaining.Count > 0)
            .OrderBy(c => c.Asked)
            .ThenBy(c => c.Score)
            .ThenBy(c => c.TieBreak)
            .ToList();

        if (candidates.Count == 0) return null;

        var chosen = candidates[0].Remaining;
        return chosen[_random.Next(chosen.Count)];
    }
}
