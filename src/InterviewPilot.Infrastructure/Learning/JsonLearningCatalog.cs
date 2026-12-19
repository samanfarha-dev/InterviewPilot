using System.Text.Json;
using InterviewPilot.Application.Interfaces;
using InterviewPilot.Application.Models;

namespace InterviewPilot.Infrastructure.Learning;

/// <summary>
/// Loads the 60-day courses (Learning/Data/*.json) and the career roadmap (Learning/roadmap.json)
/// embedded in this assembly. Read-only after loading, so it's a thread-safe singleton.
/// To add a course, drop a new JSON file into Learning/Data.
/// </summary>
public sealed class JsonLearningCatalog : ILearningCatalog
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // Courses shown on the Learn page, in this order. The other course files (csharp-pro, azure, aws,
    // agentic-ai) stay in Learning/Data but are hidden for now: add an id here to bring one back.
    private static readonly string[] Shown = ["python", "system-design"];

    private readonly Dictionary<string, LearningPlan> _byId = new(StringComparer.OrdinalIgnoreCase);

    public JsonLearningCatalog()
    {
        var assembly = typeof(JsonLearningCatalog).Assembly;
        var plans = new List<LearningPlan>();
        CareerRoadmap? roadmap = null;

        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.Contains(".Learning.")))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            if (name.EndsWith(".Learning.roadmap.json"))
            {
                roadmap = JsonSerializer.Deserialize<CareerRoadmap>(stream, Json);
            }
            else if (name.Contains(".Learning.Data.") && name.EndsWith(".json"))
            {
                var plan = JsonSerializer.Deserialize<LearningPlan>(stream, Json);
                if (plan is not null && Shown.Contains(plan.Id, StringComparer.OrdinalIgnoreCase)) plans.Add(plan);
            }
        }

        Plans = plans
            .OrderBy(p => Array.FindIndex(Shown, id => id.Equals(p.Id, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        foreach (var p in Plans) _byId[p.Id] = p;
        Roadmap = roadmap ?? new CareerRoadmap();
    }

    public IReadOnlyList<LearningPlan> Plans { get; }
    public CareerRoadmap Roadmap { get; }
    public LearningPlan? GetPlan(string id) => _byId.GetValueOrDefault(id);
}
