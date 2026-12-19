namespace InterviewPilot.Application.Interfaces;

/// <summary>
/// The learner's progress: finished days per course, which references each course uses,
/// and finished roadmap items. Kept on disk, so it survives restarts.
/// </summary>
public interface ILearningProgressStore
{
    Task<IReadOnlySet<int>> GetDoneDaysAsync(string planId, CancellationToken cancellationToken = default);
    Task SetDayDoneAsync(string planId, int day, bool done, CancellationToken cancellationToken = default);

    /// <summary>Finished-day count per course id.</summary>
    Task<IReadOnlyDictionary<string, int>> GetDoneCountsAsync(CancellationToken cancellationToken = default);

    /// <summary>The ids of the uploaded references attached to a course.</summary>
    Task<IReadOnlyList<string>> GetPlanReferencesAsync(string planId, CancellationToken cancellationToken = default);
    Task SetPlanReferencesAsync(string planId, IEnumerable<string> referenceIds, CancellationToken cancellationToken = default);

    Task<IReadOnlySet<string>> GetRoadmapDoneAsync(CancellationToken cancellationToken = default);
    Task SetRoadmapItemDoneAsync(string itemId, bool done, CancellationToken cancellationToken = default);

    /// <summary>Ticks or unticks many roadmap items in one save, for example a whole branch.</summary>
    Task SetRoadmapItemsDoneAsync(IEnumerable<string> itemIds, bool done, CancellationToken cancellationToken = default);
}
