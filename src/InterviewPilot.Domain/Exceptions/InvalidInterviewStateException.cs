using InterviewPilot.Domain.Enums;

namespace InterviewPilot.Domain.Exceptions;

/// <summary>
/// Thrown when an operation is not allowed in the interview's current state,
/// for example submitting an answer when no question has been asked.
/// </summary>
public sealed class InvalidInterviewStateException : InvalidOperationException
{
    public InterviewStatus CurrentStatus { get; }
    public string Operation { get; }

    public InvalidInterviewStateException(string operation, InterviewStatus currentStatus)
        : base($"Cannot {operation} while the interview is in state '{currentStatus}'.")
    {
        Operation = operation;
        CurrentStatus = currentStatus;
    }
}
