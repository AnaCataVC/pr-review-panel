using System.Text.Json;
using System.Text.Json.Nodes;
using PrReviewPanel.Core;
using static PrReviewPanel.Tests.TestFixtures;

namespace PrReviewPanel.Tests;

public class GhClientParseTests
{
    private static JsonObject BaseNode(int number = 42, string title = "feat: parser", bool isDraft = false) => new()
    {
        ["repository"] = new JsonObject { ["name"] = "pr-review-panel" },
        ["number"] = number,
        ["title"] = title,
        ["url"] = $"https://github.com/org/pr-review-panel/pull/{number}",
        ["author"] = new JsonObject { ["login"] = "alice", ["__typename"] = "User" },
        ["isDraft"] = isDraft,
        ["createdAt"] = T0.ToString("O"),
        ["updatedAt"] = At(2).ToString("O"),
    };

    private static Models.PullRequest Parse(JsonObject node, string login = Me)
    {
        using var doc = JsonDocument.Parse(node.ToJsonString());
        return GhClient.ParsePr(doc.RootElement, login);
    }

    [Fact]
    public void ParsePr_maps_core_fields_labels_commits_and_review_decision()
    {
        var node = BaseNode(number: 17, title: "fix: tray icon");
        node["reviewDecision"] = "APPROVED";
        node["labels"] = new JsonObject
        {
            ["nodes"] = new JsonArray(
                new JsonObject { ["name"] = "bug" },
                new JsonObject { ["name"] = "ui" }),
        };
        node["commits"] = new JsonObject
        {
            ["nodes"] = new JsonArray(
                new JsonObject { ["commit"] = new JsonObject { ["committedDate"] = At(3).ToString("O") } }),
        };

        var pr = Parse(node);

        Assert.Equal("pr-review-panel#17", pr.Key);
        Assert.Equal("fix: tray icon", pr.Title);
        Assert.Equal("https://github.com/org/pr-review-panel/pull/17", pr.Url);
        Assert.Equal("alice", pr.Author.Login);
        Assert.False(pr.Author.IsBot);
        Assert.False(pr.IsDraft);
        Assert.Equal(T0, pr.CreatedAt);
        Assert.Equal(At(2), pr.UpdatedAt);
        Assert.Equal(["bug", "ui"], pr.Labels);
        Assert.Equal(At(3), pr.LastCommitAt);
        Assert.Equal("APPROVED", pr.ReviewDecision);
    }

    [Fact]
    public void ParsePr_maps_user_and_team_review_requests()
    {
        var node = BaseNode();
        node["reviewRequests"] = new JsonObject
        {
            ["nodes"] = new JsonArray(
                new JsonObject { ["requestedReviewer"] = new JsonObject { ["login"] = "me" } },
                new JsonObject { ["requestedReviewer"] = new JsonObject { ["name"] = "core-team" } },
                new JsonObject { ["requestedReviewer"] = null }),
        };

        var pr = Parse(node);

        Assert.Equal(["me", "@core-team"], pr.PendingReviewers);
    }

    [Fact]
    public void ParsePr_picks_latest_review_request_event_for_target_login_ignoring_others_and_teams()
    {
        var node = BaseNode();
        node["timelineItems"] = new JsonObject
        {
            ["nodes"] = new JsonArray(
                new JsonObject
                {
                    ["createdAt"] = At(1).ToString("O"),
                    ["requestedReviewer"] = new JsonObject { ["login"] = "ME" },
                },
                new JsonObject
                {
                    ["createdAt"] = At(4).ToString("O"),
                    ["requestedReviewer"] = new JsonObject { ["login"] = "someone-else" },
                },
                new JsonObject
                {
                    ["createdAt"] = At(5).ToString("O"),
                    ["requestedReviewer"] = new JsonObject(), // team request carries no user login
                },
                new JsonObject
                {
                    ["createdAt"] = At(3).ToString("O"),
                    ["requestedReviewer"] = new JsonObject { ["login"] = "me" },
                }),
        };

        var pr = Parse(node, Me);

        Assert.Equal(At(3), pr.ReviewRequestedAt);
    }

    [Fact]
    public void ParsePr_skips_unsubmitted_reviews_and_identifies_bots_and_ghost_authors()
    {
        var node = BaseNode();
        node["author"] = null; // deleted GitHub user
        node["reviews"] = new JsonObject
        {
            ["nodes"] = new JsonArray(
                new JsonObject
                {
                    ["author"] = new JsonObject { ["login"] = "me", ["__typename"] = "User" },
                    ["state"] = "PENDING",
                    ["submittedAt"] = null,
                },
                new JsonObject
                {
                    ["author"] = new JsonObject { ["login"] = "copilot", ["__typename"] = "Bot" },
                    ["state"] = "COMMENTED",
                    ["submittedAt"] = At(2).ToString("O"),
                },
                new JsonObject
                {
                    ["author"] = null,
                    ["state"] = "APPROVED",
                    ["submittedAt"] = At(3).ToString("O"),
                }),
        };

        var pr = Parse(node);

        Assert.Equal("ghost", pr.Author.Login);
        Assert.False(pr.Author.IsBot);
        Assert.Equal(2, pr.Reviews.Count);
        Assert.True(pr.Reviews[0].Author.IsBot);
        Assert.Equal("copilot", pr.Reviews[0].Author.Login);
        Assert.Equal("ghost", pr.Reviews[1].Author.Login);
        Assert.Equal("APPROVED", pr.Reviews[1].State);
    }

    [Fact]
    public void ParsePr_extracts_review_threads_with_last_comment_or_null_when_empty()
    {
        var node = BaseNode();
        node["reviewThreads"] = new JsonObject
        {
            ["nodes"] = new JsonArray(
                new JsonObject
                {
                    ["isResolved"] = false,
                    ["comments"] = new JsonObject
                    {
                        ["nodes"] = new JsonArray(
                            new JsonObject
                            {
                                ["author"] = new JsonObject { ["login"] = "bob", ["__typename"] = "User" },
                                ["createdAt"] = At(4).ToString("O"),
                            }),
                    },
                },
                new JsonObject
                {
                    ["isResolved"] = true,
                    ["comments"] = new JsonObject { ["nodes"] = new JsonArray() },
                }),
        };

        var pr = Parse(node);

        Assert.Equal(2, pr.Threads.Count);
        Assert.False(pr.Threads[0].IsResolved);
        Assert.Equal("bob", pr.Threads[0].LastComment?.Author.Login);
        Assert.Equal(At(4), pr.Threads[0].LastComment?.CreatedAt);
        Assert.True(pr.Threads[1].IsResolved);
        Assert.Null(pr.Threads[1].LastComment);
    }

    [Fact]
    public void ParsePr_handles_missing_optional_connections_and_null_review_decision()
    {
        var node = BaseNode(isDraft: true);
        node["reviewDecision"] = null;

        var pr = Parse(node);

        Assert.True(pr.IsDraft);
        Assert.Null(pr.ReviewDecision);
        Assert.Null(pr.LastCommitAt);
        Assert.Null(pr.ReviewRequestedAt);
        Assert.Empty(pr.Labels);
        Assert.Empty(pr.PendingReviewers);
        Assert.Empty(pr.Reviews);
        Assert.Empty(pr.Comments);
        Assert.Empty(pr.Threads);
    }

    [Fact]
    public void ParseAuthStatus_extracts_accounts_active_flag_and_deduplicates()
    {
        const string sample = """
            github.com
              ✓ Logged in to github.com account CataVillalobosC (keyring)
              - Active account: true
              - Git operations protocol: https

              ✓ Logged in to github.com account AnaCataVC (keyring)
              - Active account: false

              ✓ Logged in to ghe.example.com account corp_user (keyring)
              - Active account: true

              ✓ Logged in to github.com account catavillalobosc (oauth_token)
              - Active account: false
            """;

        var accounts = GhClient.ParseAuthStatus(sample);

        Assert.Equal(2, accounts.Count);
        Assert.Equal(new GhAccount("CataVillalobosC", true), accounts[0]);
        Assert.Equal(new GhAccount("AnaCataVC", false), accounts[1]);
    }

    [Fact]
    public void ParseAuthStatus_returns_empty_when_not_logged_in()
    {
        Assert.Empty(GhClient.ParseAuthStatus("You are not logged into any GitHub hosts."));
    }

    [Theory]
    [InlineData("SUCCESS", Models.CiStatus.Success)]
    [InlineData("FAILURE", Models.CiStatus.Failure)]
    [InlineData("ERROR", Models.CiStatus.Failure)]
    [InlineData("PENDING", Models.CiStatus.Pending)]
    [InlineData("EXPECTED", Models.CiStatus.Pending)]
    [InlineData(null, Models.CiStatus.None)]
    public void ParsePr_maps_statusCheckRollup_state(string? state, Models.CiStatus expected)
    {
        var node = BaseNode();
        node["commits"] = new JsonObject
        {
            ["nodes"] = new JsonArray(
                new JsonObject
                {
                    ["commit"] = new JsonObject
                    {
                        ["committedDate"] = At(3).ToString("O"),
                        ["statusCheckRollup"] = state is null ? null : new JsonObject { ["state"] = state },
                    },
                }),
        };

        var pr = Parse(node);

        Assert.Equal(expected, pr.CiStatus);
    }

    [Fact]
    public void ParsePr_defaults_ci_status_to_none_when_rollup_missing()
    {
        var node = BaseNode();
        node["commits"] = new JsonObject
        {
            ["nodes"] = new JsonArray(
                new JsonObject { ["commit"] = new JsonObject { ["committedDate"] = At(3).ToString("O") } }),
        };

        var pr = Parse(node);

        Assert.Equal(Models.CiStatus.None, pr.CiStatus);
    }
}
