using InterviewPilot.Domain.Entities;
using InterviewPilot.Domain.Enums;
using InterviewPilot.Domain.Exceptions;
using InterviewPilot.Domain.ValueObjects;

namespace InterviewPilot.Tests;

/// <summary>Tests for the interview state machine.</summary>
public class InterviewSessionTests
{
    private static InterviewSession NewSession(int questions = 3, int followUps = 1) =>
        new(new InterviewSettings("Developer", "Senior", ["C#"], questions, followUps));

    private static InterviewTurn Ask(InterviewSession s, string id = "q1") =>
        s.AskQuestion(id, "C#", "Core", "What is boxing?", ["heap allocation"]);

    [Fact]
    public void New_session_is_not_started()
    {
        var session = NewSession();

        Assert.Equal(InterviewStatus.NotStarted, session.Status);
        Assert.Null(session.CurrentTurn);
    }

    [Fact]
    public void Full_turn_moves_through_every_state()
    {
        var session = NewSession();

        session.Start();
        Assert.Equal(InterviewStatus.ReadyForNextQuestion, session.Status);

        Ask(session);
        Assert.Equal(InterviewStatus.AwaitingAnswer, session.Status);

        session.SubmitAnswer("  Boxing wraps a value type in an object.  ");
        Assert.Equal(InterviewStatus.AwaitingEvaluation, session.Status);
        Assert.Equal("Boxing wraps a value type in an object.", session.CurrentTurn!.Answer);

        session.RecordEvaluation(new AnswerEvaluation(7));
        Assert.Equal(InterviewStatus.ReadyForNextQuestion, session.Status);

        session.Complete();
        Assert.Equal(InterviewStatus.Completed, session.Status);
        Assert.True(session.IsFinished);
        Assert.NotNull(session.EndedAt);
    }

    [Fact]
    public void Cannot_answer_before_the_interview_starts()
    {
        var session = NewSession();

        var ex = Assert.Throws<InvalidInterviewStateException>(() => session.SubmitAnswer("hello"));
        Assert.Equal(InterviewStatus.NotStarted, ex.CurrentStatus);
    }

    [Fact]
    public void Cannot_ask_a_second_question_before_the_first_is_answered()
    {
        var session = NewSession();
        session.Start();
        Ask(session, "q1");

        Assert.Throws<InvalidInterviewStateException>(() => Ask(session, "q2"));
    }

    [Fact]
    public void Cannot_record_an_evaluation_without_an_answer()
    {
        var session = NewSession();
        session.Start();
        Ask(session);

        Assert.Throws<InvalidInterviewStateException>(() => session.RecordEvaluation(new AnswerEvaluation(5)));
    }

    [Fact]
    public void Empty_answers_are_rejected()
    {
        var session = NewSession();
        session.Start();
        Ask(session);

        Assert.Throws<ArgumentException>(() => session.SubmitAnswer("   "));
        Assert.Equal(InterviewStatus.AwaitingAnswer, session.Status);
    }

    [Fact]
    public void Question_limit_is_enforced()
    {
        var session = NewSession(questions: 1);
        session.Start();
        Ask(session);
        session.SubmitAnswer("answer");
        session.RecordEvaluation(new AnswerEvaluation(5));

        Assert.True(session.HasReachedQuestionLimit);
        Assert.Throws<InvalidOperationException>(() => Ask(session, "q2"));
    }

    [Fact]
    public void Follow_ups_link_to_their_primary_question_and_respect_the_limit()
    {
        var session = NewSession(questions: 1, followUps: 1);
        session.Start();
        var primary = Ask(session);
        session.SubmitAnswer("answer");
        session.RecordEvaluation(new AnswerEvaluation(3));

        var followUp = session.AskFollowUp("What about the heap?", ["heap allocation"]);

        Assert.True(followUp.IsFollowUp);
        Assert.Equal(primary.Id, followUp.ParentTurnId);
        Assert.Equal(1, session.PrimaryQuestionsAsked);

        session.SubmitAnswer("more detail");
        session.RecordEvaluation(new AnswerEvaluation(4));

        Assert.Throws<InvalidOperationException>(() => session.AskFollowUp("Again?", []));
    }

    [Fact]
    public void Can_finish_early_while_a_question_is_unanswered()
    {
        var session = NewSession();
        session.Start();
        Ask(session);

        session.Complete();

        Assert.Equal(InterviewStatus.Completed, session.Status);
        Assert.False(session.CurrentTurn!.IsAnswered);
    }

    [Fact]
    public void Cannot_abandon_a_finished_interview()
    {
        var session = NewSession();
        session.Start();
        session.Complete();

        Assert.Throws<InvalidInterviewStateException>(() => session.Abandon());
    }

    [Fact]
    public void Averages_are_calculated_per_topic()
    {
        var session = new InterviewSession(new InterviewSettings("Dev", "Senior", ["C#", "SQL"], 3, 0));
        session.Start();
        foreach (var (id, topic, score) in new[] { ("a", "C#", 8), ("b", "SQL", 4), ("c", "C#", 6) })
        {
            session.AskQuestion(id, topic, "Core", "Question?", ["x"]);
            session.SubmitAnswer("answer");
            session.RecordEvaluation(new AnswerEvaluation(score));
        }

        Assert.Equal(6.0, session.AverageScore);
        Assert.Equal(7.0, session.AverageScoreByTopic["C#"]);
        Assert.Equal(4.0, session.AverageScoreByTopic["SQL"]);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(11)]
    public void Scores_must_be_between_0_and_10(int score)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnswerEvaluation(score));
    }

    [Fact]
    public void Settings_require_at_least_one_topic()
    {
        Assert.Throws<ArgumentException>(() => new InterviewSettings("Dev", "Senior", []));
    }
}
