using System;
using System.Collections.Generic;

namespace PrReviewPanel.Models;

public sealed record Actor(string Login, bool IsBot);

public sealed record Review(Actor Author, string State, DateTimeOffset SubmittedAt);

public sealed record Comment(Actor Author, DateTimeOffset CreatedAt);

public sealed record ReviewThread(bool IsResolved, Comment? LastComment);

/// <summary>Aggregated CI check state on the latest commit of a PR.</summary>
public enum CiStatus { None, Success, Pending, Failure }

/// <summary>An open pull request as returned by the GraphQL search, before classification.</summary>
public sealed record PullRequest(
    string Repo,
    int Number,
    string Title,
    string Url,
    Actor Author,
    bool IsDraft,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<string> Labels,
    IReadOnlyList<string> PendingReviewers,
    IReadOnlyList<Review> Reviews,
    IReadOnlyList<Comment> Comments,
    IReadOnlyList<ReviewThread> Threads,
    DateTimeOffset? LastCommitAt,
    DateTimeOffset? ReviewRequestedAt,
    string? ReviewDecision = null,
    CiStatus CiStatus = CiStatus.None)
{
    public string Key => $"{Repo}#{Number}";
}
