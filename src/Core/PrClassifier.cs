using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using PrReviewPanel.Models;

namespace PrReviewPanel.Core;

/// <summary>
/// Pure decision rules: which PRs wait on me as reviewer, and which of my own PRs wait on my answer.
/// Mirrors the weekly PR Reviews Check, minus what needs reading prose (hold or abandonment
/// declared in a comment, duplicate detection): only drafts, WIP titles and hold labels count as holds.
/// </summary>
public static class PrClassifier
{
    private static readonly Regex WipTitle = new(@"^\s*(\[?wip\]?|draft)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly string[] HoldLabels = ["wip", "work in progress", "do not review", "do-not-review", "on hold", "on-hold", "blocked"];

    public static Snapshot Classify(IEnumerable<PullRequest> prs, string login, DateTimeOffset fetchedAt)
    {
        var reviewer = new List<ReviewerItem>();
        var author = new List<AuthorItem>();
        foreach (var pr in prs)
        {
            if (Same(pr.Author.Login, login))
            {
                author.Add(ClassifyAuthored(pr, login));
            }
            else if (IsReviewer(pr, login))
            {
                reviewer.Add(ClassifyReviewer(pr, login));
            }
        }

        var todo = new List<TodoItem>();
        foreach (var a in author.Where(a => a.PendingMyResponse))
        {
            todo.Add(new TodoItem(TodoKind.Respond, a.Pr, LatestOthersActivity(a.Pr, login) ?? a.Pr.UpdatedAt, string.Join(" · ", a.Reasons), a.ReviewStatus));
        }
        foreach (var r in reviewer)
        {
            if (r.Action == ReviewerAction.ReReview)
                todo.Add(new TodoItem(TodoKind.ReReview, r.Pr, r.MyLastReviewAt ?? r.Pr.UpdatedAt, r.Reason, r.ReviewStatus));
            else if (r.Action == ReviewerAction.Review)
                todo.Add(new TodoItem(TodoKind.Review, r.Pr, r.Pr.ReviewRequestedAt ?? r.Pr.CreatedAt, r.Reason, r.ReviewStatus));
        }

        var readyToMerge = author
            .Where(a => !IsHold(a.Pr, out _) && a.ReviewStatus == PrReviewStatus.Approved)
            .OrderBy(a => a.PendingMyResponse)
            .ThenByDescending(a => a.Pr.UpdatedAt)
            .ToList();

        return new Snapshot(
            fetchedAt,
            login,
            reviewer.OrderBy(r => r.Action).ThenByDescending(r => r.Pr.UpdatedAt).ToList(),
            author.OrderByDescending(a => a.PendingMyResponse).ThenByDescending(a => a.Pr.UpdatedAt).ToList(),
            todo.OrderBy(t => t.Kind).ThenBy(t => t.Since).ToList(),
            readyToMerge);
    }

    internal static bool IsReviewer(PullRequest pr, string login) =>
        pr.PendingReviewers.Any(r => Same(r, login))
        || pr.Reviews.Any(r => Same(r.Author.Login, login))
        || pr.Comments.Any(c => Same(c.Author.Login, login));

    internal static ReviewerItem ClassifyReviewer(PullRequest pr, string login)
    {
        var mine = pr.Reviews.Where(r => Same(r.Author.Login, login)).OrderBy(r => r.SubmittedAt).ToList();
        var myComments = pr.Comments.Where(c => Same(c.Author.Login, login)).OrderBy(c => c.CreatedAt).ToList();
        var verdict = VerdictOf(mine);
        if (verdict == Verdict.NoReview && myComments.Count > 0)
            verdict = Verdict.CommentedOnly;
        var status = ReviewStatusOf(pr);
        DateTimeOffset? lastReview = Max(mine.Select(r => (DateTimeOffset?)r.SubmittedAt)
            .Concat(myComments.Select(c => (DateTimeOffset?)c.CreatedAt)));
        var activity = lastReview is { } since && AuthorActedAfter(pr, since);

        // Rule 0: a hold wins over everything, including an existing review.
        if (IsHold(pr, out var holdReason))
            return new ReviewerItem(pr, verdict, lastReview, activity, ReviewerAction.Hold, holdReason, status);

        // Rule 1: no review of mine of any kind, COMMENTED included.
        if (verdict == Verdict.NoReview)
            return new ReviewerItem(pr, verdict, null, false, ReviewerAction.Review, "Sin review tuya", status);

        // Rule 2: approval stands; later commits are informational only.
        if (verdict == Verdict.Approved)
            return new ReviewerItem(pr, verdict, lastReview, activity, ReviewerAction.Approved,
                activity ? "Aprobado; el autor siguió moviéndolo" : "Aprobado", status);

        // Rules 3 and 4: not approved, so it depends on whether the author moved since my last review.
        return activity
            ? new ReviewerItem(pr, verdict, lastReview, true, ReviewerAction.ReReview,
                verdict == Verdict.ChangesRequested ? "Pediste cambios y el autor respondió" : "Comentaste y el autor respondió", status)
            : new ReviewerItem(pr, verdict, lastReview, false, ReviewerAction.WaitingOnAuthor, "Esperando al autor", status);
    }

    internal static AuthorItem ClassifyAuthored(PullRequest pr, string login)
    {
        var reasons = new List<string>();

        // 1. A third party's standing verdict is CHANGES_REQUESTED and it is newer than my last commit.
        var requesters = pr.Reviews
            .Where(r => !Same(r.Author.Login, login) && !r.Author.IsBot && r.State is "APPROVED" or "CHANGES_REQUESTED")
            .GroupBy(r => r.Author.Login, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(r => r.SubmittedAt).Last())
            .Where(r => r.State == "CHANGES_REQUESTED" && (pr.LastCommitAt is not { } c || r.SubmittedAt > c))
            .Select(r => r.Author.Login)
            .ToList();
        if (requesters.Count > 0)
            reasons.Add($"Cambios pedidos por {string.Join(", ", requesters)}");

        // 2. Unresolved threads whose last word is not mine (bots excluded).
        var threads = pr.Threads.Count(t => !t.IsResolved && t.LastComment is { } c && !c.Author.IsBot && !Same(c.Author.Login, login));
        if (threads > 0)
            reasons.Add(threads == 1 ? "1 hilo sin resolver" : $"{threads} hilos sin resolver");

        // 3. Top-level comments from someone else after my latest activity, unless that person
        //    approved afterwards: an approval says they are not waiting on an answer.
        var myLast = MyLatestActivity(pr, login);
        var commenters = pr.Comments
            .Where(c => !c.Author.IsBot && !Same(c.Author.Login, login) && (myLast is not { } m || c.CreatedAt > m))
            .Where(c => !pr.Reviews.Any(r => r.State == "APPROVED" && Same(r.Author.Login, c.Author.Login) && r.SubmittedAt >= c.CreatedAt))
            .Select(c => c.Author.Login)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (commenters.Count > 0)
            reasons.Add($"Comentario nuevo de {string.Join(", ", commenters)}");

        return new AuthorItem(pr, reasons.Count > 0, threads, reasons, ReviewStatusOf(pr));
    }

    internal static PrReviewStatus ReviewStatusOf(PullRequest pr)
    {
        if (pr.IsDraft) return PrReviewStatus.Draft;

        var latestByReviewer = pr.Reviews
            .Where(r => !Same(r.Author.Login, pr.Author.Login) && !r.Author.IsBot)
            .GroupBy(r => r.Author.Login, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(r => r.SubmittedAt).LastOrDefault(r => r.State is "APPROVED" or "CHANGES_REQUESTED")
                         ?? g.OrderBy(r => r.SubmittedAt).Last())
            .ToList();

        if (latestByReviewer.Any(r => r.State == "CHANGES_REQUESTED")
            || string.Equals(pr.ReviewDecision, "CHANGES_REQUESTED", StringComparison.OrdinalIgnoreCase))
            return PrReviewStatus.ChangesRequested;

        if (string.Equals(pr.ReviewDecision, "APPROVED", StringComparison.OrdinalIgnoreCase))
            return PrReviewStatus.Approved;

        bool hasComment = latestByReviewer.Any(r => r.State == "COMMENTED")
            || pr.Comments.Any(c => !Same(c.Author.Login, pr.Author.Login) && !c.Author.IsBot);

        if (string.Equals(pr.ReviewDecision, "REVIEW_REQUIRED", StringComparison.OrdinalIgnoreCase))
            return hasComment
                ? PrReviewStatus.Commented
                : PrReviewStatus.Pending;

        if (latestByReviewer.Any(r => r.State == "APPROVED"))
            return PrReviewStatus.Approved;

        if (hasComment)
            return PrReviewStatus.Commented;

        return PrReviewStatus.Pending;
    }

    internal static Verdict VerdictOf(IReadOnlyList<Review> mineOldestFirst)
    {
        if (mineOldestFirst.Count == 0) return Verdict.NoReview;
        // A later COMMENTED (nits) does not revoke an approval or a change request.
        var decisive = mineOldestFirst.LastOrDefault(r => r.State is "APPROVED" or "CHANGES_REQUESTED");
        return decisive?.State switch
        {
            "APPROVED" => Verdict.Approved,
            "CHANGES_REQUESTED" => Verdict.ChangesRequested,
            _ => Verdict.CommentedOnly,
        };
    }

    internal static bool IsHold(PullRequest pr, out string reason)
    {
        if (pr.IsDraft) { reason = "En draft"; return true; }
        if (WipTitle.IsMatch(pr.Title)) { reason = "Título marcado WIP"; return true; }
        var label = pr.Labels.FirstOrDefault(l => HoldLabels.Contains(l.Trim().ToLowerInvariant()));
        if (label is not null) { reason = $"Etiqueta «{label}»"; return true; }
        reason = "";
        return false;
    }

    private static bool AuthorActedAfter(PullRequest pr, DateTimeOffset since) =>
        (pr.LastCommitAt is { } c && c > since)
        || pr.Comments.Any(x => Same(x.Author.Login, pr.Author.Login) && x.CreatedAt > since)
        || pr.Threads.Any(t => t.LastComment is { } x && Same(x.Author.Login, pr.Author.Login) && x.CreatedAt > since);

    private static DateTimeOffset? MyLatestActivity(PullRequest pr, string login) =>
        Max(pr.Comments.Where(c => Same(c.Author.Login, login)).Select(c => (DateTimeOffset?)c.CreatedAt)
            .Concat(pr.Reviews.Where(r => Same(r.Author.Login, login)).Select(r => (DateTimeOffset?)r.SubmittedAt))
            .Concat(pr.Threads.Select(t => t.LastComment).Where(c => c is not null && Same(c.Author.Login, login)).Select(c => (DateTimeOffset?)c!.CreatedAt))
            .Append(pr.LastCommitAt));

    private static DateTimeOffset? LatestOthersActivity(PullRequest pr, string login) =>
        Max(pr.Comments.Where(c => !Same(c.Author.Login, login) && !c.Author.IsBot).Select(c => (DateTimeOffset?)c.CreatedAt)
            .Concat(pr.Reviews.Where(r => !Same(r.Author.Login, login) && !r.Author.IsBot).Select(r => (DateTimeOffset?)r.SubmittedAt))
            .Concat(pr.Threads.Select(t => t.LastComment).Where(c => c is not null && !c.Author.IsBot && !Same(c.Author.Login, login)).Select(c => (DateTimeOffset?)c!.CreatedAt)));

    private static DateTimeOffset? Max(IEnumerable<DateTimeOffset?> values) => values.Where(v => v.HasValue).DefaultIfEmpty(null).Max();

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
