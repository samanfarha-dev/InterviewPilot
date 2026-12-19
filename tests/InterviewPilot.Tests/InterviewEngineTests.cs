using InterviewPilot.Application.Interfaces;
using InterviewPilot.Application.Models;
using InterviewPilot.Application.Services;
using InterviewPilot.Domain.Enums;
using InterviewPilot.Domain.ValueObjects;
using InterviewPilot.Infrastructure.QuestionBank;

namespace InterviewPilot.Tests;

/// <summary>Tests for the engine, selection strategy and follow-up policy, using a fake evaluator.</summary>
public class InterviewEngineTests
{
    private const string BankJson = """
    { "topics": [
      { "name": "C#", "description": "", "questions": [
          ["C# one", "Core", ["a", "b"]], ["C# two", "Core", ["a", "b"]], ["C# three", "Core", ["a", "b"]] ] },
      { "name": "SQL", "description": "", "questions": [
          ["SQL one", "Core", ["a", "b"]], ["SQL two", "Core", ["a", "b"]], ["SQL three", "Core", ["a", "b"]] ] }
    ] }
    """;

    /// <summary>Returns whatever score and follow-up the test sets.</summary>
    private sealed class FakeEvaluator : IInterviewService
    {
        public Func<EvaluationRequest, AnswerEvaluation> Next { get; set; } = _ => new AnswerEvaluation(9);
        public List<EvaluationRequest> Requests { get; } = [];

        public Task<AnswerEvaluation> EvaluateAnswerAsync(EvaluationRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            return Task.FromResult(Next(request));
        }
    }

    private static readonly AnswerEvaluation Weak =
        new(3, missedPoints: ["b"], followUpQuestion: "Tell me more about b?");

    private static (InterviewEngine Engine, FakeEvaluator Evaluator) Create(int seed = 42)
    {
        var evaluator = new FakeEvaluator();
        var engine = new InterviewEngine(
            new JsonQuestionBank([BankJson]),
            new BalancedTopicStrategy(new Random(seed)),
            evaluator,
            new FollowUpPolicy(scoreThreshold: 7));
        return (engine, evaluator);
    }

    private static InterviewProfile Profile(int questions = 4, int followUps = 1, params string[] topics) =>
        new("Developer", "Senior", topics.Length > 0 ? topics : ["C#", "SQL"], questions, followUps);

    [Fact]
    public void Start_asks_the_first_question()
    {
        var (engine, _) = Create();

        var session = engine.Start(Profile());

        Assert.Equal(InterviewStatus.AwaitingAnswer, session.Status);
        Assert.NotNull(session.CurrentTurn);
        Assert.False(session.CurrentTurn!.IsFollowUp);
    }

    [Fact]
    public void Start_rejects_unknown_topics()
    {
        var (engine, _) = Create();

        Assert.Throws<ArgumentException>(() => engine.Start(Profile(topics: ["Cobol"])));
    }

    [Fact]
    public async Task Questions_are_spread_evenly_and_never_repeated()
    {
        var (engine, _) = Create();
        var session = engine.Start(Profile(questions: 4, followUps: 0));

        while (!session.IsFinished) await engine.SubmitAnswerAsync(session, "answer");

        Assert.Equal(2, session.PrimaryQuestionsAskedIn("C#"));
        Assert.Equal(2, session.PrimaryQuestionsAskedIn("SQL"));
        Assert.Equal(4, session.AskedQuestionIds.Count);
        Assert.Equal(InterviewStatus.Completed, session.Status);
    }

    [Fact]
    public async Task Weak_answer_gets_a_follow_up_that_targets_missed_points()
    {
        var (engine, evaluator) = Create();
        evaluator.Next = _ => Weak;
        var session = engine.Start(Profile());

        var result = await engine.SubmitAnswerAsync(session, "not much");

        Assert.NotNull(result.NextTurn);
        Assert.True(result.NextTurn!.IsFollowUp);
        Assert.Equal("Tell me more about b?", result.NextTurn.QuestionText);
        Assert.Equal(new[] { "b" }, result.NextTurn.KeyPoints);
    }

    [Fact]
    public async Task Strong_answer_moves_to_the_next_primary_question()
    {
        var (engine, evaluator) = Create();
        evaluator.Next = _ => new AnswerEvaluation(9, followUpQuestion: "Optional extra?");
        var session = engine.Start(Profile());

        var result = await engine.SubmitAnswerAsync(session, "great answer");

        Assert.False(result.NextTurn!.IsFollowUp);
    }

    [Fact]
    public async Task Follow_up_limit_is_respected_and_follow_ups_dont_use_up_questions()
    {
        var (engine, evaluator) = Create();
        evaluator.Next = _ => Weak;
        var session = engine.Start(Profile(questions: 2, followUps: 1));

        var r1 = await engine.SubmitAnswerAsync(session, "weak");   // primary 1 -> follow-up
        var r2 = await engine.SubmitAnswerAsync(session, "weak");   // follow-up -> primary 2

        Assert.True(r1.NextTurn!.IsFollowUp);
        Assert.False(r2.NextTurn!.IsFollowUp);
        Assert.Equal(2, session.PrimaryQuestionsAsked);
    }

    [Fact]
    public async Task Interview_completes_when_the_question_limit_is_reached()
    {
        var (engine, _) = Create();
        var session = engine.Start(Profile(questions: 1, followUps: 0));

        var result = await engine.SubmitAnswerAsync(session, "answer");

        Assert.True(result.InterviewCompleted);
        Assert.Null(result.NextTurn);
    }

    [Fact]
    public async Task Interview_completes_when_the_bank_runs_out()
    {
        var (engine, _) = Create();
        var session = engine.Start(Profile(questions: 10, followUps: 0, topics: ["SQL"]));

        while (!session.IsFinished) await engine.SubmitAnswerAsync(session, "answer");

        Assert.Equal(3, session.PrimaryQuestionsAsked);
    }

    [Fact]
    public async Task After_a_tie_the_weakest_topic_is_probed_next()
    {
        var (engine, evaluator) = Create();
        var session = engine.Start(Profile(questions: 3, followUps: 0));
        var firstTopic = session.CurrentTurn!.Topic;

        evaluator.Next = _ => new AnswerEvaluation(2);   // first topic goes badly
        await engine.SubmitAnswerAsync(session, "weak");
        evaluator.Next = _ => new AnswerEvaluation(9);   // second topic goes well
        await engine.SubmitAnswerAsync(session, "strong");

        Assert.Equal(firstTopic, session.CurrentTurn!.Topic);
    }

    [Fact]
    public async Task Evaluator_receives_key_points_and_history()
    {
        var (engine, evaluator) = Create();
        var session = engine.Start(Profile(followUps: 0));

        await engine.SubmitAnswerAsync(session, "first");
        await engine.SubmitAnswerAsync(session, "second");

        var second = evaluator.Requests[1];
        Assert.Equal(new[] { "a", "b" }, second.KeyPoints);
        Assert.Single(second.History);
        Assert.Equal("first", second.History[0].Answer);
    }

    [Fact]
    public async Task Report_lists_missed_points_not_covered_later()
    {
        var (engine, evaluator) = Create();
        var session = engine.Start(Profile(questions: 2, followUps: 0));

        evaluator.Next = _ => new AnswerEvaluation(4, missedPoints: ["b", "c"]);
        await engine.SubmitAnswerAsync(session, "one");
        evaluator.Next = _ => new AnswerEvaluation(8, coveredPoints: ["b"]);
        await engine.SubmitAnswerAsync(session, "two");

        var report = InterviewReport.From(session);

        Assert.Equal(6.0, report.AverageScore);
        Assert.Equal(new[] { "c" }, report.PointsToRevise);
    }
}
