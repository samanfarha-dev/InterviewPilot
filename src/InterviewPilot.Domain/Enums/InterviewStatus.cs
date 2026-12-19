namespace InterviewPilot.Domain.Enums;

/// <summary>
/// The states of the interview state machine.
///
///   NotStarted ──Start()──▶ ReadyForNextQuestion ──Ask()──▶ AwaitingAnswer
///        ▲                         │    ▲                        │
///        │                   Complete() │                 SubmitAnswer()
///        │                         ▼    │                        ▼
///        │                    Completed └──RecordEvaluation()── AwaitingEvaluation
///
///   Abandon() is allowed from any non-terminal state.
/// </summary>
public enum InterviewStatus
{
    NotStarted,
    ReadyForNextQuestion,
    AwaitingAnswer,
    AwaitingEvaluation,
    Completed,
    Abandoned
}
