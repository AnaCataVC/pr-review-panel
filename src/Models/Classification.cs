using System;
using System.Collections.Generic;

namespace PrReviewPanel.Models;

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
    string Reason);

public sealed record AuthorItem(
    PullRequest Pr,
    bool PendingMyResponse,
    int UnresolvedThreadsAwaitingMe,
    IReadOnlyList<string> Reasons);

/// <summary>One row of the "Te toca" list, ordered by urgency.</summary>
public enum TodoKind { Respond = 0, ReReview = 1, Review = 2 }

public sealed record TodoItem(TodoKind Kind, PullRequest Pr, DateTimeOffset Since, string Reason);

public sealed record Snapshot(
    DateTimeOffset FetchedAt,
    string Login,
    IReadOnlyList<ReviewerItem> Reviewer,
    IReadOnlyList<AuthorItem> Author,
    IReadOnlyList<TodoItem> Todo);
