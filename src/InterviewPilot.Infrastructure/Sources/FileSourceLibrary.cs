using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using InterviewPilot.Application.Interfaces;
using InterviewPilot.Application.Models;
using InterviewPilot.Infrastructure.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InterviewPilot.Infrastructure.Sources;

/// <summary>
/// Keeps uploaded books on disk (one JSON file of extracted passages per book, in
/// DataFolder/books) and searches them in memory. Only the extracted text is kept,
/// not the original file. Singleton: all state changes happen under a lock and the
/// search index is swapped in whole, so searches never see a half-built index.
/// </summary>
public sealed partial class FileSourceLibrary : ISourceLibrary
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private readonly string _folder;
    private readonly ILogger<FileSourceLibrary> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Dictionary<string, BookFile> _books = new(StringComparer.Ordinal);
    private KeywordIndex _index = KeywordIndex.Empty;
    private bool _loaded;

    public FileSourceLibrary(IOptions<StorageOptions> options, ILogger<FileSourceLibrary> logger)
    {
        _folder = Path.Combine(options.Value.ResolveDataFolder(), "books");
        _logger = logger;
    }

    public IReadOnlyList<string> SupportedExtensions => BookTextExtractor.SupportedExtensions;

    public event Action? Changed;

    public async Task<IReadOnlyList<SourceBook>> GetBooksAsync(CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync(cancellationToken);
        await _lock.WaitAsync(cancellationToken);
        try
        {
            return _books.Values.Select(b => b.Book).OrderByDescending(b => b.AddedAt).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<SourceBook> AddBookAsync(string fileName, Stream content, CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync(cancellationToken);

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.ToArray();

        // PDF parsing is CPU work: keep it off the request thread.
        var pages = await Task.Run(() => BookTextExtractor.Extract(fileName, bytes), cancellationToken);
        var passages = PassageChunker.Chunk(pages).ToList();
        var characters = passages.Sum(p => (long)p.Text.Length);

        if (characters < 200)
        {
            throw new SourceLibraryException(
                "No readable text was found. If this is a scanned PDF (pictures of pages), it needs OCR first. " +
                "Try a PDF where you can select the text, or a TXT copy.");
        }

        var title = TitleFrom(fileName);
        var id = $"{Slug(title)}-{Convert.ToHexString(SHA256.HashData(bytes))[..8].ToLowerInvariant()}";
        var book = new SourceBook(id, title, Path.GetFileName(fileName), pages.Count, passages.Count, characters, DateTime.UtcNow);

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_books.ContainsKey(id)) throw new SourceLibraryException($"\"{title}\" is already in your references.");

            var file = new BookFile(book, passages);
            Directory.CreateDirectory(_folder);
            var path = PathFor(id);
            var temp = path + ".tmp";
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(file, Json), cancellationToken);
            File.Move(temp, path, overwrite: true);

            _books[id] = file;
            RebuildIndex();
        }
        finally
        {
            _lock.Release();
        }

        _logger.LogInformation("Added book {Title}: {Pages} pages, {Passages} passages", title, book.Pages, book.Passages);
        Changed?.Invoke();
        return book;
    }

    public async Task DeleteBookAsync(string bookId, CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync(cancellationToken);
        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (!_books.Remove(bookId)) return;
            var path = PathFor(bookId);
            if (File.Exists(path)) File.Delete(path);
            RebuildIndex();
        }
        finally
        {
            _lock.Release();
        }

        Changed?.Invoke();
    }

    public async Task<IReadOnlyList<SourcePassage>> SearchAsync(string query, int maxPassages = 6,
        IReadOnlyCollection<string>? bookIds = null, CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync(cancellationToken);
        var index = _index; // the reference is swapped whole, so this snapshot is always complete
        var onlyBooks = bookIds is { Count: > 0 } ? bookIds.ToHashSet(StringComparer.Ordinal) : null;

        return index.Search(query, maxPassages, onlyBooks)
            .Select(r => new SourcePassage(r.Passage.BookId, r.Passage.BookTitle, r.Passage.Page, r.Passage.Text, Math.Round(r.Score, 2)))
            .ToList();
    }

    private async Task EnsureLoadedAsync(CancellationToken cancellationToken)
    {
        if (_loaded) return;

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_loaded) return;

            if (Directory.Exists(_folder))
            {
                foreach (var path in Directory.EnumerateFiles(_folder, "*.json"))
                {
                    try
                    {
                        var file = JsonSerializer.Deserialize<BookFile>(await File.ReadAllTextAsync(path, cancellationToken), Json);
                        if (file is not null) _books[file.Book.Id] = file;
                    }
                    catch (Exception ex) when (ex is JsonException or IOException)
                    {
                        _logger.LogWarning(ex, "Skipping unreadable book file {Path}", path);
                    }
                }
            }

            RebuildIndex();
            _loaded = true;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Called under the lock.</summary>
    private void RebuildIndex()
    {
        var all = _books.Values
            .SelectMany(b => b.Passages.Select(p => new IndexedPassage(b.Book.Id, b.Book.Title, p.Page, p.Text)))
            .ToList();
        _index = new KeywordIndex(all);
    }

    private string PathFor(string id) => Path.Combine(_folder, id + ".json");

    internal static string TitleFrom(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        var cleaned = Separators().Replace(name, " ").Trim();
        return cleaned.Length == 0 ? "Untitled book" : cleaned;
    }

    private static string Slug(string title)
    {
        var slug = NonAlphanumeric().Replace(title.ToLowerInvariant(), "-").Trim('-');
        return slug.Length == 0 ? "book" : slug[..Math.Min(slug.Length, 40)].Trim('-');
    }

    [GeneratedRegex(@"[_\s]+")]
    private static partial Regex Separators();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphanumeric();

    /// <summary>What is saved to disk for one book.</summary>
    internal sealed record BookFile(SourceBook Book, List<StoredPassage> Passages);
}
