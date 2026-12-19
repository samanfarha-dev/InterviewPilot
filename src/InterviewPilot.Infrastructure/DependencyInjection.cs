using InterviewPilot.Application.Interfaces;
using InterviewPilot.Application.Services;
using InterviewPilot.Infrastructure.Learning;
using InterviewPilot.Infrastructure.QuestionBank;
using InterviewPilot.Infrastructure.Services;
using InterviewPilot.Infrastructure.Sources;
using InterviewPilot.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace InterviewPilot.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the interview engine and its dependencies.
    /// Lifetimes: the question bank and strategy are stateless or read-only, so
    /// singletons are safe. The evaluator and engine are scoped, ready for
    /// Phase 3 when the evaluator will depend on scoped services.
    /// The answer coach (Claude API) is a singleton: it holds one HTTP client and a cache.
    /// The book library and saved-answer store are singletons: they keep data in memory and guard it with a lock.
    /// </summary>
    public static IServiceCollection AddInterviewPilot(this IServiceCollection services, IConfiguration? configuration = null)
    {
        services.AddSingleton<IQuestionBank, JsonQuestionBank>();
        services.AddSingleton<IQuestionSelectionStrategy>(_ => new BalancedTopicStrategy());
        services.AddSingleton(new FollowUpPolicy(scoreThreshold: 7));

        // Phase 3: swap this line for AzureOpenAIInterviewService.
        services.AddScoped<IInterviewService, MockInterviewService>();
        services.AddScoped<InterviewEngine>();

        var anthropic = services.AddOptions<AnthropicOptions>();
        if (configuration is not null) anthropic.Bind(configuration.GetSection(AnthropicOptions.Section));
        services.AddSingleton<IAnswerCoach, ClaudeAnswerCoach>();

        // Uploaded books and saved answers, kept in %LocalAppData%/InterviewPilot (or Storage:DataFolder).
        var storage = services.AddOptions<StorageOptions>();
        if (configuration is not null) storage.Bind(configuration.GetSection(StorageOptions.Section));
        services.AddSingleton<ISourceLibrary, FileSourceLibrary>();
        services.AddSingleton<ISavedAnswerStore, JsonSavedAnswerStore>();

        // 60-day courses, the career roadmap, and the learner's progress through them.
        services.AddSingleton<ILearningCatalog, JsonLearningCatalog>();
        services.AddSingleton<ILearningProgressStore, JsonLearningProgressStore>();

        return services;
    }
}
