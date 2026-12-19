namespace InterviewPilot.Application.Models;

/// <summary>A 60-day, one-hour-a-day course, such as "Learn Python" or "System design".</summary>
public sealed class LearningPlan
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Icon { get; set; } = "";
    public string Summary { get; set; } = "";
    public int MinutesPerDay { get; set; } = 60;
    public List<PlanPhase> Phases { get; set; } = [];
    public List<PlanDay> Days { get; set; } = [];
}

/// <summary>A block of days with one goal, such as "Foundations, days 1–21".</summary>
public sealed class PlanPhase
{
    public string Name { get; set; } = "";

    /// <summary>The day range as text, such as "1–21".</summary>
    public string Days { get; set; } = "";

    /// <summary>Suggested study material for this phase.</summary>
    public string Source { get; set; } = "";
    public string Description { get; set; } = "";
}

/// <summary>One day's work: what to learn and what to practise.</summary>
public sealed class PlanDay
{
    public int Day { get; set; }

    /// <summary>Index into <see cref="LearningPlan.Phases"/>.</summary>
    public int Phase { get; set; }
    public string Title { get; set; } = "";

    /// <summary>Where to read, such as "PCC Ch 3" or "DDIA Ch 5".</summary>
    public string Reference { get; set; } = "";
    public string Learn { get; set; } = "";
    public string Practice { get; set; } = "";

    /// <summary>A full written lesson, when the plan has one (the Python plan does).</summary>
    public DayLesson? Lesson { get; set; }
}

/// <summary>A written lesson. Text fields contain simple HTML (bold, code, line breaks) from the plan file.</summary>
public sealed class DayLesson
{
    public string IntroHtml { get; set; } = "";
    public List<LessonPart> Parts { get; set; } = [];
    public string MistakeHtml { get; set; } = "";
}

public sealed class LessonPart
{
    public string Title { get; set; } = "";
    public string Html { get; set; } = "";
    public string Code { get; set; } = "";
    public string Output { get; set; } = "";
}

/// <summary>
/// The career roadmap: a tree of skills (pillars, then groups, then topics) plus portfolio
/// projects. Leaves are the things you tick off; a parent is done when all its leaves are.
/// </summary>
public sealed class CareerRoadmap
{
    public string Role { get; set; } = "";
    public string Summary { get; set; } = "";

    /// <summary>An honest caveat shown under the summary.</summary>
    public string Note { get; set; } = "";
    public List<RoadmapNode> Pillars { get; set; } = [];
    public List<RoadmapNode> Projects { get; set; } = [];
}

public sealed class RoadmapNode
{
    /// <summary>Stable path-style id, such as "databases-and-data-access/postgresql/jsonb-columns-and-indexing".</summary>
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Note { get; set; } = "";

    /// <summary>The 60-day plan that teaches this branch, if there is one.</summary>
    public string? PlanId { get; set; }
    public List<RoadmapNode> Children { get; set; } = [];

    public bool IsLeaf => Children.Count == 0;

    /// <summary>This node's leaves (itself, if it has no children).</summary>
    public IEnumerable<RoadmapNode> Leaves() => IsLeaf ? [this] : Children.SelectMany(c => c.Leaves());
}
