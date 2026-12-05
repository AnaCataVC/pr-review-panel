using PrReviewPanel.Models;

namespace PrReviewPanel.Tests;

internal static class TestFixtures
{
    public const string Me = "me";
    public static readonly DateTimeOffset T0 = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    public static DateTimeOffset At(int hours) => T0.AddHours(hours);
    public static Actor A(string login, bool bot = false) => new(login, bot);

    public static PullRequest Pr(
        string author = "other",
        bool draft = false,
        string title = "feat: something",
        string[]? labels = null,
        string[]? pending = null,
        Review[]? reviews = null,
        Comment[]? comments = null,
        ReviewThread[]? threads = null,
        DateTimeOffset? lastCommit = null,
        int number = 1,
        string? reviewDecision = null,
        DateTimeOffset? reviewRequestedAt = null,
        DateTimeOffset? updatedAt = null) =>
        new("repo", number, title, $"https://github.com/org/repo/pull/{number}", A(author), draft, T0, updatedAt ?? At(1),
            labels ?? [], pending ?? [], reviews ?? [], comments ?? [], threads ?? [], lastCommit ?? T0, reviewRequestedAt, reviewDecision);

    public static Review R(string who, string state, int h, bool bot = false) => new(A(who, bot), state, At(h));
    public static Comment C(string who, int h, bool bot = false) => new(A(who, bot), At(h));
}
