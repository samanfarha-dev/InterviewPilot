using InterviewPilot.Application.Models;

namespace InterviewPilot.Application.Interfaces;

/// <summary>
/// Answers the learner saved without submitting. One saved answer per question;
/// saving again replaces it. Kept on disk, so they survive restarts.
/// </summary>
public interface ISavedAnswerStore
{
    Task<SavedAnswer?> GetAsync(string questionId, CancellationToken cancellationToken = default);

    /// <summary>All saved answers, newest first.</summary>
    Task<IReadOnlyList<SavedAnswer>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<SavedAnswer> SaveAsync(string questionId, string topic, string question, string answer, CancellationToken cancellationToken = default);

    Task DeleteAsync(string questionId, CancellationToken cancellationToken = default);
}
