using InterviewPilot.Application.Models;

namespace InterviewPilot.Application.Interfaces;

/// <summary>
/// The learner's uploaded books. Text is extracted once on upload and searched
/// locally, so finding passages for a question costs nothing.
/// </summary>
public interface ISourceLibrary
{
    /// <summary>File types that can be uploaded, such as ".pdf".</summary>
    IReadOnlyList<string> SupportedExtensions { get; }

    /// <summary>Raised after a book is added or deleted.</summary>
    event Action? Changed;

    Task<IReadOnlyList<SourceBook>> GetBooksAsync(CancellationToken cancellationToken = default);

    /// <exception cref="SourceLibraryException">The file type isn't supported, it has no readable text, or it was already added.</exception>
    Task<SourceBook> AddBookAsync(string fileName, Stream content, CancellationToken cancellationToken = default);

    Task DeleteBookAsync(string bookId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The passages that best match the query, best first. Empty if no book covers it.
    /// When <paramref name="bookIds"/> has any ids, only those books are searched.
    /// </summary>
    Task<IReadOnlyList<SourcePassage>> SearchAsync(string query, int maxPassages = 6,
        IReadOnlyCollection<string>? bookIds = null, CancellationToken cancellationToken = default);
}

/// <summary>A failure with a message that is safe to show the learner.</summary>
public sealed class SourceLibraryException(string message, Exception? inner = null) : Exception(message, inner);
