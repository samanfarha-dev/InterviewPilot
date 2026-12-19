namespace InterviewPilot.Application.Models;

/// <summary>A book (or notes file) the learner uploaded, to learn answers from.</summary>
public sealed record SourceBook(
    string Id,
    string Title,
    string FileName,
    int Pages,
    int Passages,
    long Characters,
    DateTime AddedAt);

/// <summary>
/// A short piece of text from an uploaded book that matches a question.
/// <paramref name="Page"/> is the PDF page number, or the part number for text files.
/// </summary>
public sealed record SourcePassage(
    string BookId,
    string BookTitle,
    int Page,
    string Text,
    double Score);

/// <summary>An answer the learner saved to come back to, instead of submitting it.</summary>
public sealed record SavedAnswer(
    string QuestionId,
    string Topic,
    string Question,
    string Answer,
    DateTime SavedAt);
