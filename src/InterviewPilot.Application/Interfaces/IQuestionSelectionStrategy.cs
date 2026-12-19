using InterviewPilot.Application.Models;
using InterviewPilot.Domain.Entities;

namespace InterviewPilot.Application.Interfaces;

/// <summary>Decides which bank question to ask next. Strategy pattern: swap it without touching the engine.</summary>
public interface IQuestionSelectionStrategy
{
    /// <returns>The next question, or null if every question in the chosen topics has been asked.</returns>
    BankQuestion? SelectNext(InterviewSession session, IQuestionBank bank);
}
