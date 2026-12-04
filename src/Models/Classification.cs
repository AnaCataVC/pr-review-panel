using System;
using System.Collections.Generic;

namespace PrReviewPanel.Models;

/// <summary>Overall review status of a PR from human reviewers / GitHub reviewDecision.</summary>
public enum PrReviewStatus { Approved, ChangesRequested, Commented, Pending, Draft }

/// <summary>My own verdict on someone else's PR, from my reviews only.</summary>
public enum Verdict { NoReview, Approved, ChangesRequested, CommentedOnly }

/// <summary>What a PR where I am a reviewer asks of me. Order is the decision-tree order.</summary>
public enum ReviewerAction { Hold, Review, Approved, ReReview, WaitingOnAuthor }

public sealed record ReviewerItem(
    PullRequest Pr,
    Verdict Verdict,
    DateTimeOffset? MyLastReviewAt,
    bool AuthorActivitySinceReview,
    ReviewerAction Action,
    string Reason,
    PrReviewStatus ReviewStatus = PrReviewStatus.Pending);

public sealed record AuthorItem(
    PullRequest Pr,
    bool PendingMyResponse,
    int UnresolvedThreadsAwaitingMe,
    IReadOnlyList<string> Reasons,
    PrReviewStatus ReviewStatus = PrReviewStatus.Pending);

/// <summary>One row of the "Te toca" list, ordered by urgency.</summary>
public enum TodoKind { Respond = 0, ReReview = 1, Review = 2 }

public sealed record TodoItem(TodoKind Kind, PullRequest Pr, DateTimeOffset Since, string Reason, PrReviewStatus ReviewStatus = PrReviewStatus.Pending);

public sealed record Snapshot(
    DateTimeOffset FetchedAt,
    string Login,
    IReadOnlyList<ReviewerItem> Reviewer,
    IReadOnlyList<AuthorItem> Author,
    IReadOnlyList<TodoItem> Todo,
    IReadOnlyList<AuthorItem>? ReadyToMerge = null)
{
    public IReadOnlyList<AuthorItem> ReadyToMergeList => ReadyToMerge ?? [];
}
