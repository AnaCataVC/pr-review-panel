using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using PrReviewPanel.Core;
using PrReviewPanel.Models;

namespace PrReviewPanel;

public partial class MainWindow : Window
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-CL");

    public event Action? RefreshRequested;
    public event Action? SettingsRequested;

    public MainWindow()
    {
        InitializeComponent();
        LoadColumnVisibility();
        UpdateColumnsButtonVisibility();
        PreviewKeyDown += MainWindow_PreviewKeyDown;
    }

    public static string KindLabel(TodoKind k) => k switch
    {
        TodoKind.Respond => "Responder",
        TodoKind.ReReview => "Re-review",
        _ => "Revisar",
    };

    public static string ReviewStatusLabel(PrReviewStatus s) => s switch
    {
        PrReviewStatus.Approved => "Aprobado",
        PrReviewStatus.ChangesRequested => "Cambios pedidos",
        PrReviewStatus.Commented => "Comentado",
        PrReviewStatus.Draft => "Draft",
        _ => "Pendiente",
    };

    public static string CiStatusLabel(CiStatus s) => s switch
    {
        CiStatus.Success => "OK",
        CiStatus.Failure => "Falló",
        CiStatus.Pending => "Corriendo",
        _ => "—",
    };

    public static string CiBadgeLabel(CiStatus s) => s switch
    {
        CiStatus.Success => "CI OK",
        CiStatus.Failure => "CI falló",
        CiStatus.Pending => "CI …",
        _ => "",
    };

    public void SetAccount(string login, string org)
    {
        if (string.IsNullOrWhiteSpace(login))
        {
            AccountButton.Content = "Configurar cuenta";
            return;
        }
        AccountButton.Content = string.IsNullOrWhiteSpace(org) ? $"@{login}" : $"@{login} · {org}";
    }

    public void SetBusy(bool busy)
    {
        RefreshButton.IsEnabled = !busy;
        RefreshButton.Content = busy ? "Actualizando…" : "Actualizar";
        ErrorRetryButton.IsEnabled = !busy;
        TodoLoading.Visibility = busy && _last is null ? Visibility.Visible : Visibility.Collapsed;
    }

    public void ShowError(string message)
    {
        ErrorBannerText.Text = _last is null
            ? message
            : message + " Lo que ves abajo es de la última carga correcta.";
        ErrorBanner.Visibility = Visibility.Visible;
        if (_last is null)
        {
            Headline.Text = "No se pudo actualizar";
            Status.Text = message;
            Status.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Error");
        }
    }

    private Snapshot? _last;
    private string _lastOrg = "";
    private TodoKind? _kindFilter;

    /// <summary>Rebuilds the rows from the last snapshot; row badge brushes are resolved when a row is built.</summary>
    public void Rerender()
    {
        if (_last is not null) Render(_last, _lastOrg);
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Dark or light Windows title bar, so the chrome matches the theme.</summary>
    public void SetDarkChrome(bool dark) => SetDarkChrome(this, dark);

    internal static void SetDarkChrome(Window window, bool dark)
    {
        const int DwmwaUseImmersiveDarkMode = 20;
        var hwnd = new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
        var on = dark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref on, sizeof(int));
    }

    public void Render(Snapshot s, string org)
    {
        _last = s;
        _lastOrg = org;
        ErrorBanner.Visibility = Visibility.Collapsed;
        SetAccount(s.Login, org);
        var now = s.FetchedAt;
        int respond = s.Todo.Count(t => t.Kind == TodoKind.Respond);
        int reReview = s.Todo.Count(t => t.Kind == TodoKind.ReReview);
        int review = s.Todo.Count(t => t.Kind == TodoKind.Review);
        int waiting = s.Reviewer.Count(r => r.Action == ReviewerAction.WaitingOnAuthor);

        Headline.Text = s.Todo.Count switch
        {
            0 => "Nada te espera",
            1 => "1 PR te espera",
            var n => $"{n} PRs te esperan",
        };
        Status.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Text2");
        Status.Text = $"Actualizado {now.ToLocalTime().ToString("HH:mm", Es)} · {s.Login}"
            + (string.IsNullOrWhiteSpace(org) ? " · todas las organizaciones" : $" · {org}")
            + $" · {s.Reviewer.Count} PRs como revisora, {s.Author.Count} tuyos";

        CountRespond.Text = respond.ToString(Es);
        CountReReview.Text = reReview.ToString(Es);
        CountReview.Text = review.ToString(Es);
        CountWaiting.Text = waiting.ToString(Es);

        TodoTab.Header = $"Te toca ({s.Todo.Count})";
        ReviewerTab.Header = $"Como revisora ({s.Reviewer.Count})";
        AuthorTab.Header = $"Mis PRs ({s.Author.Count})";
        ReadyToMergeTab.Header = $"Listos para mergear ({s.ReadyToMergeList.Count})";

        ApplyFilters();
    }

    internal static bool MatchesFilter(string? query, params string?[] fields)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        var q = query.Trim();
        foreach (var f in fields)
        {
            if (!string.IsNullOrEmpty(f) && f.Contains(q, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private void ApplyFilters()
    {
        var query = SearchBox.Text;
        ClearSearchButton.Visibility = string.IsNullOrWhiteSpace(query) ? Visibility.Collapsed : Visibility.Visible;
        if (_kindFilter is { } kind)
        {
            KindFilterChip.Content = $"Filtro: {KindLabel(kind)} ✕";
            KindFilterChip.Visibility = Visibility.Visible;
        }
        else
        {
            KindFilterChip.Visibility = Visibility.Collapsed;
        }

        if (_last is null) return;
        var s = _last;
        var now = s.FetchedAt;

        var todoFiltered = s.Todo
            .Where(t => (_kindFilter is null || t.Kind == _kindFilter)
                && MatchesFilter(query, t.Pr.Key, t.Pr.Title, t.Pr.Author.Login, t.Reason))
            .Select(t => new TodoRow(t, now, this))
            .ToList();
        TodoList.ItemsSource = todoFiltered;

        var hasQuery = !string.IsNullOrWhiteSpace(query);
        var hasTodoFilter = hasQuery || _kindFilter is not null;

        if (todoFiltered.Count == 0)
        {
            TodoEmpty.Visibility = Visibility.Visible;
            TodoEmptyBadge.Text = hasTodoFilter ? "Sin coincidencias" : "Al día";
            TodoEmptyText.Text = hasTodoFilter
                ? "Ningún PR coincide con el filtro actual."
                : "Ningún PR espera review ni respuesta tuya.";
            TodoClearFilterButton.Visibility = hasTodoFilter ? Visibility.Visible : Visibility.Collapsed;
        }
        else
        {
            TodoEmpty.Visibility = Visibility.Collapsed;
        }

        var reviewerRows = s.Reviewer
            .Where(r => MatchesFilter(query, r.Pr.Key, r.Pr.Title, r.Pr.Author.Login, r.Reason))
            .Select(r => new ReviewerRow(r, now))
            .ToList();
        ReviewerGrid.ItemsSource = reviewerRows;
        UpdateGridEmpty(reviewerRows.Count, hasQuery, ReviewerEmpty, ReviewerEmptyBadge, ReviewerEmptyText, ReviewerClearFilterButton,
            "No tienes PRs asignados como revisora.");

        var authorRows = s.Author
            .Where(a => MatchesFilter(query, a.Pr.Key, a.Pr.Title, s.Login, string.Join(" ", a.Reasons)))
            .Select(a => new AuthorRow(a, s.Login, now))
            .ToList();
        AuthorGrid.ItemsSource = authorRows;
        UpdateGridEmpty(authorRows.Count, hasQuery, AuthorEmpty, AuthorEmptyBadge, AuthorEmptyText, AuthorClearFilterButton,
            "No tienes PRs abiertos en este alcance.");

        var readyRows = s.ReadyToMergeList
            .Where(a => MatchesFilter(query, a.Pr.Key, a.Pr.Title, s.Login))
            .Select(a => new AuthorRow(a, s.Login, now))
            .ToList();
        ReadyToMergeGrid.ItemsSource = readyRows;
        UpdateGridEmpty(readyRows.Count, hasQuery, ReadyToMergeEmpty, ReadyToMergeEmptyBadge, ReadyToMergeEmptyText, ReadyToMergeClearFilterButton,
            "Ningún PR propio está listo para mergear aún.");
    }

    private static void UpdateGridEmpty(
        int count,
        bool hasQuery,
        FrameworkElement panel,
        TextBlock badge,
        TextBlock text,
        FrameworkElement clearButton,
        string emptyMessage)
    {
        if (count > 0)
        {
            panel.Visibility = Visibility.Collapsed;
            return;
        }
        panel.Visibility = Visibility.Visible;
        badge.Text = hasQuery ? "Sin coincidencias" : "Al día";
        text.Text = hasQuery ? "Ningún PR coincide con el filtro actual." : emptyMessage;
        clearButton.Visibility = hasQuery ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ToggleKindFilter(TodoKind kind)
    {
        _kindFilter = _kindFilter == kind ? null : kind;
        MainTabs.SelectedItem = TodoTab;
        ApplyFilters();
    }

    private void CardRespond_Click(object sender, RoutedEventArgs e) => ToggleKindFilter(TodoKind.Respond);
    private void CardReReview_Click(object sender, RoutedEventArgs e) => ToggleKindFilter(TodoKind.ReReview);
    private void CardReview_Click(object sender, RoutedEventArgs e) => ToggleKindFilter(TodoKind.Review);

    private void CardWaiting_Click(object sender, RoutedEventArgs e)
    {
        _kindFilter = null;
        MainTabs.SelectedItem = ReviewerTab;
        ApplyFilters();
    }

    private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => ApplyFilters();

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = "";
        SearchBox.Focus();
    }

    private void ClearKindFilter_Click(object sender, RoutedEventArgs e)
    {
        _kindFilter = null;
        ApplyFilters();
    }

    private void ClearAllFilters_Click(object sender, RoutedEventArgs e)
    {
        _kindFilter = null;
        SearchBox.Text = "";
        ApplyFilters();
    }

    private void MainTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(e.Source, MainTabs))
            UpdateColumnsButtonVisibility();
    }

    private (DataGrid Grid, string Key)? ActiveGrid() => MainTabs.SelectedItem switch
    {
        var tab when ReferenceEquals(tab, ReviewerTab) => (ReviewerGrid, "reviewer"),
        var tab when ReferenceEquals(tab, AuthorTab) => (AuthorGrid, "author"),
        var tab when ReferenceEquals(tab, ReadyToMergeTab) => (ReadyToMergeGrid, "readyToMerge"),
        _ => null,
    };

    private void UpdateColumnsButtonVisibility()
    {
        if (ColumnsButton is null) return;
        ColumnsButton.Visibility = ActiveGrid() is not null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LoadColumnVisibility()
    {
        var hidden = Settings.Load().HiddenColumns;
        ApplyHiddenColumns(ReviewerGrid, hidden.GetValueOrDefault("reviewer"));
        ApplyHiddenColumns(AuthorGrid, hidden.GetValueOrDefault("author"));
        ApplyHiddenColumns(ReadyToMergeGrid, hidden.GetValueOrDefault("readyToMerge"));
    }

    internal static void ApplyHiddenColumns(DataGrid grid, IReadOnlyCollection<string>? hiddenHeaders)
    {
        if (hiddenHeaders is null || hiddenHeaders.Count == 0 || grid.Columns.Count == 0) return;
        var set = new HashSet<string>(hiddenHeaders, StringComparer.OrdinalIgnoreCase);
        var visibleCount = 0;
        foreach (var col in grid.Columns)
        {
            var header = col.Header?.ToString() ?? "";
            var hide = set.Contains(header);
            col.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
            if (!hide) visibleCount++;
        }
        // Keep at least one column visible even if settings.json was edited to hide all of them.
        if (visibleCount == 0)
            grid.Columns[0].Visibility = Visibility.Visible;
    }

    internal static void SetColumnHidden(IDictionary<string, List<string>> hiddenColumns, string gridKey, string header, bool hide)
    {
        if (!hiddenColumns.TryGetValue(gridKey, out var list) || list is null)
        {
            if (!hide)
            {
                hiddenColumns.Remove(gridKey);
                return;
            }
            list = [];
            hiddenColumns[gridKey] = list;
        }

        if (hide)
        {
            if (!list.Contains(header, StringComparer.OrdinalIgnoreCase))
                list.Add(header);
        }
        else
        {
            list.RemoveAll(h => string.Equals(h, header, StringComparison.OrdinalIgnoreCase));
            if (list.Count == 0)
                hiddenColumns.Remove(gridKey);
        }
    }

    private ContextMenu BuildColumnsMenu(DataGrid grid, string gridKey)
    {
        var menu = new ContextMenu();
        var visibleCount = grid.Columns.Count(c => c.Visibility == Visibility.Visible);
        foreach (var col in grid.Columns)
        {
            var header = col.Header?.ToString() ?? "";
            var isVisible = col.Visibility == Visibility.Visible;
            var item = new MenuItem
            {
                Header = header,
                IsCheckable = true,
                IsChecked = isVisible,
                IsEnabled = !isVisible || visibleCount > 1,
            };
            item.Click += (_, _) =>
            {
                var nowVisible = col.Visibility != Visibility.Visible;
                if (!nowVisible && grid.Columns.Count(c => c.Visibility == Visibility.Visible) <= 1)
                    return;
                col.Visibility = nowVisible ? Visibility.Visible : Visibility.Collapsed;
                var settings = Settings.Load();
                SetColumnHidden(settings.HiddenColumns, gridKey, header, !nowVisible);
                settings.Save();
            };
            menu.Items.Add(item);
        }
        return menu;
    }

    private void ColumnsButton_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveGrid() is not { } active) return;
        var menu = BuildColumnsMenu(active.Grid, active.Key);
        menu.PlacementTarget = ColumnsButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void ColumnHeader_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DependencyObject header) return;
        var grid = FindAncestor<DataGrid>(header);
        if (grid is null) return;
        var key = grid == ReviewerGrid ? "reviewer"
            : grid == AuthorGrid ? "author"
            : grid == ReadyToMergeGrid ? "readyToMerge"
            : null;
        if (key is null) return;
        var menu = BuildColumnsMenu(grid, key);
        menu.Placement = PlacementMode.MousePoint;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private static T? FindAncestor<T>(DependencyObject current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F5 || (e.Key == Key.R && Keyboard.Modifiers == ModifierKeys.Control))
        {
            RefreshRequested?.Invoke();
            e.Handled = true;
        }
        else if (e.Key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SettingsRequested?.Invoke();
            e.Handled = true;
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshRequested?.Invoke();
    private void Settings_Click(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        OpenGitHubUri(e.Uri);
        e.Handled = true;
    }

    internal static void OpenGitHubUri(Uri? uri)
    {
        // URLs come from the GitHub API; only ever hand github.com pages to the shell.
        if (uri is { Scheme: "https", Host: "github.com" })
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }

    private static Uri? RowUri(object sender) =>
        ((sender as System.Windows.Controls.MenuItem)?.Parent as System.Windows.Controls.ContextMenu)?.PlacementTarget is FrameworkElement el
        && el.DataContext is IPrRow row
            ? row.Url
            : null;

    private void CopyLink_Click(object sender, RoutedEventArgs e)
    {
        if (RowUri(sender) is { } uri) Clipboard.SetText(uri.AbsoluteUri);
    }

    private void OpenLink_Click(object sender, RoutedEventArgs e) => OpenGitHubUri(RowUri(sender));

    internal static string Ago(DateTimeOffset when, DateTimeOffset now)
    {
        var d = now - when;
        if (d < TimeSpan.FromHours(1)) return $"hace {Math.Max(1, (int)d.TotalMinutes)} min";
        if (d < TimeSpan.FromDays(1)) return $"hace {(int)d.TotalHours} h";
        return $"hace {(int)d.TotalDays} d";
    }

    public interface IPrRow
    {
        Uri Url { get; }
    }

    public sealed class TodoRow(TodoItem t, DateTimeOffset now, FrameworkElement res) : IPrRow
    {
        public string KindLabel { get; } = MainWindow.KindLabel(t.Kind);
        private static string Tone(TodoKind k) => k switch { TodoKind.Respond => "Pink", TodoKind.ReReview => "Blue", _ => "Lilac" };
        public Brush KindBg { get; } = (Brush)res.FindResource(Tone(t.Kind) + "Bg");
        public Brush KindBorder { get; } = (Brush)res.FindResource(Tone(t.Kind) + "Border");
        public Brush KindInk { get; } = (Brush)res.FindResource(Tone(t.Kind) + "Ink");
        public string CiLabel { get; } = MainWindow.CiBadgeLabel(t.Pr.CiStatus);
        public Visibility CiVisibility { get; } = t.Pr.CiStatus == CiStatus.None ? Visibility.Collapsed : Visibility.Visible;
        private static string CiTone(CiStatus s) => s switch { CiStatus.Success => "Mint", CiStatus.Failure => "Pink", CiStatus.Pending => "Blue", _ => "Lilac" };
        public Brush CiBg { get; } = (Brush)res.FindResource(CiTone(t.Pr.CiStatus) + "Bg");
        public Brush CiBorder { get; } = (Brush)res.FindResource(CiTone(t.Pr.CiStatus) + "Border");
        public Brush CiInk { get; } = (Brush)res.FindResource(CiTone(t.Pr.CiStatus) + "Ink");
        public string ReviewStatusLabel { get; } = MainWindow.ReviewStatusLabel(t.ReviewStatus);
        public Brush ReviewStatusBg { get; } = (Brush)res.FindResource(t.ReviewStatus switch
        {
            PrReviewStatus.Approved => "MintBg",
            PrReviewStatus.ChangesRequested => "PinkBg",
            PrReviewStatus.Commented => "BlueBg",
            _ => "SurfaceSunken",
        });
        public Brush ReviewStatusBorder { get; } = (Brush)res.FindResource(t.ReviewStatus switch
        {
            PrReviewStatus.Approved => "MintBorder",
            PrReviewStatus.ChangesRequested => "PinkBorder",
            PrReviewStatus.Commented => "BlueBorder",
            _ => "BorderSubtle",
        });
        public Brush ReviewStatusInk { get; } = (Brush)res.FindResource(t.ReviewStatus switch
        {
            PrReviewStatus.Approved => "MintInk",
            PrReviewStatus.ChangesRequested => "PinkInk",
            PrReviewStatus.Commented => "BlueInk",
            _ => "Text2",
        });
        public string Ref { get; } = t.Pr.Key;
        public Uri Url { get; } = new(t.Pr.Url);
        public string Title { get; } = t.Pr.Title;
        public string Detail { get; } = t.Kind == TodoKind.Respond ? t.Reason : $"{t.Pr.Author.Login} · {t.Reason}";
        public string Age { get; } = Ago(t.Since, now);
    }

    public sealed class ReviewerRow(ReviewerItem r, DateTimeOffset now) : IPrRow
    {
        public string Ref { get; } = r.Pr.Key;
        public Uri Url { get; } = new(r.Pr.Url);
        public string Title { get; } = r.Pr.Title;
        public string Author { get; } = r.Pr.Author.Login;
        public string ReviewStatus { get; } = ReviewStatusLabel(r.ReviewStatus);
        public string Ci { get; } = CiStatusLabel(r.Pr.CiStatus);
        public string Verdict { get; } = r.Verdict switch
        {
            Models.Verdict.Approved => "Aprobado",
            Models.Verdict.ChangesRequested => "Pediste cambios",
            Models.Verdict.CommentedOnly => "Solo comentarios",
            _ => "Sin review",
        };
        public string Action { get; } = r.Action switch
        {
            ReviewerAction.Review => "Revisar",
            ReviewerAction.ReReview => "Re-review",
            ReviewerAction.WaitingOnAuthor => "Esperar al autor",
            ReviewerAction.Hold => "En pausa",
            _ => "Nada",
        };
        public string Reason { get; } = r.Reason;
        public string Updated { get; } = Ago(r.Pr.UpdatedAt, now);
        public DateTimeOffset UpdatedSort { get; } = r.Pr.UpdatedAt;
    }

    public sealed class AuthorRow(AuthorItem a, string login, DateTimeOffset now) : IPrRow
    {
        public string Ref { get; } = a.Pr.Key;
        public Uri Url { get; } = new(a.Pr.Url);
        public string Title { get; } = a.Pr.Title;
        public string ReviewStatus { get; } = ReviewStatusLabel(a.ReviewStatus);
        public string Ci { get; } = CiStatusLabel(a.Pr.CiStatus);
        public string Status { get; } = a.PendingMyResponse ? "Responder: " + string.Join(" · ", a.Reasons)
            : a.Pr.IsDraft ? "Draft" : "Limpio";
        public string Reviews { get; } = Summarize(a.Pr, login);
        public string Pending { get; } = a.Pr.PendingReviewers.Count == 0 ? "—" : string.Join(", ", a.Pr.PendingReviewers);
        public string Updated { get; } = Ago(a.Pr.UpdatedAt, now);
        public DateTimeOffset UpdatedSort { get; } = a.Pr.UpdatedAt;

        private static string Summarize(PullRequest pr, string login)
        {
            var humanReviews = pr.Reviews
                .Where(r => !string.Equals(r.Author.Login, login, StringComparison.OrdinalIgnoreCase) && !r.Author.IsBot)
                .ToList();
            var reviewedLogins = new HashSet<string>(humanReviews.Select(r => r.Author.Login), StringComparer.OrdinalIgnoreCase);

            var latest = humanReviews
                .GroupBy(r => r.Author.Login, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderBy(r => r.SubmittedAt).LastOrDefault(r => r.State is "APPROVED" or "CHANGES_REQUESTED") ?? g.OrderBy(r => r.SubmittedAt).Last())
                .Select(r => r.Author.Login + " " + r.State switch
                {
                    "APPROVED" => "aprobó",
                    "CHANGES_REQUESTED" => "pidió cambios",
                    "DISMISSED" => "(descartada)",
                    _ => "comentó",
                })
                .ToList();

            foreach (var c in pr.Comments)
            {
                if (!string.Equals(c.Author.Login, login, StringComparison.OrdinalIgnoreCase)
                    && !c.Author.IsBot
                    && reviewedLogins.Add(c.Author.Login))
                {
                    latest.Add($"{c.Author.Login} comentó");
                }
            }

            return latest.Count == 0 ? "Sin reviews aún" : string.Join(" · ", latest);
        }
    }
}
