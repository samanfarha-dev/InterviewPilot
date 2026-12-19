using System.Text.Json;
using InterviewPilot.Application.Interfaces;
using InterviewPilot.Application.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InterviewPilot.Infrastructure.Storage;

/// <summary>
/// Saved answers in one JSON file (DataFolder/saved-answers.json). Writes go to a temp
/// file first and are then moved into place, so a crash never leaves a half-written file.
/// Singleton, guarded by a lock.
/// </summary>
public sealed class JsonSavedAnswerStore : ISavedAnswerStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly string _path;
    private readonly ILogger<JsonSavedAnswerStore> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private Dictionary<string, SavedAnswer>? _answers;

    public JsonSavedAnswerStore(IOptions<StorageOptions> options, ILogger<JsonSavedAnswerStore> logger)
    {
        _path = Path.Combine(options.Value.ResolveDataFolder(), "saved-answers.json");
        _logger = logger;
    }

    public async Task<SavedAnswer?> GetAsync(string questionId, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            return (await LoadAsync(cancellationToken)).GetValueOrDefault(questionId);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<IReadOnlyList<SavedAnswer>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            return (await LoadAsync(cancellationToken)).Values.OrderByDescending(a => a.SavedAt).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<SavedAnswer> SaveAsync(string questionId, string topic, string question, string answer, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(questionId)) throw new ArgumentException("A question id is required.", nameof(questionId));
        if (string.IsNullOrWhiteSpace(answer)) throw new ArgumentException("There is nothing to save yet.", nameof(answer));

        var saved = new SavedAnswer(questionId, topic, question, answer.Trim(), DateTime.UtcNow);

        await _lock.WaitAsync(cancellationToken);
        try
        {
            var answers = await LoadAsync(cancellationToken);
            answers[questionId] = saved;
            await WriteAsync(answers, cancellationToken);
            return saved;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task DeleteAsync(string questionId, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var answers = await LoadAsync(cancellationToken);
            if (answers.Remove(questionId)) await WriteAsync(answers, cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Called under the lock.</summary>
    private async Task<Dictionary<string, SavedAnswer>> LoadAsync(CancellationToken cancellationToken)
    {
        if (_answers is not null) return _answers;

        _answers = new Dictionary<string, SavedAnswer>(StringComparer.Ordinal);
        if (!File.Exists(_path)) return _answers;

        try
        {
            var list = JsonSerializer.Deserialize<List<SavedAnswer>>(await File.ReadAllTextAsync(_path, cancellationToken), Json) ?? [];
            foreach (var a in list) _answers[a.QuestionId] = a;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            // Keep the unreadable file for the learner to recover, and start fresh.
            _logger.LogWarning(ex, "Couldn't read saved answers from {Path}", _path);
            File.Copy(_path, _path + ".broken-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss"), overwrite: true);
        }

        return _answers;
    }

    private async Task WriteAsync(Dictionary<string, SavedAnswer> answers, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".tmp";
        await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(answers.Values.ToList(), Json), cancellationToken);
        File.Move(temp, _path, overwrite: true);
    }
}
