namespace InterviewPilot.Application.Models;

/// <summary>
/// What the coach needs to explain one question. <paramref name="ReferenceAnswer"/> is the
/// model answer from the learner's prep guide: the explanation is based on it.
/// </summary>
public sealed record ExplanationRequest(
    string QuestionId,
    string Topic,
    string Level,
    string Question,
    IReadOnlyList<string> KeyPoints,
    string ReferenceAnswer);

/// <summary>
/// The five-part explanation shown when the learner presses 💡: definition, explanation,
/// real-time scenario, how it's used in an organisation, and a code example.
/// Plain settable properties so the AI's JSON output maps onto it directly.
/// </summary>
public sealed class AnswerExplanation
{
    /// <summary>What it is, in one or two simple sentences.</summary>
    public string Definition { get; set; } = "";

    /// <summary>How it works and why it matters, in short simple sentences.</summary>
    public string Explanation { get; set; } = "";

    /// <summary>Where it shows up in a real running application.</summary>
    public string RealTimeScenario { get; set; } = "";

    /// <summary>How teams use it day to day in a company project.</summary>
    public string OrganizationUse { get; set; } = "";

    /// <summary>Language of <see cref="CodeExample"/>, such as "csharp", "sql", "tsx" or "text".</summary>
    public string CodeLanguage { get; set; } = "";

    /// <summary>A short code sample, or an answer template for questions with no code angle.</summary>
    public string CodeExample { get; set; } = "";

    /// <summary>Every technical word used, with a plain meaning. Shown in red with the meaning on hover.</summary>
    public List<JargonTerm> Jargon { get; set; } = [];
}

/// <summary>A simple summary of a topic, written from the learner's books.</summary>
public sealed class TopicSummary
{
    /// <summary>The topic explained in simple words.</summary>
    public string Summary { get; set; } = "";

    /// <summary>The main points to remember, short phrases or sentences.</summary>
    public List<string> KeyPoints { get; set; } = [];

    /// <summary>Where it shows up in a real running application.</summary>
    public string RealTimeScenario { get; set; } = "";

    /// <summary>Language of <see cref="CodeExample"/>; empty when the topic has no code angle.</summary>
    public string CodeLanguage { get; set; } = "";

    /// <summary>A short code sample, or empty.</summary>
    public string CodeExample { get; set; } = "";

    /// <summary>The book pages the summary was written from.</summary>
    public List<SourceCitation> Sources { get; set; } = [];

    /// <summary>Set when the books don't really explain this topic. Empty otherwise.</summary>
    public string NotInBooks { get; set; } = "";

    /// <summary>Every technical word used, with a plain meaning.</summary>
    public List<JargonTerm> Jargon { get; set; } = [];
}

/// <summary>One book page a summary used.</summary>
public sealed class SourceCitation
{
    public string Book { get; set; } = "";
    public int Page { get; set; }

    /// <summary>What this page says, in one simple sentence.</summary>
    public string WhatItSays { get; set; } = "";
}

public sealed class JargonTerm
{
    /// <summary>The word exactly as it appears in the text, such as "dependency injection".</summary>
    public string Term { get; set; } = "";

    /// <summary>One simple sentence, shown on hover.</summary>
    public string Meaning { get; set; } = "";
}
