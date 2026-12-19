using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using InterviewPilot.Application.Interfaces;
using InterviewPilot.Application.Models;

namespace InterviewPilot.Infrastructure.QuestionBank;

/// <summary>
/// Loads the question bank from the JSON files embedded in this assembly
/// (QuestionBank/Data/*.json). Each question is stored compactly as
/// ["question text", "level", ["key point", ...], "model answer from the prep guide"]
/// and gets a stable id such as "c-and-net-012". The prep guide's jargon dictionary
/// is loaded from QuestionBank/Glossary/glossary.json.
///
/// Registered as a singleton: it's read-only after loading, so it's thread-safe.
/// </summary>
public sealed partial class JsonQuestionBank : IQuestionBank
{
    private readonly List<BankTopic> _topics = [];
    private readonly Dictionary<string, List<BankQuestion>> _byTopic = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BankQuestion> _byId = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, string> _glossary = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<BankTopic> Topics => _topics;
    public IReadOnlyDictionary<string, string> Glossary => _glossary;
    public int TotalQuestions => _byId.Count;

    public JsonQuestionBank() : this(LoadEmbeddedJson())
    {
        LoadGlossary();
    }

    /// <summary>
    /// Build from raw JSON documents (used by tests). Internal on purpose: the DI container
    /// picks the public constructor with the most parameters it can resolve, and it resolves
    /// any IEnumerable&lt;T&gt; as an empty list, which would give an empty bank.
    /// </summary>
    internal JsonQuestionBank(IEnumerable<string> jsonDocuments)
    {
        foreach (var json in jsonDocuments) Load(json);
        if (_byId.Count == 0) throw new InvalidOperationException("The question bank is empty.");
    }

    public IReadOnlyList<BankQuestion> GetByTopic(string topic) =>
        _byTopic.TryGetValue(topic, out var list) ? list : [];

    public BankQuestion? GetById(string id) => _byId.GetValueOrDefault(id);

    private void Load(string json)
    {
        using var doc = JsonDocument.Parse(json);
        foreach (var topicEl in doc.RootElement.GetProperty("topics").EnumerateArray())
        {
            var name = topicEl.GetProperty("name").GetString()!;
            var description = topicEl.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "";
            var slug = Slug(name);

            if (!_byTopic.TryGetValue(name, out var list))
            {
                list = [];
                _byTopic[name] = list;
            }

            foreach (var q in topicEl.GetProperty("questions").EnumerateArray())
            {
                var text = q[0].GetString()!;
                var level = q[1].GetString()!;
                var keyPoints = q[2].EnumerateArray().Select(k => k.GetString()!).ToList();
                var reference = q.GetArrayLength() > 3 ? q[3].GetString() ?? "" : "";

                var question = new BankQuestion($"{slug}-{list.Count + 1:000}", name, level, text, keyPoints, reference);
                if (!_byId.TryAdd(question.Id, question))
                    throw new InvalidOperationException($"Duplicate question id '{question.Id}'.");
                list.Add(question);
            }

            _topics.RemoveAll(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            _topics.Add(new BankTopic(name, description, list.Count));
        }
    }

    private void LoadGlossary()
    {
        var assembly = typeof(JsonQuestionBank).Assembly;
        var resource = assembly.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(".QuestionBank.Glossary.glossary.json"));
        if (resource is null) return;

        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var doc = JsonDocument.Parse(stream);
        foreach (var pair in doc.RootElement.GetProperty("terms").EnumerateArray())
            _glossary.TryAdd(pair[0].GetString()!, pair[1].GetString()!);
    }

    private static IEnumerable<string> LoadEmbeddedJson()
    {
        var assembly = typeof(JsonQuestionBank).Assembly;
        foreach (var resource in assembly.GetManifestResourceNames()
                     .Where(n => n.Contains(".QuestionBank.Data.") && n.EndsWith(".json"))
                     .Order(StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            yield return reader.ReadToEnd();
        }
    }

    private static string Slug(string name) => NonAlphanumeric().Replace(name.ToLowerInvariant(), "-").Trim('-');

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphanumeric();
}
