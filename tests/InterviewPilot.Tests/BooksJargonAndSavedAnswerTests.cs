using System.Text;
using InterviewPilot.Application.Interfaces;
using InterviewPilot.Application.Models;
using InterviewPilot.Application.Services;
using InterviewPilot.Infrastructure.Services;
using InterviewPilot.Infrastructure.Sources;
using InterviewPilot.Infrastructure.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace InterviewPilot.Tests;

public class JargonHighlighterTests
{
    private static readonly List<JargonTerm> Terms =
    [
        new() { Term = "dependency injection", Meaning = "A way to give a class the objects it needs." },
        new() { Term = "dependency", Meaning = "An object a class needs to work." },
        new() { Term = "API", Meaning = "A set of rules programs use to talk." },
        new() { Term = "class", Meaning = "A blueprint for objects." }
    ];

    [Fact]
    public void Longer_terms_win_and_every_mention_is_marked()
    {
        var segments = JargonHighlighter.Split("Dependency injection helps. Each dependency is passed in. Dependency injection again.", Terms);
        var jargon = segments.Where(s => s.Term is not null).ToList();

        Assert.Equal(3, jargon.Count);
        Assert.Equal("Dependency injection", jargon[0].Text);
        Assert.Equal("dependency", jargon[1].Term!.Term);
        Assert.Equal("dependency injection", jargon[2].Term!.Term);
    }

    [Fact]
    public void Plurals_match_but_parts_of_other_words_do_not()
    {
        var segments = JargonHighlighter.Split("Two APIs and three classes, but not classic or rapid.", Terms);
        var matched = segments.Where(s => s.Term is not null).Select(s => s.Text).ToList();

        Assert.Equal(new[] { "APIs", "classes" }, matched);
    }

    [Fact]
    public void Text_is_kept_exactly_when_joined_back()
    {
        const string text = "An API call.\n\nThen a class, then the API again.";
        var joined = string.Concat(JargonHighlighter.Split(text, Terms).Select(s => s.Text));

        Assert.Equal(text, joined);
    }

    [Fact]
    public void Prep_guide_glossary_meanings_replace_the_ai_meanings()
    {
        var glossary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["api"] = "Guide meaning of API." };

        var merged = JargonHighlighter.WithGlossary(Terms, glossary);

        Assert.Equal("Guide meaning of API.", merged.Single(t => t.Term == "API").Meaning);
        Assert.Equal("A blueprint for objects.", merged.Single(t => t.Term == "class").Meaning);
    }

    [Fact]
    public void No_terms_returns_the_text_as_one_plain_segment()
    {
        var segments = JargonHighlighter.Split("Plain text.", []);

        Assert.Single(segments);
        Assert.Null(segments[0].Term);
    }
}

public class SourceLibraryTests
{
    private const string Book = """
        Chapter 1. Dependency injection

        Dependency injection means a class receives the objects it needs instead of creating them.
        In ASP.NET Core the built-in container supports three lifetimes: transient, scoped and singleton.
        A scoped service is created once per HTTP request. A singleton lives for the whole application.

        Chapter 2. Garbage collection

        The garbage collector frees memory that is no longer used. Objects start in generation 0.
        Long-lived objects move to generation 2. Large objects go to the large object heap.
        """;

    private static FileSourceLibrary NewLibrary(string folder) =>
        new(Options.Create(new StorageOptions { DataFolder = folder }), NullLogger<FileSourceLibrary>.Instance);

    private static string TempFolder() => Path.Combine(Path.GetTempPath(), "ip-books-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Added_book_can_be_searched_and_survives_a_restart()
    {
        var folder = TempFolder();
        try
        {
            var library = NewLibrary(folder);
            var book = await library.AddBookAsync("dotnet_notes.txt", new MemoryStream(Encoding.UTF8.GetBytes(Book)));

            Assert.Equal("dotnet notes", book.Title);
            Assert.True(book.Passages >= 1);

            var results = await library.SearchAsync("What are the DI lifetimes scoped singleton transient?");
            Assert.NotEmpty(results);
            Assert.Contains("scoped", results[0].Text, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("dotnet notes", results[0].BookTitle);

            // A new instance (like restarting the app) loads the saved book from disk.
            var reloaded = NewLibrary(folder);
            Assert.Single(await reloaded.GetBooksAsync());
            Assert.NotEmpty(await reloaded.SearchAsync("garbage collector generation"));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Search_can_be_limited_to_the_selected_books()
    {
        var folder = TempFolder();
        try
        {
            var library = NewLibrary(folder);
            var dotnet = await library.AddBookAsync("dotnet notes.txt", new MemoryStream(Encoding.UTF8.GetBytes(Book)));
            var sql = await library.AddBookAsync("sql notes.txt", new MemoryStream(Encoding.UTF8.GetBytes(
                "A clustered index sorts the table rows by the key. A scoped lock and a singleton connection are not related to DI here. " +
                "The query optimizer reads statistics to choose an execution plan for every query it runs.")));

            var onlySql = await library.SearchAsync("scoped singleton", bookIds: [sql.Id]);
            var onlyDotnet = await library.SearchAsync("scoped singleton", bookIds: [dotnet.Id]);
            var all = await library.SearchAsync("scoped singleton");

            Assert.All(onlySql, p => Assert.Equal(sql.Id, p.BookId));
            Assert.All(onlyDotnet, p => Assert.Equal(dotnet.Id, p.BookId));
            Assert.NotEmpty(onlyDotnet);
            Assert.Contains(all, p => p.BookId == sql.Id);
            Assert.Contains(all, p => p.BookId == dotnet.Id);
            Assert.Empty(await library.SearchAsync("clustered index statistics", bookIds: [dotnet.Id]));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Unrelated_questions_find_nothing()
    {
        var folder = TempFolder();
        try
        {
            var library = NewLibrary(folder);
            await library.AddBookAsync("notes.txt", new MemoryStream(Encoding.UTF8.GetBytes(Book)));

            Assert.Empty(await library.SearchAsync("How do Kafka consumer groups rebalance partitions?"));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Deleting_a_book_removes_it_from_search()
    {
        var folder = TempFolder();
        try
        {
            var library = NewLibrary(folder);
            var book = await library.AddBookAsync("notes.md", new MemoryStream(Encoding.UTF8.GetBytes(Book)));
            var changes = 0;
            library.Changed += () => changes++;

            await library.DeleteBookAsync(book.Id);

            Assert.Empty(await library.GetBooksAsync());
            Assert.Empty(await library.SearchAsync("scoped singleton transient"));
            Assert.Equal(1, changes);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Same_file_twice_is_rejected()
    {
        var folder = TempFolder();
        try
        {
            var library = NewLibrary(folder);
            await library.AddBookAsync("notes.txt", new MemoryStream(Encoding.UTF8.GetBytes(Book)));

            await Assert.ThrowsAsync<SourceLibraryException>(() =>
                library.AddBookAsync("notes.txt", new MemoryStream(Encoding.UTF8.GetBytes(Book))));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData("slides.pptx")]
    [InlineData("tiny.txt")]
    public async Task Unsupported_or_empty_files_are_rejected_with_a_clear_message(string fileName)
    {
        var folder = TempFolder();
        try
        {
            var library = NewLibrary(folder);
            var ex = await Assert.ThrowsAsync<SourceLibraryException>(() =>
                library.AddBookAsync(fileName, new MemoryStream(Encoding.UTF8.GetBytes("too short"))));

            Assert.False(string.IsNullOrWhiteSpace(ex.Message));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Long_pages_are_cut_into_overlapping_passages()
    {
        var sentence = "Async code frees the thread while it waits for the database. ";
        var page = new ExtractedPage(7, string.Concat(Enumerable.Repeat(sentence, 60)));

        var passages = PassageChunker.Chunk([page]).ToList();

        Assert.True(passages.Count >= 3);
        Assert.All(passages, p =>
        {
            Assert.Equal(7, p.Page);
            Assert.True(p.Text.Length <= PassageChunker.TargetSize);
        });
    }

    [Theory]
    [InlineData("queries", "query")]
    [InlineData("classes", "class")]
    [InlineData("interfaces", "interface")]
    [InlineData("class", "class")]
    [InlineData("c#", "c#")]
    public void Stemming_matches_word_forms(string word, string expected)
    {
        Assert.Equal(expected, KeywordIndex.Stem(word));
    }
}

public class CoachBookPromptTests
{
    private static readonly SourcePassage Passage = new("book-1", "Pro C#", 42, "A string cannot be changed after it is created.", 3.2);

    [Fact]
    public void Book_excerpts_are_sent_with_title_and_page()
    {
        var text = ClaudeAnswerCoach.FormatBooks([Passage]);

        Assert.Contains("book=\"Pro C#\"", text);
        Assert.Contains("page=\"42\"", text);
        Assert.Contains("A string cannot be changed after it is created.", text);
    }

    [Fact]
    public void Summary_cache_key_ignores_case_and_spacing_but_not_the_pages()
    {
        var other = Passage with { Page = 43 };

        Assert.Equal(ClaudeAnswerCoach.SummaryCacheKey("String  Immutable", [Passage]), ClaudeAnswerCoach.SummaryCacheKey("string immutable", [Passage]));
        Assert.NotEqual(ClaudeAnswerCoach.SummaryCacheKey("string immutable", [Passage]), ClaudeAnswerCoach.SummaryCacheKey("string immutable", [other]));
    }
}

public class PrepGuideBankTests
{
    private static readonly InterviewPilot.Infrastructure.QuestionBank.JsonQuestionBank Bank = new();

    [Fact]
    public void Every_question_carries_its_model_answer_from_the_prep_guide()
    {
        var all = Bank.Topics.SelectMany(t => Bank.GetByTopic(t.Name)).ToList();

        Assert.All(all, q => Assert.False(string.IsNullOrWhiteSpace(q.ReferenceAnswer), $"{q.Id} has no model answer"));
        Assert.Contains("blueprint", Bank.GetById("c-and-net-001")!.ReferenceAnswer);
    }

    [Fact]
    public void Glossary_is_loaded_and_case_insensitive()
    {
        Assert.True(Bank.Glossary.Count > 100);
        Assert.True(Bank.Glossary.ContainsKey("IMMUTABLE"));
    }

    [Fact]
    public void Follow_up_turns_find_their_main_question()
    {
        IInterviewPilotBank bank = new(Bank);
        Assert.Same(Bank.GetById("c-and-net-001"), bank.Find("c-and-net-001-fu2"));
    }

    private readonly record struct IInterviewPilotBank(IQuestionBank Inner)
    {
        public BankQuestion? Find(string id) => Inner.FindForTurn(id);
    }
}

public class SavedAnswerStoreTests
{
    [Fact]
    public async Task Saved_answers_are_replaced_listed_deleted_and_survive_a_restart()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ip-saved-" + Guid.NewGuid().ToString("N"));
        try
        {
            var options = Options.Create(new StorageOptions { DataFolder = folder });
            var store = new JsonSavedAnswerStore(options, NullLogger<JsonSavedAnswerStore>.Instance);

            await store.SaveAsync("q1", "C#", "What is boxing?", "First try");
            await store.SaveAsync("q1", "C#", "What is boxing?", "  Better answer  ");
            await store.SaveAsync("q2", "SQL", "What is an index?", "A lookup structure");

            var reloaded = new JsonSavedAnswerStore(options, NullLogger<JsonSavedAnswerStore>.Instance);
            Assert.Equal("Better answer", (await reloaded.GetAsync("q1"))!.Answer);
            Assert.Equal(2, (await reloaded.GetAllAsync()).Count);

            await reloaded.DeleteAsync("q1");
            Assert.Null(await reloaded.GetAsync("q1"));
            Assert.Single(await reloaded.GetAllAsync());
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Empty_answers_cannot_be_saved()
    {
        var store = new JsonSavedAnswerStore(
            Options.Create(new StorageOptions { DataFolder = Path.Combine(Path.GetTempPath(), "ip-saved-" + Guid.NewGuid().ToString("N")) }),
            NullLogger<JsonSavedAnswerStore>.Instance);

        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveAsync("q1", "C#", "Q?", "   "));
    }
}
