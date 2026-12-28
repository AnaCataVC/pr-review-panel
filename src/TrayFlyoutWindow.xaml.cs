using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PrReviewPanel.Models;

namespace PrReviewPanel;

public partial class TrayFlyoutWindow : Window
{
    public event Action? RefreshRequested;
    public event Action? OpenMainRequested;
    public event Action? SettingsRequested;

    private Snapshot? _last;
    private string _lastOrg = "";
    private long _lastDeactivatedTick;

    public TrayFlyoutWindow()
    {
        InitializeComponent();
        Deactivated += (_, _) =>
        {
            _lastDeactivatedTick = Environment.TickCount64;
            Hide();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Hide();
                e.Handled = true;
            }
        };
    }

    /// <summary>Toggles visibility; ignores a tray click that immediately follows blur-close.</summary>
    public void ToggleNearTray()
    {
        if (IsVisible)
        {
            Hide();
            return;
        }
        if (Environment.TickCount64 - _lastDeactivatedTick < 250)
            return;

        ShowNearTray();
    }

    public void ShowNearTray()
    {
        // Show first so SizeToContent computes ActualWidth/ActualHeight before positioning.
        if (!IsVisible) Show();
        UpdateLayout();
        PositionNearTray();
        Activate();
    }

    private void PositionNearTray()
    {
        var workArea = SystemParameters.WorkArea;
        const double margin = 12;
        Left = Math.Max(workArea.Left + margin, workArea.Right - ActualWidth - margin);
        Top = Math.Max(workArea.Top + margin, workArea.Bottom - ActualHeight - margin);
    }

    public void SetBusy(bool busy)
    {
        RefreshButton.IsEnabled = !busy;
        RefreshButton.Content = busy ? "Actualizando…" : "Actualizar";
        LoadingState.Visibility = busy && _last is null ? Visibility.Visible : Visibility.Collapsed;
    }

    public void ShowError(string message)
    {
        ErrorText.Text = _last is null
            ? message
            : message + " Mostrando la última carga correcta.";
        ErrorBanner.Visibility = Visibility.Visible;
        if (_last is null)
        {
            Headline.Text = "No se pudo actualizar";
            Subtitle.Text = "Revisa tu conexión o sesión de gh";
        }
        if (IsVisible)
        {
            UpdateLayout();
            PositionNearTray();
        }
    }

    public void Rerender()
    {
        if (_last is not null) Render(_last, _lastOrg);
    }

    public void Render(Snapshot s, string org)
    {
        _last = s;
        _lastOrg = org;
        ErrorBanner.Visibility = Visibility.Collapsed;

        var n = s.Todo.Count;
        Headline.Text = n == 0 ? "Nada te espera" : n == 1 ? "1 PR te espera" : $"{n} PRs te esperan";
        var scope = string.IsNullOrWhiteSpace(org) ? "Todas las orgs" : org;
        Subtitle.Text = $"{scope} · {s.FetchedAt.ToLocalTime():HH:mm}";

        var rows = s.Todo.Select(t => new PrReviewPanel.MainWindow.TodoRow(t, s.FetchedAt, this)).ToList();
        TodoList.ItemsSource = rows;
        EmptyState.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (IsVisible)
        {
            UpdateLayout();
            PositionNearTray();
        }
    }

    private void Item_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Uri uri })
        {
            PrReviewPanel.MainWindow.OpenGitHubUri(uri);
            Hide();
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshRequested?.Invoke();

    private void OpenMain_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        OpenMainRequested?.Invoke();
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        SettingsRequested?.Invoke();
    }
}
