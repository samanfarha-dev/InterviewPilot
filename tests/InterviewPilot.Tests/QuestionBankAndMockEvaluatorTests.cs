using InterviewPilot.Application.Models;
using InterviewPilot.Infrastructure.QuestionBank;
using InterviewPilot.Infrastructure.Services;

namespace InterviewPilot.Tests;

public class QuestionBankAndMockEvaluatorTests
{
    private static readonly JsonQuestionBank Bank = new();

    [Fact]
    public void Embedded_bank_contains_every_prep_guide_topic()
    {
        Assert.Equal(17, Bank.Topics.Count);
        Assert.True(Bank.TotalQuestions >= 400);
        Assert.Contains(Bank.Topics, t => t.Name == "AI-assisted development");
        Assert.Contains(Bank.Topics, t => t.Name == "HR and behaviour");
    }

    [Fact]
    public void Every_question_has_text_a_level_and_key_points()
    {
        var all = Bank.Topics.SelectMany(t => Bank.GetByTopic(t.Name)).ToList();

        Assert.All(all, q =>
        {
            Assert.False(string.IsNullOrWhiteSpace(q.Text));
            Assert.False(string.IsNullOrWhiteSpace(q.Level));
            Assert.True(q.KeyPoints.Count >= 2, $"{q.Id} needs at least 2 key points");
        });
        Assert.Equal(all.Count, all.Select(q => q.Text).Distinct().Count());
    }

    [Fact]
    public void Question_ids_are_stable()
    {
        var first = Bank.GetByTopic("C# and .NET")[0];

        Assert.Equal("c-and-net-001", first.Id);
        Assert.Same(first, Bank.GetById("c-and-net-001"));
    }

    private static EvaluationRequest Request(string answer, bool followUp = false) => new(
        "Developer", "Senior", "Multithreading and async", "async void vs async Task?", answer,
        ["can be awaited", "exceptions observed", "event handlers only", "can crash the process"],
        followUp, []);

    [Fact]
    public async Task Strong_answer_scores_high_with_no_follow_up()
    {
        var answer = "async Task returns a Task the caller can await, so exceptions are observed by the caller. " +
                     "async void can't be awaited and its exceptions can't be caught, so it can crash the process. " +
                     "I only use async void for event handlers that need a void signature. For example, in my last project " +
                     "a payment method written as async void crashed the service when the gateway failed.";

        var result = await new MockInterviewService().EvaluateAnswerAsync(Request(answer));

        Assert.True(result.Score >= 8, $"score was {result.Score}");
        Assert.Empty(result.MissedPoints);
        Assert.Null(result.FollowUpQuestion);
    }

    [Fact]
    public async Task Weak_answer_scores_low_flags_fillers_and_suggests_a_follow_up()
    {
        var result = await new MockInterviewService().EvaluateAnswerAsync(Request("um basically like async void is like bad"));

        Assert.True(result.Score <= 3, $"score was {result.Score}");
        Assert.Contains(result.Improvements, i => i.Contains("filler"));
        Assert.NotNull(result.FollowUpQuestion);
    }

    [Theory]
    [InlineData("we add indexes to the table", "indexes", true)]
    [InlineData("we added an index", "indexes", true)]
    [InlineData("caching in Redis", "Redis caching", true)]
    [InlineData("we use a queue", "dead-letter queue", false)]
    [InlineData("return 401 when the token is missing", "401 vs 403", false)]
    public void Key_point_matching_handles_word_forms(string answer, string keyPoint, bool expected)
    {
        var tokens = MockInterviewService.Tokenize(answer);
        var normalized = " " + string.Join(' ', tokens) + " ";

        Assert.Equal(expected, MockInterviewService.IsCovered(keyPoint, normalized, tokens));
    }
}
