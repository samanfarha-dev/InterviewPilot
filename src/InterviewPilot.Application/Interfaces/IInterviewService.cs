using InterviewPilot.Application.Models;
using InterviewPilot.Domain.ValueObjects;

namespace InterviewPilot.Application.Interfaces;

/// <summary>
/// The AI provider contract. Phase 2 uses MockInterviewService; Phase 3 adds
/// AzureOpenAIInterviewService behind this same interface, so the engine and
/// the Blazor page don't change.
///
/// Changed from Phase 1: questions now come from the question bank, so the AI
/// only has to evaluate answers (and suggest a follow-up). The evaluation is
/// structured (AnswerEvaluation) instead of a plain string.
/// </summary>
public interface IInterviewService
{
    Task<AnswerEvaluation> EvaluateAnswerAsync(
        EvaluationRequest request,
        CancellationToken cancellationToken = default);
}
