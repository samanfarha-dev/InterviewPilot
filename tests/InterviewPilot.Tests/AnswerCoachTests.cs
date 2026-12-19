using System.Text.Json;
using InterviewPilot.Application.Interfaces;
using InterviewPilot.Application.Models;
using InterviewPilot.Infrastructure;
using InterviewPilot.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace InterviewPilot.Tests;

public class AnswerCoachTests
{
    private static ExplanationRequest Request(string reference = "A delegate holds a method.") =>
        new("c-and-net-012", "C#", "Core", "What is a delegate?", ["type-safe"], reference);

    [Fact]
    public void Explanation_schema_has_exactly_the_five_sections_plus_jargon()
    {
        var schema = JsonSerializer.Serialize(ClaudeAnswerCoach.ExplanationFormat.Schema);

        foreach (var field in new[] { "definition", "explanation", "realTimeScenario", "organizationUse", "codeExample", "codeLanguage", "jargon" })
            Assert.Contains(field, schema, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("deepDive", schema, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Summary_schema_lists_its_sections()
    {
        var schema = JsonSerializer.Serialize(ClaudeAnswerCoach.SummaryFormat.Schema);

        foreach (var field in new[] { "summary", "keyPoints", "realTimeScenario", "sources", "whatItSays", "notInBooks", "jargon" })
            Assert.Contains(field, schema, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Cached_explanation_is_served_without_calling_the_api()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ip-coach-" + Guid.NewGuid().ToString("N"));
        try
        {
            // An invalid key: if the coach called the API, it would throw.
            var coach = new ClaudeAnswerCoach(
                Options.Create(new AnthropicOptions { ApiKey = "sk-ant-invalid", CacheFolder = folder }),
                NullLogger<ClaudeAnswerCoach>.Instance);
            var request = Request();

            Directory.CreateDirectory(folder);
            var expected = new AnswerExplanation { Definition = "A delegate holds a method." };
            await File.WriteAllTextAsync(Path.Combine(folder, ClaudeAnswerCoach.CacheKey(request) + ".json"), JsonSerializer.Serialize(expected));

            var result = await coach.ExplainAsync(request);

            Assert.Equal("A delegate holds a method.", result.Definition);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Changing_the_guide_answer_gives_a_fresh_explanation()
    {
        Assert.NotEqual(ClaudeAnswerCoach.CacheKey(Request("Old answer")), ClaudeAnswerCoach.CacheKey(Request("New answer")));
    }

    [Fact]
    public async Task Summarising_with_no_book_passages_explains_why_without_calling_the_api()
    {
        var coach = new ClaudeAnswerCoach(Options.Create(new AnthropicOptions { ApiKey = "sk-ant-invalid" }), NullLogger<ClaudeAnswerCoach>.Instance);

        var ex = await Assert.ThrowsAsync<AnswerCoachException>(() => coach.SummarizeTopicAsync("generics", []));

        Assert.Contains("references", ex.Message);
    }

    [Fact]
    public void Container_resolves_the_coach()
    {
        using var provider = new ServiceCollection().AddLogging().AddInterviewPilot().BuildServiceProvider();
        Assert.IsType<ClaudeAnswerCoach>(provider.GetRequiredService<IAnswerCoach>());
    }
}
