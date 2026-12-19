using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Helpers;
using Anthropic.Models.Beta.Messages;
using InterviewPilot.Application.Interfaces;
using InterviewPilot.Application.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InterviewPilot.Infrastructure.Services;

public sealed class AnthropicOptions
{
    public const string Section = "Anthropic";

    /// <summary>Optional. If empty, the SDK reads ANTHROPIC_API_KEY (or an `ant auth login` profile).</summary>
    public string? ApiKey { get; set; }

    public string Model { get; set; } = "claude-opus-5-5";

    /// <summary>Where generated explanations are saved, so each one is paid for once. Empty = %LocalAppData%/InterviewPilot/explanations.</summary>
    public string? CacheFolder { get; set; }
}

/// <summary>
/// Explains interview answers (from the prep guide's model answers) and summarises topics
/// (from the learner's books) with the Claude API, as structured JSON. Results are cached in
/// memory and on disk, so asking twice, or after a restart, doesn't call the API again.
/// Singleton: AnthropicClient is thread-safe and the caches are concurrent.
/// </summary>
public sealed class ClaudeAnswerCoach : IAnswerCoach
{
    private const string StyleRules = """
        Write in the simplest English possible, like a friendly study guide:
        - Short sentences: about 15 words or fewer. One idea per sentence.
        - Everyday words. Say "use" not "utilise", "start" not "instantiate".
        - Indian-English readers. No idioms, slang or jokes.
        - Do not write headings or labels inside a field; the app adds them.

        Jargon: list every technical word or acronym you use in any field in `jargon`, with
        `term` written exactly as it appears in your text and `meaning` as one simple sentence.
        The app shows these words in red and the meaning when the learner hovers over them.
        """;

    private const string ExplainSystemPrompt = $"""
        You are a patient interview coach helping a .NET full-stack developer prepare for a senior
        developer interview at an IT services company.

        You are given a question and the model answer from the learner's own prep guide.
        The prep guide is the source of truth:
        - Use its facts, its examples and its simple way of saying things. You may reuse its sentences.
        - Do not contradict it. Only add something when a section needs it and the guide doesn't cover it.
        - If the guide gives jargon meanings, reuse those meanings.

        Fill exactly these five parts:
        - `definition`: what it is, in one or two sentences.
        - `explanation`: how it works and why it matters, 3 to 6 short sentences.
        - `realTimeScenario`: where this shows up in a real running application (for example an
          e-commerce checkout, a banking app, an insurance claims system). Use the guide's scenario
          when it has one.
        - `organizationUse`: how teams use this day to day in a company project: in code, code reviews,
          testing, production support or client work. Practical, 2 to 5 short sentences or a short
          list written as sentences.
        - `codeExample`: use the guide's code if it has some. Otherwise write a short, correct, modern
          sample (C# 12 / .NET 8+, EF Core, ASP.NET Core, React with TypeScript, T-SQL, YAML) with brief
          comments, under about 30 lines. `codeLanguage` is a short lowercase name such as csharp, sql,
          tsx, json, yaml or bash. For questions with no code angle (behavioural, HR, project questions),
          set `codeLanguage` to "text" and give a short answer template the learner fills in.

        If a question depends on the learner's own experience (their project, their team, HR questions),
        say so in `definition` and keep the template generic. Do not invent facts about the learner.

        {StyleRules}
        """;

    private const string SummarySystemPrompt = $"""
        You are a patient tutor. The learner typed a topic and you are given excerpts from their own
        books that match it. Explain the topic from these excerpts.
        - Base everything on the excerpts. Rewrite in your own simple words; do not copy long sentences.
        - `summary`: the topic explained simply, 4 to 8 short sentences.
        - `keyPoints`: 3 to 6 main points to remember.
        - `realTimeScenario`: where this shows up in a real running application, 2 to 4 sentences.
        - `codeExample`: a short code sample if the topic has a code angle and the excerpts support it,
          with `codeLanguage` such as csharp or sql. Otherwise leave both empty.
        - `sources`: each excerpt you used: `book` (the title as given), `page` (the number as given),
          `whatItSays` (one simple sentence). Never give a page that is not in the excerpts.
        - `notInBooks`: if the excerpts don't really explain the topic, say so in one simple sentence
          and keep the other fields short. Otherwise leave it empty.

        {StyleRules}
        """;

    private const string LessonSystemPrompt = $"""
        You are a patient tutor teaching one day of a 60-day, one-hour-a-day course. You are given the
        day's topic, what the learner should learn and practise, and sometimes excerpts from the
        learner's own references (books, notes).
        - If excerpts are given, base the lesson on them first, rewrite them in simple words, and list
          each one you used in `sources` (`book` = the title as given, `page` = the number as given,
          `whatItSays` = one simple sentence). Never give a page that is not in the excerpts. If they
          don't really cover the topic, say so in one sentence in `notInBooks` and teach it anyway.
        - If no excerpts are given, teach from general knowledge; leave `sources` empty and `notInBooks` empty.
        - `summary`: the lesson explained simply, 5 to 10 short sentences, as if teaching face to face.
        - `keyPoints`: 3 to 6 things to remember after today.
        - `realTimeScenario`: where this is used in real work, 2 to 4 sentences.
        - `codeExample`: a short, correct example when the topic has a code angle, with `codeLanguage`
          such as python, csharp, sql, yaml or bash. Otherwise leave both empty.

        {StyleRules}
        """;

    // JSON schemas built once from the result classes' properties.
    internal static readonly Anthropic.Models.Messages.JsonOutputFormat ExplanationFormat =
        StructuredOutput.CreateJsonFormat<AnswerExplanation>();

    internal static readonly Anthropic.Models.Messages.JsonOutputFormat SummaryFormat =
        StructuredOutput.CreateJsonFormat<TopicSummary>();

    /// <summary>Changing the prompts changes this, so old cached results aren't reused.</summary>
    private const string PromptVersion = "v3";

    private const string MissingKeyMessage =
        "No Claude API key is set up yet. Get a key at platform.claude.com, then in a terminal in the InterviewPilot folder run: " +
        "dotnet user-secrets set \"Anthropic:ApiKey\" \"sk-ant-...\" --project src/InterviewPilot.Web   and restart the app.";

    private readonly AnthropicOptions _options;
    private readonly ILogger<ClaudeAnswerCoach> _logger;
    private readonly Lazy<AnthropicClient> _client;
    private readonly ConcurrentDictionary<string, Task> _inFlight = new();
    private readonly string _cacheFolder;

    public ClaudeAnswerCoach(IOptions<AnthropicOptions> options, ILogger<ClaudeAnswerCoach> logger)
    {
        _options = options.Value;
        _logger = logger;
        _client = new Lazy<AnthropicClient>(CreateClient);
        _cacheFolder = string.IsNullOrWhiteSpace(_options.CacheFolder)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InterviewPilot", "explanations")
            : _options.CacheFolder;
    }

    public Task<AnswerExplanation> ExplainAsync(ExplanationRequest request, CancellationToken cancellationToken = default)
    {
        var keyPoints = request.KeyPoints.Count == 0 ? "(none listed)" : string.Join("; ", request.KeyPoints);
        var reference = string.IsNullOrWhiteSpace(request.ReferenceAnswer) ? "(no model answer in the guide)" : request.ReferenceAnswer.Trim();
        var prompt = $"""
            Topic: {request.Topic}
            Level: {request.Level}
            Question: {request.Question}
            Key points the interviewer listens for: {keyPoints}

            <prep_guide_answer>
            {reference}
            </prep_guide_answer>
            """;

        return CachedAsync(CacheKey(request),
            () => GenerateAsync<AnswerExplanation>(ExplainSystemPrompt, prompt, ExplanationFormat), cancellationToken);
    }

    public Task<TopicSummary> SummarizeTopicAsync(string topic, IReadOnlyList<SourcePassage> passages, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(topic)) throw new ArgumentException("Type a topic first.", nameof(topic));
        if (passages.Count == 0) throw new AnswerCoachException("Your references don't mention this topic. Try other words, or add a reference that covers it.");

        var prompt = $"""
            Topic the learner wants explained: {topic.Trim()}

            {FormatBooks(passages)}
            """;

        return CachedAsync(SummaryCacheKey(topic, passages),
            () => GenerateAsync<TopicSummary>(SummarySystemPrompt, prompt, SummaryFormat), cancellationToken);
    }

    public Task<TopicSummary> TeachLessonAsync(string topic, string courseContext, IReadOnlyList<SourcePassage> passages, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(topic)) throw new ArgumentException("A lesson topic is required.", nameof(topic));

        var prompt = $"""
            Course and day: {courseContext.Trim()}
            Today's topic: {topic.Trim()}

            {(passages.Count > 0 ? FormatBooks(passages) : "No excerpts: teach from general knowledge.")}
            """;

        return CachedAsync(LessonCacheKey(topic, courseContext, passages),
            () => GenerateAsync<TopicSummary>(LessonSystemPrompt, prompt, SummaryFormat), cancellationToken);
    }

    /// <summary>Shares one API call between concurrent requests for the same result; serves the disk cache first.</summary>
    private async Task<T> CachedAsync<T>(string key, Func<Task<T>> generate, CancellationToken cancellationToken) where T : class
    {
        var task = (Task<T>)_inFlight.GetOrAdd(key, _ => LoadOrGenerateAsync(key, generate));
        try
        {
            return await task.WaitAsync(cancellationToken);
        }
        catch (Exception) when (task.IsFaulted || task.IsCanceled)
        {
            _inFlight.TryRemove(key, out _); // let the learner retry after a failure
            throw;
        }
    }

    private async Task<T> LoadOrGenerateAsync<T>(string key, Func<Task<T>> generate) where T : class
    {
        var path = Path.Combine(_cacheFolder, key + ".json");
        if (File.Exists(path))
        {
            try
            {
                var cached = JsonSerializer.Deserialize<T>(await File.ReadAllTextAsync(path));
                if (cached is not null) return cached;
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                _logger.LogWarning(ex, "Ignoring unreadable cached result {Path}", path);
            }
        }

        var result = await generate();

        try
        {
            Directory.CreateDirectory(_cacheFolder);
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Couldn't cache result to {Path}", path);
        }

        return result;
    }

    private async Task<T> GenerateAsync<T>(string system, string prompt, Anthropic.Models.Messages.JsonOutputFormat format) where T : class, new()
    {
        BetaMessage response;
        try
        {
            var parameters = new MessageCreateParams
            {
                Model = _options.Model,
                MaxTokens = 16000,
                System = system,
                OutputConfig = new BetaOutputConfig
                {
                    Effort = Effort.Medium,
                    Format = new BetaJsonOutputFormat { Schema = format.Schema },
                },
                Messages = [new BetaUserMessageParam { Content = prompt }],
            };

            // If a safety classifier declines, retry on the recommended fallback model in the same call.
            // Haiku has no server-side fallback, so only send it for the models that support it.
            if (SupportsServerFallback(_options.Model))
            {
                parameters = parameters with
                {
                    Betas = ["server-side-fallback-2026-07-01"],
                    Fallbacks = new Default(),
                };
            }

            response = await _client.Value.Beta.Messages.Create(parameters);
        }
        catch (AnthropicUnauthorizedException ex)
        {
            var noKey = string.IsNullOrWhiteSpace(_options.ApiKey)
                        && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY"));
            throw new AnswerCoachException(noKey ? MissingKeyMessage
                : "The Claude API key was rejected. Check the key in user-secrets (Anthropic:ApiKey) or ANTHROPIC_API_KEY.", ex);
        }
        catch (AnthropicRateLimitException ex)
        {
            throw new AnswerCoachException("Claude is rate-limiting requests right now. Wait a minute and try again.", ex);
        }
        catch (AnthropicApiException ex)
        {
            _logger.LogError(ex, "Claude API call failed");
            throw new AnswerCoachException($"The Claude API returned an error: {ex.Message}", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new AnswerCoachException("Couldn't reach the Claude API. Check your internet connection.", ex);
        }

        if (response.StopReason != "end_turn")
        {
            _logger.LogWarning("Response stopped early: {StopReason}", response.StopReason);
            throw new AnswerCoachException(response.StopReason == "refusal"
                ? "Claude declined to answer this one. Try rephrasing."
                : $"The answer was cut off ({response.StopReason}). Try again.");
        }

        var text = string.Concat(response.Content.Select(b => b.TryPickText(out var t) ? t.Text : ""));
        return StructuredOutput.Parse<T>(text)
               ?? throw new AnswerCoachException("Claude's reply couldn't be read. Try again.");
    }

    private AnthropicClient CreateClient()
    {
        try
        {
            return string.IsNullOrWhiteSpace(_options.ApiKey) ? new AnthropicClient() : new AnthropicClient { ApiKey = _options.ApiKey.Trim().Trim('"').Trim() };
        }
        catch (Exception ex)
        {
            throw new AnswerCoachException(MissingKeyMessage, ex);
        }
    }

    /// <summary>Models that support the server-side fallback beta.</summary>
    internal static bool SupportsServerFallback(string model) =>
        model is "claude-opus-5-5" or "claude-opus-5" or "claude-fable-5-2" or "claude-fable-5-1" or "claude-sonnet-5-5";

    /// <summary>Question id + a hash of the question, key points and model answer, so editing any of them gives a fresh explanation.</summary>
    internal static string CacheKey(ExplanationRequest r)
    {
        var hash = Hash(PromptVersion, r.Question, string.Join("|", r.KeyPoints), r.ReferenceAnswer);
        var safeId = string.Concat(r.QuestionId.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '-'));
        return $"{safeId}-{hash}";
    }

    /// <summary>The topic plus the book pages used, so adding or removing books gives a fresh summary.</summary>
    internal static string SummaryCacheKey(string topic, IReadOnlyList<SourcePassage> passages)
    {
        var normalized = string.Join(' ', topic.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var pages = string.Join("|", passages.Select(p => $"{p.BookId}:{p.Page}:{p.Text.Length}"));
        var safe = new string(normalized.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        return $"topic-{safe[..Math.Min(safe.Length, 40)]}-{Hash(PromptVersion, normalized, pages)}";
    }

    /// <summary>The lesson, its course context and any reference pages, so attaching references gives a fresh lesson.</summary>
    internal static string LessonCacheKey(string topic, string courseContext, IReadOnlyList<SourcePassage> passages)
    {
        var pages = string.Join("|", passages.Select(p => $"{p.BookId}:{p.Page}:{p.Text.Length}"));
        var safe = new string(topic.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        return $"lesson-{safe[..Math.Min(safe.Length, 40)]}-{Hash(PromptVersion, topic, courseContext, pages)}";
    }

    /// <summary>The book excerpts as numbered blocks the model can cite.</summary>
    internal static string FormatBooks(IReadOnlyList<SourcePassage> passages)
    {
        var sb = new StringBuilder("<book_excerpts>").AppendLine();
        var n = 1;
        foreach (var p in passages)
        {
            sb.AppendLine($"<excerpt number=\"{n++}\" book=\"{p.BookTitle}\" page=\"{p.Page}\">")
              .AppendLine(p.Text.Trim())
              .AppendLine("</excerpt>");
        }
        return sb.AppendLine("</book_excerpts>").ToString();
    }

    private static string Hash(params string[] parts) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\u001f", parts))))[..10];
}
