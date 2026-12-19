using InterviewPilot.Domain.Entities;
using InterviewPilot.Domain.ValueObjects;

namespace InterviewPilot.Application.Models;

/// <summary>What happens after an answer is submitted.</summary>
public sealed record TurnResult(
    InterviewTurn AnsweredTurn,
    AnswerEvaluation Evaluation,
    InterviewTurn? NextTurn,
    bool InterviewCompleted);
