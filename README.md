# InterviewPilot AI

A personal AI interview coach for senior .NET engineers, built with **Blazor Server, .NET 10, Clean Architecture and the Claude API**.

It runs mock interviews from a bank of 429 questions, scores every answer and asks follow-ups. When you don't know an answer, it explains it in plain language. It can also answer questions from your own PDFs and notes, run 60-day learning plans, and track a skills roadmap for Senior .NET AI Engineer roles.

<!--
Add 3–4 screenshots to docs/screenshots/ and remove this comment:
![Mock interview](docs/screenshots/interview.png)
![Explain this answer](docs/screenshots/explanation.png)
![Skills roadmap](docs/screenshots/roadmap.png)
-->

## Features

| Feature | What it does |
|---|---|
| **Mock interview** | Asks questions balanced across 17 topics, scores each answer against key points, asks follow-ups when an answer is incomplete, and ends with a readiness report (weakest topics first). |
| **💡 Explain this answer** | Claude explains the model answer in five parts: definition, explanation, real-time scenario, how organisations use it, and a code example. Technical terms are highlighted, and hovering one shows its meaning (594-term glossary). |
| **References** | Upload PDF, TXT or MD files, select one or more, and ask about a topic. The summary comes only from those references, with page citations, and says so when they don't cover it. |
| **Learn** | 60-day plans, one hour a day (Python and System design), with day-by-day lessons, progress tracking and your own references per course. |
| **Roadmap** | An expandable skills map (about 400 topics) and portfolio projects, with checkboxes and progress for each area. |
| **Saved answers** | Save your own answer to any question and come back to it later. |

## Architecture

```mermaid
flowchart LR
    Web["Web<br/>Blazor Server pages"] --> App["Application<br/>use cases, interfaces"]
    Infra["Infrastructure<br/>Claude API, PDF search,<br/>JSON storage, question bank"] --> App
    App --> Domain["Domain<br/>InterviewSession state machine,<br/>evaluations"]
    Web -. DI wiring .-> Infra
```

- **Domain**: the `InterviewSession` aggregate is a state machine (NotStarted → ReadyForNextQuestion → AwaitingAnswer → AwaitingEvaluation → Completed / Abandoned). Invalid moves throw, so the UI can't break the interview flow.
- **Application**: `InterviewEngine` orchestrates a session. It uses a **Strategy** (`BalancedTopicStrategy`) to pick questions and a `FollowUpPolicy` to decide when to probe deeper. Interfaces such as `IAnswerCoach` and `ISourceLibrary` keep AI and storage swappable.
- **Infrastructure**: `ClaudeAnswerCoach` calls the Claude API with **structured JSON output**, so responses map straight onto C# types. Reference PDFs are split into overlapping passages and searched locally with **BM25**, so only the relevant passages are sent to the model.
- **Web**: Blazor Server (InteractiveServer) components.

## Design decisions

- **Cost first.** The default model is Claude Haiku, the cheapest option, and explanations are **cached on disk**. Asking for the same explanation twice costs nothing, and identical requests that arrive together share one API call.
- **Grounded answers.** Reference summaries may only use the passages they were given, cite book and page, and say plainly when the references don't cover a topic.
- **Local-first data.** References, saved answers and progress are stored as JSON under `%LocalAppData%\InterviewPilot`, written atomically (temp file, then move). Nothing personal is kept in the repo.
- **Works offline for practice.** A rule-based mock evaluator scores answers without any API calls. Claude is used only for explanations and summaries.

## Run it

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) and your own [Claude API key](https://platform.claude.com/).

```bash
git clone https://github.com/<your-username>/InterviewPilot.git
cd InterviewPilot
dotnet user-secrets set "Anthropic:ApiKey" "<your-key>" --project src/InterviewPilot.Web
dotnet run --project src/InterviewPilot.Web
```

Open the URL shown in the terminal. The key is stored with .NET user-secrets, outside the project folder, so it's never committed. Use your own key: API usage is billed to the key's owner.

To change the model, edit `Anthropic:Model` in `src/InterviewPilot.Web/appsettings.json`.

## Tests

```bash
dotnet test
```

xUnit tests cover the session state machine, the interview engine, question selection and follow-ups, the mock evaluator, the question bank, explanation caching, reference search, jargon highlighting, saved answers, the learning plans and the roadmap.

## Project structure

```text
src/
  InterviewPilot.Domain/          Entities, value objects, enums, domain exceptions
  InterviewPilot.Application/     Interfaces, models, interview engine and policies
  InterviewPilot.Infrastructure/  Claude client, PDF extraction and search, JSON stores,
                                  question bank, glossary, learning plans, roadmap data
  InterviewPilot.Web/             Blazor pages and components
tests/
  InterviewPilot.Tests/           xUnit tests
```

## Tech stack

C# · .NET 10 · ASP.NET Core · Blazor Server · Anthropic C# SDK (Claude) · PdfPig · xUnit

## What's next

- Use Claude to evaluate answers as well (structured scores and feedback)
- Voice mode for spoken answers
- Interview history and progress charts
- Deploy to Azure Container Apps with GitHub Actions
