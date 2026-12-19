using InterviewPilot.Application.Models;

namespace InterviewPilot.Application.Interfaces;

/// <summary>The built-in 60-day courses and the career roadmap.</summary>
public interface ILearningCatalog
{
    IReadOnlyList<LearningPlan> Plans { get; }
    LearningPlan? GetPlan(string id);
    CareerRoadmap Roadmap { get; }
}
