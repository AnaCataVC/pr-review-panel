---
name: prp-extend-classifier
description: Use when adding or modifying GitHub GraphQL fields, PR models, or classification rules in PrReviewPanel — guides read-only query updates, ParsePr mapping, pure PrClassifier rules, and deterministic xUnit tests.
tools: [read_file, grep_search, find_by_name, list_dir, edit_file, write_file, run_command, manage_task]
---

# Skill: Extend PR Classifier and GraphQL Pipeline

Follow this workflow whenever adding, changing, or fixing pull request signals, GraphQL fields, classification rules, or tab projections in **PR Review Panel**.

## Non-Negotiable Architectural Rules

1. **Read-Only GitHub Surface:** Only `gh auth token`, `gh api user`, and `gh api graphql` `query` operations are permitted. Never introduce GraphQL `mutation` operations or mutating `gh pr` subcommands (`review`, `comment`, `merge`, `edit`, `close`).
2. **Pure Decision Boundary:** Every classification, hold check, review status rule, and ordering tie-breaker lives exclusively in `src/Core/PrClassifier.cs` as pure deterministic functions operating on `PullRequest` records. Never place classification conditions inside `MainWindow.xaml.cs` or `App.xaml.cs`.
3. **Explicit Usings Discipline:** `src/PrReviewPanel.csproj` disables `ImplicitUsings` to prevent WPF/WinForms symbol collisions. Add explicit `using` directives in every modified file under `src/`.
4. **Case-Insensitive Login & Bot Hygiene:** Compare GitHub logins strictly with `StringComparison.OrdinalIgnoreCase` (`Same(a, b)`), exclude bots (`!actor.IsBot`) where human signals are required, and preserve `"ghost"` fallback for deleted accounts (`author: null`).

---

## Step-by-Step Implementation Workflow

### 1. GraphQL Query & Parser (`src/Core/GhClient.cs`)
- Inspect `GhClient.Query` and verify connection bounds (`first` / `last` limits and `MaxPages = 8`) before adding fields so single-page payloads stay compact.
- Update `GhClient.ParsePr(JsonElement n, string login)` defensively:
  - Guard optional or nullable JSON nodes with `TryGetProperty` and `ValueKind` checks.
  - Use `ActorOf` so `null` authors map to `new Actor("ghost", false)` and `__typename == "Bot"` sets `IsBot = true`.
  - Skip unsubmitted `PENDING` reviews whose `submittedAt` is `null`.

### 2. Immutable Domain Records (`src/Models/`)
- Extend `src/Models/PullRequest.cs` and/or `src/Models/Classification.cs` (`ReviewerItem`, `AuthorItem`, `TodoItem`, `Snapshot`).
- Provide sensible default parameter values when extending existing positional records so unrelated call sites remain concise.

### 3. Pure Classification Rules (`src/Core/PrClassifier.cs`)
- Maintain the reviewer decision-tree precedence in `ClassifyReviewer`:
  - **Rule 0 (Hold):** Drafts (`IsDraft`), `WipTitle` regex (`WIP`, `[WIP]`, `draft`), and `HoldLabels` (`wip`, `work in progress`, `do not review`, `do-not-review`, `on hold`, `on-hold`, `blocked`) override all actions (`ReviewerAction.Hold`) while preserving `Verdict` and `MyLastReviewAt`.
  - **Rule 1 (Fresh Review):** `Verdict.NoReview` -> `ReviewerAction.Review`.
  - **Rule 2 (Approved):** `Verdict.Approved` stands even after subsequent author commits (`ReviewerAction.Approved`) or later `COMMENTED` nit reviews.
  - **Rules 3 & 4 (Re-review vs. Waiting):** Driven strictly by author-originated activity (`AuthorActedAfter` via commit, top-level comment, or thread last comment by `pr.Author.Login`).
- Keep `ClassifyAuthored`, `ReviewStatusOf`, `Todo` ordering (`Respond` -> `ReReview` -> `Review`, then oldest `Since`), and `ReadyToMerge` (`!IsHold` + `PrReviewStatus.Approved`, clean before `PendingMyResponse`, then newest `UpdatedAt`) consistent.

### 4. View-Model Projection (`src/MainWindow.xaml.cs`)
- Map `Snapshot` fields into `TodoRow`, `ReviewerRow`, or `AuthorRow` without adding business branching.
- Keep user-facing UI strings in Spanish (`es-CL`) while writing all C# identifiers, comments, and documentation in English.

### 5. Deterministic Unit Tests (`tests/PrReviewPanel.Tests/`)
- Reuse and extend `TestFixtures.cs` (`Pr`, `R`, `C`, `A`, `At`, `T0`, `Me`) instead of duplicating raw `new PullRequest(...)` constructors.
- Add parser coverage in `GhClientParseTests.cs` whenever `GhClient.ParsePr` changes.
- Add behavioral and edge-case coverage in `PrClassifierTests.cs` (including bot filtering, case-insensitive logins, hold precedence, and ordering tie-breakers).

---

## Verification Gate

Run both commands from the repository root using PowerShell (`;` separator, never `&&`):

```powershell
dotnet build PrReviewPanel.slnx -c Release -warnaserror; dotnet test PrReviewPanel.slnx -c Release --no-build --nologo
```

---
**Language Rule:** Write all code, comments, and documentation in English, and communicate with the user in the language of the conversation.
