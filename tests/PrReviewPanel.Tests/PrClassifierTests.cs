using PrReviewPanel.Core;
using PrReviewPanel.Models;
using static PrReviewPanel.Tests.TestFixtures;

namespace PrReviewPanel.Tests;

public class PrClassifierTests
{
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
        var pr = Pr(number: 10, author: Me, reviews: [R("a", "APPROVED", 2)], reviewDecision: "REVIEW_REQUIRED");
        Assert.Equal(PrReviewStatus.Pending, PrClassifier.ReviewStatusOf(pr));
    }

    [Fact]
    public void Review_decision_review_required_with_comment_returns_commented()
    {
        var pr = Pr(author: Me, reviews: [R("a", "APPROVED", 2), R("b", "COMMENTED", 3)], reviewDecision: "REVIEW_REQUIRED");
        Assert.Equal(PrReviewStatus.Commented, PrClassifier.ReviewStatusOf(pr));
    }

    [Fact]
    public void Review_decision_overrides_when_reviews_are_empty_or_truncated()
    {
        Assert.Equal(PrReviewStatus.Approved, PrClassifier.ReviewStatusOf(Pr(reviewDecision: "APPROVED")));
        Assert.Equal(PrReviewStatus.ChangesRequested, PrClassifier.ReviewStatusOf(Pr(reviews: [R("a", "APPROVED", 2)], reviewDecision: "CHANGES_REQUESTED")));
    }

    [Fact]
    public void Review_status_ignores_bots_and_pr_author_reviews()
    {
        var pr = Pr(author: Me, reviews: [R(Me, "COMMENTED", 2), R("ci-bot", "APPROVED", 3, bot: true)]);
        Assert.Equal(PrReviewStatus.Pending, PrClassifier.ReviewStatusOf(pr));
    }

    [Fact]
    public void Review_status_keeps_decisive_verdict_over_later_nit_comment_per_reviewer()
    {
        var approvedWithNit = Pr(reviews: [R("rev", "APPROVED", 2), R("rev", "COMMENTED", 3)]);
        var resolvedChanges = Pr(reviews: [R("rev", "CHANGES_REQUESTED", 2), R("rev", "APPROVED", 3), R("rev", "COMMENTED", 4)]);
        Assert.Equal(PrReviewStatus.Approved, PrClassifier.ReviewStatusOf(approvedWithNit));
        Assert.Equal(PrReviewStatus.Approved, PrClassifier.ReviewStatusOf(resolvedChanges));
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

    [Fact]
    public void Ready_to_merge_excludes_hold_labels_and_orders_clean_before_pending_then_newest()
    {
        var prs = new[]
        {
            Pr(number: 1, author: Me, labels: [" On-Hold "], reviews: [R("a", "APPROVED", 2)], updatedAt: At(9)),
            Pr(number: 2, author: Me, reviews: [R("a", "APPROVED", 2)], threads: [new ReviewThread(false, C("b", 3))], updatedAt: At(8)),
            Pr(number: 3, author: Me, reviews: [R("a", "APPROVED", 2)], updatedAt: At(4)),
            Pr(number: 4, author: Me, reviews: [R("a", "APPROVED", 2)], updatedAt: At(6)),
        };
        var snap = PrClassifier.Classify(prs, Me, At(10));
        Assert.Equal([4, 3, 2], snap.ReadyToMergeList.Select(a => a.Pr.Number));

        var legacySnap = new Snapshot(At(10), Me, [], [], [], ReadyToMerge: null);
        Assert.Empty(legacySnap.ReadyToMergeList);
    }

    [Fact]
    public void Hold_overrides_existing_approval_while_preserving_verdict()
    {
        var pr = Pr(draft: true, reviews: [R(Me, "APPROVED", 2)], lastCommit: At(3));
        var item = PrClassifier.ClassifyReviewer(pr, Me);
        Assert.Equal(ReviewerAction.Hold, item.Action);
        Assert.Equal(Verdict.Approved, item.Verdict);
        Assert.Equal(At(2), item.MyLastReviewAt);
    }

    [Fact]
    public void Author_top_level_comment_triggers_re_review_while_bot_thread_reply_does_not()
    {
        var authorCommented = Pr(author: "alice", reviews: [R(Me, "CHANGES_REQUESTED", 2)], lastCommit: At(1), comments: [C("alice", 3)]);
        var botReplied = Pr(author: "alice", reviews: [R(Me, "CHANGES_REQUESTED", 2)], lastCommit: At(1),
            threads: [new ReviewThread(false, C("ci-bot", 3, bot: true))]);

        Assert.Equal(ReviewerAction.ReReview, PrClassifier.ClassifyReviewer(authorCommented, Me).Action);
        Assert.Equal(ReviewerAction.WaitingOnAuthor, PrClassifier.ClassifyReviewer(botReplied, Me).Action);
    }

    [Fact]
    public void Bot_reviews_and_bot_comments_do_not_mark_authored_pr_as_pending()
    {
        var pr = Pr(
            author: Me,
            lastCommit: At(1),
            reviews: [R("lint-bot", "CHANGES_REQUESTED", 3, bot: true)],
            comments: [C("preview-bot", 4, bot: true)]);
        var item = PrClassifier.ClassifyAuthored(pr, Me);
        Assert.False(item.PendingMyResponse);
        Assert.Empty(item.Reasons);
    }

    [Fact]
    public void Classification_matches_login_case_insensitively()
    {
        var authored = Pr(number: 1, author: "ME", comments: [C("me", 3)], lastCommit: At(1));
        var reviewing = Pr(number: 2, author: "other", pending: ["Me"], reviews: [R("mE", "APPROVED", 2)]);
        var snap = PrClassifier.Classify([authored, reviewing], "me", At(5));

        Assert.Single(snap.Author);
        Assert.False(snap.Author[0].PendingMyResponse);
        Assert.Single(snap.Reviewer);
        Assert.Equal(Verdict.Approved, snap.Reviewer[0].Verdict);
    }

    [Fact]
    public void Todo_orders_items_of_same_kind_oldest_first_using_review_requested_at()
    {
        var prs = new[]
        {
            Pr(number: 1, pending: [Me], reviewRequestedAt: At(4)),
            Pr(number: 2, pending: [Me], reviewRequestedAt: At(1)),
            Pr(number: 3, pending: [Me], reviewRequestedAt: null), // falls back to CreatedAt (T0)
        };
        var snap = PrClassifier.Classify(prs, Me, At(6));
        Assert.Equal([3, 2, 1], snap.Todo.Select(t => t.Pr.Number));
    }

    [Fact]
    public void Top_level_comment_by_me_counts_as_commented_only_and_detects_author_reply()
    {
        var waiting = Pr(author: "alice", pending: [Me], comments: [C(Me, 2)], lastCommit: At(1));
        var waitingItem = PrClassifier.ClassifyReviewer(waiting, Me);
        Assert.Equal(Verdict.CommentedOnly, waitingItem.Verdict);
        Assert.Equal(ReviewerAction.WaitingOnAuthor, waitingItem.Action);
        Assert.Equal(At(2), waitingItem.MyLastReviewAt);

        var replied = Pr(author: "alice", comments: [C(Me, 2), C("alice", 3)], lastCommit: At(1));
        var snap = PrClassifier.Classify([replied], Me, At(5));
        Assert.Single(snap.Reviewer);
        Assert.Equal(Verdict.CommentedOnly, snap.Reviewer[0].Verdict);
        Assert.Equal(ReviewerAction.ReReview, snap.Reviewer[0].Action);
    }

    [Fact]
    public void Review_status_treats_human_non_author_top_level_comment_as_commented()
    {
        Assert.Equal(PrReviewStatus.Commented,
            PrClassifier.ReviewStatusOf(Pr(author: "alice", comments: [C("bob", 2)])));
        Assert.Equal(PrReviewStatus.Commented,
            PrClassifier.ReviewStatusOf(Pr(author: "alice", comments: [C("bob", 2)], reviewDecision: "REVIEW_REQUIRED")));
        Assert.Equal(PrReviewStatus.Pending,
            PrClassifier.ReviewStatusOf(Pr(author: "alice", comments: [C("alice", 2), C("ci-bot", 3, bot: true)])));
    }
}
