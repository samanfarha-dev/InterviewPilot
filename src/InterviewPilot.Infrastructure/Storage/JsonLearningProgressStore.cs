using System.Text.Json;
using InterviewPilot.Application.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InterviewPilot.Infrastructure.Storage;

/// <summary>
/// Learning progress in one JSON file (DataFolder/learning-progress.json), written to a temp
/// file first and then moved into place. Singleton, guarded by a lock.
/// </summary>
public sealed class JsonLearningProgressStore : ILearningProgressStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly string _path;
    private readonly ILogger<JsonLearningProgressStore> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private ProgressFile? _data;

    public JsonLearningProgressStore(IOptions<StorageOptions> options, ILogger<JsonLearningProgressStore> logger)
    {
        _path = Path.Combine(options.Value.ResolveDataFolder(), "learning-progress.json");
        _logger = logger;
    }

    public Task<IReadOnlySet<int>> GetDoneDaysAsync(string planId, CancellationToken cancellationToken = default) =>
        ReadAsync(d => (IReadOnlySet<int>)(d.DoneDays.TryGetValue(planId, out var days) ? days.ToHashSet() : []), cancellationToken);

    public Task SetDayDoneAsync(string planId, int day, bool done, CancellationToken cancellationToken = default) =>
        WriteAsync(d =>
        {
            if (!d.DoneDays.TryGetValue(planId, out var days)) d.DoneDays[planId] = days = [];
            if (done) days.Add(day); else days.Remove(day);
        }, cancellationToken);

    public Task<IReadOnlyDictionary<string, int>> GetDoneCountsAsync(CancellationToken cancellationToken = default) =>
        ReadAsync(d => (IReadOnlyDictionary<string, int>)d.DoneDays.ToDictionary(kv => kv.Key, kv => kv.Value.Count), cancellationToken);

    public Task<IReadOnlyList<string>> GetPlanReferencesAsync(string planId, CancellationToken cancellationToken = default) =>
        ReadAsync(d => (IReadOnlyList<string>)(d.PlanReferences.TryGetValue(planId, out var ids) ? ids.ToList() : []), cancellationToken);

    public Task SetPlanReferencesAsync(string planId, IEnumerable<string> referenceIds, CancellationToken cancellationToken = default)
    {
        var ids = referenceIds.Distinct().ToList();
        return WriteAsync(d => d.PlanReferences[planId] = ids, cancellationToken);
    }

    public Task<IReadOnlySet<string>> GetRoadmapDoneAsync(CancellationToken cancellationToken = default) =>
        ReadAsync(d => (IReadOnlySet<string>)d.RoadmapDone.ToHashSet(), cancellationToken);

    public Task SetRoadmapItemDoneAsync(string itemId, bool done, CancellationToken cancellationToken = default) =>
        WriteAsync(d => { if (done) d.RoadmapDone.Add(itemId); else d.RoadmapDone.Remove(itemId); }, cancellationToken);

    public Task SetRoadmapItemsDoneAsync(IEnumerable<string> itemIds, bool done, CancellationToken cancellationToken = default)
    {
        var ids = itemIds.ToList();
        return WriteAsync(d =>
        {
            foreach (var id in ids) { if (done) d.RoadmapDone.Add(id); else d.RoadmapDone.Remove(id); }
        }, cancellationToken);
    }

    private async Task<T> ReadAsync<T>(Func<ProgressFile, T> read, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try { return read(await LoadAsync(cancellationToken)); }
        finally { _lock.Release(); }
    }

    private async Task WriteAsync(Action<ProgressFile> change, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var data = await LoadAsync(cancellationToken);
            change(data);
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temp = _path + ".tmp";
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(data, Json), cancellationToken);
            File.Move(temp, _path, overwrite: true);
        }
        finally { _lock.Release(); }
    }

    /// <summary>Called under the lock.</summary>
    private async Task<ProgressFile> LoadAsync(CancellationToken cancellationToken)
    {
        if (_data is not null) return _data;

        if (File.Exists(_path))
        {
            try
            {
                _data = JsonSerializer.Deserialize<ProgressFile>(await File.ReadAllTextAsync(_path, cancellationToken), Json);
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                _logger.LogWarning(ex, "Couldn't read learning progress from {Path}", _path);
                File.Copy(_path, _path + ".broken-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss"), overwrite: true);
            }
        }

        return _data ??= new ProgressFile();
    }

    /// <summary>What is saved to disk.</summary>
    internal sealed class ProgressFile
    {
        public Dictionary<string, SortedSet<int>> DoneDays { get; set; } = new(StringComparer.Ordinal);
        public Dictionary<string, List<string>> PlanReferences { get; set; } = new(StringComparer.Ordinal);
        public HashSet<string> RoadmapDone { get; set; } = new(StringComparer.Ordinal);
    }
}
