using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Navigation;
using PrReviewPanel.Models;

namespace PrReviewPanel;

public partial class MainWindow : Window
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-CL");

    public event Action? RefreshRequested;

    public MainWindow() => InitializeComponent();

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

    public void SetAccount(string login, string org)
    {
        if (string.IsNullOrWhiteSpace(login))
        {
            AccountBadge.Visibility = Visibility.Collapsed;
            return;
        }
        AccountText.Text = string.IsNullOrWhiteSpace(org) ? $"@{login}" : $"@{login} · {org}";
        AccountBadge.Visibility = Visibility.Visible;
    }

    public void SetBusy(bool busy)
    {
        RefreshButton.IsEnabled = !busy;
        RefreshButton.Content = busy ? "Actualizando…" : "Actualizar";
    }

    public void ShowError(string message)
    {
        Headline.Text = "No se pudo actualizar";
        Status.Text = message + " Lo que ves abajo es de la última carga correcta.";
        Status.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Error");
    }

    private Snapshot? _last;
    private string _lastOrg = "";

    /// <summary>Rebuilds the rows from the last snapshot; row badge brushes are resolved when a row is built.</summary>
    public void Rerender()
    {
        if (_last is not null) Render(_last, _lastOrg);
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Dark or light Windows title bar, so the chrome matches the theme.</summary>
    public void SetDarkChrome(bool dark)
    {
        const int DwmwaUseImmersiveDarkMode = 20;
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
        var on = dark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref on, sizeof(int));
    }

    public void Render(Snapshot s, string org)
    {
        _last = s;
        _lastOrg = org;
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

        TodoList.ItemsSource = s.Todo.Select(t => new TodoRow(t, now, this)).ToList();
        TodoEmpty.Visibility = s.Todo.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ReviewerGrid.ItemsSource = s.Reviewer.Select(r => new ReviewerRow(r, now)).ToList();
        AuthorGrid.ItemsSource = s.Author.Select(a => new AuthorRow(a, s.Login, now)).ToList();
        ReadyToMergeGrid.ItemsSource = s.ReadyToMergeList.Select(a => new AuthorRow(a, s.Login, now)).ToList();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshRequested?.Invoke();

    private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        OpenGitHubUri(e.Uri);
        e.Handled = true;
    }

    private static void OpenGitHubUri(Uri? uri)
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

    private static string Short(DateTimeOffset when) => when.ToLocalTime().ToString("dd MMM HH:mm", Es);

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
        public string Status { get; } = a.PendingMyResponse ? "Responder: " + string.Join(" · ", a.Reasons)
            : a.Pr.IsDraft ? "Draft" : "Limpio";
        public string Reviews { get; } = Summarize(a.Pr, login);
        public string Pending { get; } = a.Pr.PendingReviewers.Count == 0 ? "—" : string.Join(", ", a.Pr.PendingReviewers);
        public string Updated { get; } = Ago(a.Pr.UpdatedAt, now);
        public DateTimeOffset UpdatedSort { get; } = a.Pr.UpdatedAt;

        private static string Summarize(PullRequest pr, string login)
        {
            var latest = pr.Reviews
                .Where(r => !string.Equals(r.Author.Login, login, StringComparison.OrdinalIgnoreCase) && !r.Author.IsBot)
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
            return latest.Count == 0 ? "Sin reviews aún" : string.Join(" · ", latest);
        }
    }
}
