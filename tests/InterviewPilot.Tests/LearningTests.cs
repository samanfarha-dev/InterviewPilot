using InterviewPilot.Application.Models;
using InterviewPilot.Infrastructure.Learning;
using InterviewPilot.Infrastructure.Services;
using InterviewPilot.Infrastructure.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace InterviewPilot.Tests;

public class LearningCatalogTests
{
    private static readonly JsonLearningCatalog Catalog = new();

    [Fact]
    public void All_six_courses_load_with_sixty_days_each()
    {
        Assert.Equal(new[] { "python", "system-design" }, Catalog.Plans.Select(p => p.Id));
        Assert.All(Catalog.Plans, p =>
        {
            Assert.Equal(60, p.Days.Count);
            Assert.Equal(Enumerable.Range(1, 60), p.Days.Select(d => d.Day));
            Assert.All(p.Days, d => Assert.True(d.Phase >= 0 && d.Phase < p.Phases.Count, $"{p.Id} day {d.Day} has a bad phase"));
            Assert.All(p.Days, d => Assert.False(string.IsNullOrWhiteSpace(d.Title + d.Learn + d.Practice)));
        });
    }

    [Fact]
    public void Python_course_keeps_the_full_lessons_from_the_plan()
    {
        var python = Catalog.GetPlan("python")!;

        Assert.All(python.Days, d => Assert.NotNull(d.Lesson));
        Assert.Contains("print()", python.Days[0].Lesson!.Parts.Select(p => p.Title).First(t => t.Contains("print")));
        Assert.Equal("Foundations", python.Phases[0].Name);
    }

    [Fact]
    public void Roadmap_tree_has_unique_ids_and_no_course_links()
    {
        var road = Catalog.Roadmap;
        var all = road.Pillars.Concat(road.Projects).SelectMany(Flatten).ToList();

        Assert.Equal("Senior .NET AI Engineer: skills and projects", road.Role);
        Assert.True(road.Projects.Count >= 5);
        Assert.StartsWith("Priority 1", road.Projects[0].Title);
        Assert.Equal(all.Count, all.Select(n => n.Id).Distinct().Count());
        Assert.All(all, n => Assert.Null(n.PlanId));
        Assert.False(road.Pillars.Any(p => p.Title.StartsWith("Frontend") || p.Title.StartsWith("Algorithms")));
    }

    [Fact]
    public void Languages_and_databases_are_split_into_specific_technologies()
    {
        var languages = Catalog.Roadmap.Pillars.Single(p => p.Title == "Programming languages");
        var databases = Catalog.Roadmap.Pillars.Single(p => p.Title.StartsWith("Databases"));

        Assert.Contains(languages.Children, c => c.Title.StartsWith("C#"));
        Assert.Contains(languages.Children, c => c.Title.StartsWith("Python"));
        foreach (var name in new[] { "SQL (the foundation)", "EF Core", "Dapper", "PostgreSQL", "SQL Server", "MongoDB", "SQLite" })
            Assert.True(databases.Children.Single(c => c.Title == name).Leaves().Count() >= 5, name);

        var postgres = databases.Children.Single(c => c.Title == "PostgreSQL");
        Assert.Contains(postgres.Leaves(), l => l.Title.Contains("pgvector"));
    }

    private static IEnumerable<RoadmapNode> Flatten(RoadmapNode n) => new[] { n }.Concat(n.Children.SelectMany(Flatten));
}

public class LearningProgressStoreTests
{
    [Fact]
    public async Task Progress_is_saved_and_survives_a_restart()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ip-progress-" + Guid.NewGuid().ToString("N"));
        try
        {
            var options = Options.Create(new StorageOptions { DataFolder = folder });
            var store = new JsonLearningProgressStore(options, NullLogger<JsonLearningProgressStore>.Instance);

            await store.SetDayDoneAsync("python", 1, true);
            await store.SetDayDoneAsync("python", 2, true);
            await store.SetDayDoneAsync("python", 2, false);
            await store.SetDayDoneAsync("aws", 5, true);
            await store.SetPlanReferencesAsync("python", ["book-a", "book-b", "book-a"]);
            await store.SetRoadmapItemDoneAsync("rag", true);
            await store.SetRoadmapItemsDoneAsync(["a", "b", "c"], true);
            await store.SetRoadmapItemsDoneAsync(["b"], false);

            var reloaded = new JsonLearningProgressStore(options, NullLogger<JsonLearningProgressStore>.Instance);
            Assert.Equal(new[] { 1 }, (await reloaded.GetDoneDaysAsync("python")).OrderBy(d => d));
            Assert.Equal(1, (await reloaded.GetDoneCountsAsync())["aws"]);
            Assert.Equal(new[] { "book-a", "book-b" }, await reloaded.GetPlanReferencesAsync("python"));
            Assert.Contains("rag", await reloaded.GetRoadmapDoneAsync());
            Assert.Equal(new[] { "a", "c", "rag" }, (await reloaded.GetRoadmapDoneAsync()).Order());
            Assert.Empty(await reloaded.GetDoneDaysAsync("system-design"));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }
}

public class LessonPromptTests
{
    [Fact]
    public void Attaching_references_gives_a_fresh_lesson()
    {
        var passage = new SourcePassage("book-1", "Python Crash Course", 12, "Lists are ordered collections.", 2.0);

        var general = ClaudeAnswerCoach.LessonCacheKey("Lists", "Learn Python, day 4", []);
        var fromBook = ClaudeAnswerCoach.LessonCacheKey("Lists", "Learn Python, day 4", [passage]);

        Assert.NotEqual(general, fromBook);
        Assert.StartsWith("lesson-lists-", general);
    }
}
