using InterviewPilot.Application.Models;

namespace InterviewPilot.Application.Interfaces;

/// <summary>
/// Explains answers and topics in simple words. Implemented with the Claude API in Infrastructure.
/// </summary>
public interface IAnswerCoach
{
    /// <summary>Explains a question in five parts, based on the prep guide's model answer.</summary>
    /// <exception cref="AnswerCoachException">The coach isn't configured or the AI call failed.</exception>
    Task<AnswerExplanation> ExplainAsync(ExplanationRequest request, CancellationToken cancellationToken = default);

    /// <summary>Summarises a topic from passages of the learner's books.</summary>
    /// <exception cref="AnswerCoachException">The coach isn't configured or the AI call failed.</exception>
    Task<TopicSummary> SummarizeTopicAsync(string topic, IReadOnlyList<SourcePassage> passages, CancellationToken cancellationToken = default);

    /// <summary>
    /// Teaches one day's lesson of a course. With <paramref name="passages"/> from the learner's
    /// references, the lesson is based on them and cites pages; without, it uses general knowledge.
    /// </summary>
    /// <exception cref="AnswerCoachException">The coach isn't configured or the AI call failed.</exception>
    Task<TopicSummary> TeachLessonAsync(string topic, string courseContext, IReadOnlyList<SourcePassage> passages, CancellationToken cancellationToken = default);
}

/// <summary>A failure with a message that is safe and useful to show the learner.</summary>
public sealed class AnswerCoachException(string message, Exception? inner = null) : Exception(message, inner);
