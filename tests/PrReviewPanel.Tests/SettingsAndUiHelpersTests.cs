using PrReviewPanel.Core;
using PrReviewPanel.Models;
using static PrReviewPanel.Tests.TestFixtures;

namespace PrReviewPanel.Tests;

public class SettingsAndUiHelpersTests
{
    [Fact]
    public void SafeRefreshMinutes_clamps_out_of_range_values()
    {
        Assert.Equal(15, new Settings().SafeRefreshMinutes);
        Assert.Equal(2, new Settings { RefreshMinutes = 0 }.SafeRefreshMinutes);
        Assert.Equal(2, new Settings { RefreshMinutes = -10 }.SafeRefreshMinutes);
        Assert.Equal(45, new Settings { RefreshMinutes = 45 }.SafeRefreshMinutes);
        Assert.Equal(240, new Settings { RefreshMinutes = 999 }.SafeRefreshMinutes);
    }

    [Fact]
    public void Settings_defaults_enable_notifications_and_open_window_on_startup()
    {
        var defaults = new Settings();
        Assert.False(defaults.StartMinimized);
        Assert.True(defaults.NotificationsEnabled);
        Assert.Equal("lavender", defaults.AccentPalette);
        Assert.Equal("", defaults.CustomAccentHex);
        Assert.Equal("", defaults.CustomAccentLightHex);
        Assert.Equal("", defaults.CustomAccentDarkHex);
    }

    [Fact]
    public void AccentPalettes_normalizes_keys_parses_hex_and_resolves_light_dark_tokens()
    {
        Assert.Equal("lavender", AccentPalettes.NormalizeKey(null));
        Assert.Equal("lavender", AccentPalettes.NormalizeKey("unknown"));
        Assert.Equal("mint", AccentPalettes.NormalizeKey(" MINT "));
        Assert.Equal("custom", AccentPalettes.NormalizeKey("custom"));

        Assert.True(AccentPalettes.TryParseHex("#10B981", out var color));
        Assert.Equal("#10B981", AccentPalettes.FormatHex(color));
        Assert.True(AccentPalettes.TryParseHex("3b82f6", out var noHash));
        Assert.Equal("#3B82F6", AccentPalettes.FormatHex(noHash));
        Assert.False(AccentPalettes.TryParseHex("#123", out _));
        Assert.False(AccentPalettes.TryParseHex("not-a-color", out _));

        var light = AccentPalettes.Resolve("mint", "", dark: false);
        var dark = AccentPalettes.Resolve("mint", "", dark: true);
        Assert.NotEqual(light.AccentHex, dark.AccentHex);

        // Independent light and dark custom hex colors resolve separately.
        var splitLight = AccentPalettes.Resolve("custom", "#0EA5E9", "#F43F5E", "", dark: false);
        var splitDark = AccentPalettes.Resolve("custom", "#0EA5E9", "#F43F5E", "", dark: true);
        Assert.NotEqual(splitLight.AccentHex, splitDark.AccentHex);
        Assert.Equal(AccentPalettes.DeriveFromColor(AccentPalettes.ColorFromHex("#0EA5E9"), dark: false), splitLight);
        Assert.Equal(AccentPalettes.DeriveFromColor(AccentPalettes.ColorFromHex("#F43F5E"), dark: true), splitDark);

        // Legacy single custom hex acts as fallback when mode-specific colors are empty.
        var legacyLight = AccentPalettes.Resolve("custom", "", "", "#FF6600", dark: false);
        Assert.Equal(AccentPalettes.DeriveFromColor(AccentPalettes.ColorFromHex("#FF6600"), dark: false), legacyLight);

        // Invalid custom hex falls back gracefully to default lavender preset.
        var fallback = AccentPalettes.Resolve("custom", "bad", "bad", "", dark: false);
        var lavender = AccentPalettes.Resolve("lavender", "", dark: false);
        Assert.Equal(lavender, fallback);
    }

    [Fact]
    public void Ago_formats_minutes_hours_days_and_clamps_sub_minute_or_future_deltas()
    {
        var now = At(100);
        Assert.Equal("hace 1 min", MainWindow.Ago(now.AddMinutes(5), now));
        Assert.Equal("hace 1 min", MainWindow.Ago(now.AddSeconds(-20), now));
        Assert.Equal("hace 42 min", MainWindow.Ago(now.AddMinutes(-42), now));
        Assert.Equal("hace 5 h", MainWindow.Ago(now.AddHours(-5), now));
        Assert.Equal("hace 3 d", MainWindow.Ago(now.AddDays(-3), now));
    }

    [Fact]
    public void KindLabel_and_ReviewStatusLabel_map_all_enum_values()
    {
        Assert.Equal("Responder", MainWindow.KindLabel(TodoKind.Respond));
        Assert.Equal("Re-review", MainWindow.KindLabel(TodoKind.ReReview));
        Assert.Equal("Revisar", MainWindow.KindLabel(TodoKind.Review));

        Assert.Equal("Aprobado", MainWindow.ReviewStatusLabel(PrReviewStatus.Approved));
        Assert.Equal("Cambios pedidos", MainWindow.ReviewStatusLabel(PrReviewStatus.ChangesRequested));
        Assert.Equal("Comentado", MainWindow.ReviewStatusLabel(PrReviewStatus.Commented));
        Assert.Equal("Draft", MainWindow.ReviewStatusLabel(PrReviewStatus.Draft));
        Assert.Equal("Pendiente", MainWindow.ReviewStatusLabel(PrReviewStatus.Pending));
    }

    [Fact]
    public void CiStatusLabel_and_CiBadgeLabel_map_all_enum_values()
    {
        Assert.Equal("OK", MainWindow.CiStatusLabel(CiStatus.Success));
        Assert.Equal("Falló", MainWindow.CiStatusLabel(CiStatus.Failure));
        Assert.Equal("Corriendo", MainWindow.CiStatusLabel(CiStatus.Pending));
        Assert.Equal("—", MainWindow.CiStatusLabel(CiStatus.None));

        Assert.Equal("CI OK", MainWindow.CiBadgeLabel(CiStatus.Success));
        Assert.Equal("CI falló", MainWindow.CiBadgeLabel(CiStatus.Failure));
        Assert.Equal("CI …", MainWindow.CiBadgeLabel(CiStatus.Pending));
        Assert.Equal("", MainWindow.CiBadgeLabel(CiStatus.None));
    }

    [Fact]
    public void AuthorRow_summarizes_latest_human_reviews_and_formats_status_and_pending()
    {
        var pr = Pr(
            number: 9,
            author: Me,
            pending: ["alice", "@infra"],
            reviews:
            [
                R(Me, "COMMENTED", 1),
                R("ci-bot", "COMMENTED", 2, bot: true),
                R("bob", "APPROVED", 2),
                R("bob", "COMMENTED", 3), // nit after approval keeps decisive APPROVED
                R("carol", "CHANGES_REQUESTED", 3),
                R("dave", "DISMISSED", 4),
                R("erin", "COMMENTED", 5),
            ]);
        var item = new AuthorItem(pr, true, 1, ["1 hilo sin resolver"], PrReviewStatus.ChangesRequested);
        var row = new MainWindow.AuthorRow(item, Me, At(7));

        Assert.Equal("repo#9", row.Ref);
        Assert.Equal("https://github.com/org/repo/pull/9", ((MainWindow.IPrRow)row).Url.AbsoluteUri);
        Assert.Equal("Cambios pedidos", row.ReviewStatus);
        Assert.Equal("—", row.Ci);
        Assert.Equal("Responder: 1 hilo sin resolver", row.Status);
        Assert.Equal("alice, @infra", row.Pending);
        Assert.Equal("bob aprobó · carol pidió cambios · dave (descartada) · erin comentó", row.Reviews);

        var cleanDraft = Pr(author: Me, draft: true);
        var draftRow = new MainWindow.AuthorRow(new AuthorItem(cleanDraft, false, 0, [], PrReviewStatus.Draft), Me, At(2));
        Assert.Equal("Draft", draftRow.Status);
        Assert.Equal("—", draftRow.Pending);
        Assert.Equal("Sin reviews aún", draftRow.Reviews);
    }

    [Fact]
    public void ReviewerRow_maps_verdict_action_and_review_status_labels()
    {
        var pr = Pr(number: 12, author: "alice", updatedAt: At(2));
        var item = new ReviewerItem(pr, Verdict.ChangesRequested, At(1), true, ReviewerAction.ReReview, "Pediste cambios y el autor respondió", PrReviewStatus.ChangesRequested);
        var row = new MainWindow.ReviewerRow(item, At(5));

        Assert.Equal("repo#12", row.Ref);
        Assert.Equal("alice", row.Author);
        Assert.Equal("Cambios pedidos", row.ReviewStatus);
        Assert.Equal("—", row.Ci);
        Assert.Equal("Pediste cambios", row.Verdict);
        Assert.Equal("Re-review", row.Action);
        Assert.Equal("hace 3 h", row.Updated);
        Assert.Equal("https://github.com/org/repo/pull/12", ((MainWindow.IPrRow)row).Url.AbsoluteUri);
    }

    [Fact]
    public void TrayIconRenderer_renders_32x32_icon_for_null_zero_positive_overflow_and_error_states()
    {
        (int? Count, bool Error)[] cases = [(null, false), (0, false), (7, false), (150, false), (null, true)];
        foreach (var (count, error) in cases)
        {
            using var icon = TrayIconRenderer.Render(count, error);
            Assert.Equal(32, icon.Width);
            Assert.Equal(32, icon.Height);
        }
    }

    [Fact]
    public void WindowsStartup_toggles_registry_value_and_rejects_dotnet_host()
    {
        Assert.Null(WindowsStartup.FormatCommand(null));
        Assert.Null(WindowsStartup.FormatCommand("   "));
        Assert.Null(WindowsStartup.FormatCommand(@"C:\Program Files\dotnet\dotnet.exe"));
        Assert.Equal("\"D:\\Apps\\PrReviewPanel.exe\"", WindowsStartup.FormatCommand(@"D:\Apps\PrReviewPanel.exe"));
        Assert.Equal("\"D:\\Apps\\PrReviewPanel.exe\"", WindowsStartup.FormatCommand(" \"D:\\Apps\\PrReviewPanel.exe\" "));

        var testSubKey = $@"Software\PrReviewPanel_Test_{Guid.NewGuid():N}";
        try
        {
            Assert.False(WindowsStartup.IsEnabled(testSubKey, @"D:\Apps\PrReviewPanel.exe"));
            Assert.False(WindowsStartup.SetEnabled(true, testSubKey, @"C:\Program Files\dotnet\dotnet.exe"));

            using (var rawKey = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(testSubKey, writable: true))
                rawKey!.SetValue(WindowsStartup.ValueName, "   ", Microsoft.Win32.RegistryValueKind.String);
            Assert.False(WindowsStartup.IsEnabled(testSubKey, @"D:\Apps\PrReviewPanel.exe"));

            Assert.True(WindowsStartup.SetEnabled(true, testSubKey, @"D:\Apps\PrReviewPanel.exe"));
            Assert.True(WindowsStartup.IsEnabled(testSubKey, @"D:\Apps\PrReviewPanel.exe"));
            Assert.False(WindowsStartup.IsEnabled(testSubKey, @"E:\Moved\PrReviewPanel.exe"));

            Assert.True(WindowsStartup.SetEnabled(false, testSubKey, @"D:\Apps\PrReviewPanel.exe"));
            Assert.False(WindowsStartup.IsEnabled(testSubKey, @"D:\Apps\PrReviewPanel.exe"));
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(testSubKey, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void MatchesFilter_matches_case_insensitively_across_fields_and_ignores_blank_queries()
    {
        Assert.True(MainWindow.MatchesFilter(null, "repo#1", "Fix login"));
        Assert.True(MainWindow.MatchesFilter("   ", "repo#1", "Fix login"));
        Assert.True(MainWindow.MatchesFilter("LOGIN", "repo#1", "Fix login", "alice"));
        Assert.True(MainWindow.MatchesFilter("alice", "repo#1", "Fix login", "alice"));
        Assert.False(MainWindow.MatchesFilter("missing", "repo#1", "Fix login", "alice"));
        Assert.False(MainWindow.MatchesFilter("missing", null, ""));
    }

    [Fact]
    public void AuthorRow_includes_non_review_human_commenters_without_duplicating_reviewers()
    {
        var pr = Pr(
            number: 15,
            author: Me,
            reviews: [R("bob", "APPROVED", 2)],
            comments: [C("bob", 3), C("carol", 4), C(Me, 5), C("ci-bot", 6, bot: true)]);
        var row = new MainWindow.AuthorRow(new AuthorItem(pr, true, 0, ["Comentario nuevo de carol"], PrReviewStatus.Approved), Me, At(7));

        Assert.Equal("bob aprobó · carol comentó", row.Reviews);
    }

    [Fact]
    public void SetColumnHidden_adds_deduplicates_and_cleans_up_empty_grid_entries()
    {
        var map = new Dictionary<string, List<string>>();
        MainWindow.SetColumnHidden(map, "reviewer", "CI", hide: false);
        Assert.Empty(map);

        MainWindow.SetColumnHidden(map, "reviewer", "CI", hide: true);
        MainWindow.SetColumnHidden(map, "reviewer", "ci", hide: true);
        MainWindow.SetColumnHidden(map, "reviewer", "Autor", hide: true);
        Assert.Equal(["CI", "Autor"], map["reviewer"]);

        MainWindow.SetColumnHidden(map, "reviewer", "ci", hide: false);
        Assert.Equal(["Autor"], map["reviewer"]);

        MainWindow.SetColumnHidden(map, "reviewer", "Autor", hide: false);
        Assert.False(map.ContainsKey("reviewer"));

        // Hand-edited JSON may leave a null list for a grid key.
        map["reviewer"] = null!;
        MainWindow.SetColumnHidden(map, "reviewer", "CI", hide: false);
        Assert.False(map.ContainsKey("reviewer"));
    }
}
