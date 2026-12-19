using InterviewPilot.Domain.Entities;

namespace InterviewPilot.Application.Models;

/// <summary>What the candidate chooses on the setup screen.</summary>
public sealed record InterviewProfile(
    string Role,
    string Difficulty,
    IReadOnlyList<string> Topics,
    int PrimaryQuestionCount = 8,
    int MaxFollowUpsPerQuestion = 1)
{
    public InterviewSettings ToSettings() =>
        new(Role, Difficulty, Topics, PrimaryQuestionCount, MaxFollowUpsPerQuestion);
}
