using PrReviewPanel.Core;
using PrReviewPanel.Models;

namespace PrReviewPanel.Tests;

public class PrClassifierTests
{
    private const string Me = "me";
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset At(int hours) => T0.AddHours(hours);
    private static Actor A(string login, bool bot = false) => new(login, bot);

    private static PullRequest Pr(
        string author = "other",
        bool draft = false,
        string title = "feat: something",
        string[]? labels = null,
        string[]? pending = null,
        Review[]? reviews = null,
        Comment[]? comments = null,
        ReviewThread[]? threads = null,
        DateTimeOffset? lastCommit = null,
        int number = 1) =>
        new("repo", number, title, $"https://github.com/org/repo/pull/{number}", A(author), draft, T0, At(1),
            labels ?? [], pending ?? [], reviews ?? [], comments ?? [], threads ?? [], lastCommit ?? T0, null);

    private static Review R(string who, string state, int h) => new(A(who), state, At(h));
    private static Comment C(string who, int h, bool bot = false) => new(A(who, bot), At(h));

    // ---- reviewer side ----

    [Fact]
    public void Requested_without_any_review_of_mine_asks_for_a_fresh_review()
    {
        var r = PrClassifier.ClassifyReviewer(Pr(pending: [Me]), Me);
        Assert.Equal(ReviewerAction.Review, r.Action);
        Assert.Equal(Verdict.NoReview, r.Verdict);
    }

    [Fact]
    public void A_comment_only_review_counts_as_reviewed()
    {
        var r = PrClassifier.ClassifyReviewer(Pr(reviews: [R(Me, "COMMENTED", 2)], lastCommit: At(1)), Me);
        Assert.Equal(Verdict.CommentedOnly, r.Verdict);
        Assert.Equal(ReviewerAction.WaitingOnAuthor, r.Action);
    }

    [Fact]
    public void Draft_is_a_hold_even_without_my_review()
    {
        var r = PrClassifier.ClassifyReviewer(Pr(draft: true, pending: [Me]), Me);
        Assert.Equal(ReviewerAction.Hold, r.Action);
    }

    [Theory]
    [InlineData("WIP: refactor", null)]
    [InlineData("[WIP] refactor", null)]
    [InlineData("feat: x", "do not review")]
    public void Wip_title_or_hold_label_is_a_hold(string title, string? label)
    {
        var r = PrClassifier.ClassifyReviewer(Pr(title: title, labels: label is null ? [] : [label], pending: [Me]), Me);
        Assert.Equal(ReviewerAction.Hold, r.Action);
    }

    [Fact]
    public void A_later_comment_does_not_revoke_my_approval()
    {
        var pr = Pr(reviews: [R(Me, "APPROVED", 2), R(Me, "COMMENTED", 3)], lastCommit: At(4));
        var r = PrClassifier.ClassifyReviewer(pr, Me);
        Assert.Equal(Verdict.Approved, r.Verdict);
        Assert.Equal(ReviewerAction.Approved, r.Action);
    }

    [Fact]
    public void Changes_requested_then_author_commits_asks_for_re_review()
    {
        var pr = Pr(reviews: [R(Me, "CHANGES_REQUESTED", 2)], lastCommit: At(3));
        Assert.Equal(ReviewerAction.ReReview, PrClassifier.ClassifyReviewer(pr, Me).Action);
    }

    [Fact]
    public void Comment_only_then_author_replies_in_a_thread_asks_for_re_review()
    {
        var pr = Pr(reviews: [R(Me, "COMMENTED", 2)], lastCommit: At(1),
            threads: [new ReviewThread(false, C("other", 3))]);
        Assert.Equal(ReviewerAction.ReReview, PrClassifier.ClassifyReviewer(pr, Me).Action);
    }

    [Fact]
    public void Activity_from_someone_other_than_the_author_does_not_trigger_re_review()
    {
        var pr = Pr(reviews: [R(Me, "CHANGES_REQUESTED", 2)], lastCommit: At(1), comments: [C("third", 3)]);
        Assert.Equal(ReviewerAction.WaitingOnAuthor, PrClassifier.ClassifyReviewer(pr, Me).Action);
    }

    [Fact]
    public void Only_mentioned_PRs_are_not_reviewer_PRs()
    {
        var snap = PrClassifier.Classify([Pr(reviews: [R("third", "APPROVED", 2)])], Me, At(5));
        Assert.Empty(snap.Reviewer);
    }

    // ---- author side ----

    [Fact]
    public void Changes_requested_after_my_last_commit_is_pending()
    {
        var a = PrClassifier.ClassifyAuthored(Pr(author: Me, reviews: [R("rev", "CHANGES_REQUESTED", 3)], lastCommit: At(2)), Me);
        Assert.True(a.PendingMyResponse);
    }

    [Fact]
    public void Changes_requested_before_my_last_commit_is_not_pending()
    {
        var a = PrClassifier.ClassifyAuthored(Pr(author: Me, reviews: [R("rev", "CHANGES_REQUESTED", 2)], lastCommit: At(3)), Me);
        Assert.False(a.PendingMyResponse);
    }

    [Fact]
    public void Changes_requested_later_approved_by_the_same_reviewer_is_not_pending()
    {
        var pr = Pr(author: Me, reviews: [R("rev", "CHANGES_REQUESTED", 3), R("rev", "APPROVED", 4)], lastCommit: At(2));
        Assert.False(PrClassifier.ClassifyAuthored(pr, Me).PendingMyResponse);
    }

    [Fact]
    public void Unresolved_threads_count_only_when_the_last_word_is_someone_elses()
    {
        var pr = Pr(author: Me, threads:
        [
            new ReviewThread(false, C("rev", 2)),
            new ReviewThread(false, C(Me, 3)),
            new ReviewThread(true, C("rev", 4)),
            new ReviewThread(false, C("ci-bot", 5, bot: true)),
        ]);
        var a = PrClassifier.ClassifyAuthored(pr, Me);
        Assert.Equal(1, a.UnresolvedThreadsAwaitingMe);
        Assert.True(a.PendingMyResponse);
    }

    [Fact]
    public void A_comment_after_my_latest_activity_is_pending_but_one_before_is_not()
    {
        var after = Pr(author: Me, lastCommit: At(1), comments: [C(Me, 2), C("rev", 3)]);
        var before = Pr(author: Me, lastCommit: At(1), comments: [C("rev", 2), C(Me, 3)]);
        Assert.True(PrClassifier.ClassifyAuthored(after, Me).PendingMyResponse);
        Assert.False(PrClassifier.ClassifyAuthored(before, Me).PendingMyResponse);
    }

    [Fact]
    public void A_comment_followed_by_the_same_persons_approval_is_not_pending()
    {
        var pr = Pr(author: Me, lastCommit: At(1), comments: [C("rev", 2)], reviews: [R("rev", "APPROVED", 3)]);
        Assert.False(PrClassifier.ClassifyAuthored(pr, Me).PendingMyResponse);
    }

    // ---- to-do list ----

    [Fact]
    public void Todo_is_ordered_respond_then_re_review_then_review()
    {
        var prs = new[]
        {
            Pr(number: 1, pending: [Me]),
            Pr(number: 2, reviews: [R(Me, "CHANGES_REQUESTED", 2)], lastCommit: At(3)),
            Pr(number: 3, author: Me, threads: [new ReviewThread(false, C("rev", 2))]),
        };
        var snap = PrClassifier.Classify(prs, Me, At(5));
        Assert.Equal([TodoKind.Respond, TodoKind.ReReview, TodoKind.Review], snap.Todo.Select(t => t.Kind));
    }

    // ---- review status & ready to merge ----

    [Fact]
    public void Review_status_reflects_draft_changes_requested_approved_commented_and_pending()
    {
        Assert.Equal(PrReviewStatus.Draft, PrClassifier.ReviewStatusOf(Pr(draft: true, reviews: [R("rev", "APPROVED", 2)])));
        Assert.Equal(PrReviewStatus.ChangesRequested, PrClassifier.ReviewStatusOf(Pr(reviews: [R("a", "APPROVED", 2), R("b", "CHANGES_REQUESTED", 3)])));
        Assert.Equal(PrReviewStatus.Approved, PrClassifier.ReviewStatusOf(Pr(reviews: [R("a", "APPROVED", 2)])));
        Assert.Equal(PrReviewStatus.Commented, PrClassifier.ReviewStatusOf(Pr(reviews: [R("a", "COMMENTED", 2)])));
        Assert.Equal(PrReviewStatus.Pending, PrClassifier.ReviewStatusOf(Pr()));
    }

    [Fact]
    public void Review_decision_review_required_keeps_status_non_approved()
    {
        var pr = new PullRequest("repo", 10, "feat: x", "https://github.com/org/repo/pull/10", A(Me), false, T0, At(1),
            [], [], [R("a", "APPROVED", 2)], [], [], T0, null, "REVIEW_REQUIRED");
        Assert.Equal(PrReviewStatus.Pending, PrClassifier.ReviewStatusOf(pr));
    }

    [Fact]
    public void Ready_to_merge_includes_only_non_hold_approved_authored_PRs()
    {
        var prs = new[]
        {
            Pr(number: 1, author: Me, reviews: [R("a", "APPROVED", 2)]),
            Pr(number: 2, author: Me, draft: true, reviews: [R("a", "APPROVED", 2)]),
            Pr(number: 3, author: Me, title: "WIP: hold", reviews: [R("a", "APPROVED", 2)]),
            Pr(number: 4, author: Me, reviews: [R("a", "APPROVED", 2), R("b", "CHANGES_REQUESTED", 3)]),
            Pr(number: 5, author: "other", reviews: [R(Me, "APPROVED", 2)]),
        };
        var snap = PrClassifier.Classify(prs, Me, At(5));
        Assert.Single(snap.ReadyToMergeList);
        Assert.Equal(1, snap.ReadyToMergeList[0].Pr.Number);
    }
}
