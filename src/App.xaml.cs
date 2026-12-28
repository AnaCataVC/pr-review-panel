using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using PrReviewPanel.Core;
using PrReviewPanel.Models;
using Forms = System.Windows.Forms;

namespace PrReviewPanel;

public partial class App : Application
{
    private static readonly (string Value, string Label)[] Themes = [("system", "Como Windows"), ("light", "Claro"), ("dark", "Oscuro")];

    private Mutex? _single;
    private Forms.NotifyIcon? _tray;
    private PrReviewPanel.MainWindow? _window;
    private TrayFlyoutWindow? _flyout;
    private SettingsWindow? _settingsDialog;
    private readonly DispatcherTimer _timer = new();
    private readonly GhClient _gh = new();
    private HashSet<string>? _lastTodoKeys;
    private Uri? _lastBalloonUri;
    private bool _busy;
    private bool _refreshPending;
    private bool _exiting;
    private bool? _darkApplied;
    private string? _themeSignature;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _single = new Mutex(true, @"Local\PrReviewPanel.Single", out var first);
        if (!first)
        {
            // Already running in the tray: a second copy would double the polling and the notifications.
            Shutdown();
            return;
        }

        _window = new PrReviewPanel.MainWindow();
        _window.RefreshRequested += () => _ = RefreshAsync();
        _window.SettingsRequested += OpenSettingsDialog;
        _window.Closing += (_, args) =>
        {
            if (_exiting) return;
            args.Cancel = true;
            _window.Hide();
            var settings = Settings.Load();
            if (!settings.TrayMinimizeHintShown)
            {
                settings.TrayMinimizeHintShown = true;
                settings.Save();
                _lastBalloonUri = null;
                _tray?.ShowBalloonTip(5000, "PRs pendientes",
                    "La app sigue ejecutándose en la bandeja del sistema.",
                    Forms.ToolTipIcon.Info);
            }
        };
        _flyout = new TrayFlyoutWindow();
        _flyout.RefreshRequested += () => _ = RefreshAsync();
        _flyout.OpenMainRequested += ShowWindow;
        _flyout.SettingsRequested += OpenSettingsDialog;
        _flyout.Closing += (_, args) =>
        {
            if (_exiting) return;
            args.Cancel = true;
            _flyout.Hide();
        };

        ApplyTheme();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        _tray = new Forms.NotifyIcon { Visible = true, Text = "PRs: cargando…", Icon = TrayIconRenderer.Render(null, false) };
        _tray.ContextMenuStrip = BuildMenu();
        _tray.MouseClick += (_, args) => { if (args.Button == Forms.MouseButtons.Left) _flyout?.ToggleNearTray(); };
        _tray.MouseDoubleClick += (_, args) => { if (args.Button == Forms.MouseButtons.Left) ShowWindow(); };
        _tray.BalloonTipClicked += (_, _) => OnBalloonClicked();
        _tray.BalloonTipClosed += (_, _) => _lastBalloonUri = null;

        _timer.Tick += (_, _) => _ = RefreshAsync();
        if (!Settings.Load().StartMinimized)
            ShowWindow();
        _ = RefreshAsync();
    }

    private Forms.ContextMenuStrip BuildMenu()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir", null, (_, _) => ShowWindow());
        menu.Items.Add("Actualizar ahora", null, (_, _) => _ = RefreshAsync());
        var theme = new Forms.ToolStripMenuItem("Tema");
        foreach (var (value, label) in Themes)
            theme.DropDownItems.Add(new Forms.ToolStripMenuItem(label, null, (_, _) => SetTheme(value)) { Tag = value });
        theme.DropDownOpening += (_, _) =>
        {
            var current = Settings.Load().Theme;
            foreach (Forms.ToolStripMenuItem item in theme.DropDownItems)
                item.Checked = string.Equals((string)item.Tag!, current, StringComparison.OrdinalIgnoreCase);
        };
        menu.Items.Add(theme);
        var startup = new Forms.ToolStripMenuItem("Iniciar con Windows");
        startup.Click += (_, _) =>
        {
            var target = !WindowsStartup.IsEnabled();
            if (!WindowsStartup.SetEnabled(target))
            {
                _lastBalloonUri = null;
                _tray?.ShowBalloonTip(5000, "No se pudo cambiar el inicio automático",
                    "Verifica que ejecutas PrReviewPanel.exe publicado y que Windows permite editar el Registro de inicio.",
                    Forms.ToolTipIcon.Warning);
            }
        };
        menu.Opening += (_, _) => startup.Checked = WindowsStartup.IsEnabled();
        menu.Items.Add(startup);
        menu.Items.Add("Configuración…", null, (_, _) => OpenSettingsDialog());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Salir", null, (_, _) => ExitApp());
        return menu;
    }

    private void SetTheme(string value)
    {
        var s = Settings.Load();
        s.Theme = value;
        s.Save();
        ApplyTheme();
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        // Windows raises General when the app light/dark switch changes.
        if (e.Category == UserPreferenceCategory.General)
            Dispatcher.BeginInvoke(ApplyTheme);
    }

    private void ApplyTheme()
    {
        var settings = Settings.Load();
        var dark = settings.Theme.Trim().ToLowerInvariant() switch
        {
            "dark" => true,
            "light" => false,
            _ => WindowsUsesDarkApps(),
        };
        var palette = AccentPalettes.NormalizeKey(settings.AccentPalette);
        var legacyHex = settings.CustomAccentHex?.Trim() ?? "";
        var lightHex = settings.CustomAccentLightHex?.Trim() ?? "";
        var darkHex = settings.CustomAccentDarkHex?.Trim() ?? "";
        var signature = $"{dark}|{palette}|{lightHex}|{darkHex}|{legacyHex}";
        if (_themeSignature == signature || _window is null) return;
        _themeSignature = signature;
        _darkApplied = dark;
        var dict = new ResourceDictionary { Source = new Uri(dark ? "Themes/Dark.xaml" : "Themes/Light.xaml", UriKind.Relative) };
        AccentPalettes.ApplyTo(dict, palette, lightHex, darkHex, legacyHex, dark);
        Resources.MergedDictionaries[0] = dict;
        _window.SetDarkChrome(dark);
        _window.Rerender();
        _flyout?.Rerender();
    }

    private static bool WindowsUsesDarkApps()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
    }

    private void ShowWindow()
    {
        if (_window is null) return;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void OpenSettingsDialog()
    {
        ShowWindow();
        if (_settingsDialog is not null)
        {
            _settingsDialog.Activate();
            return;
        }
        var dialog = new SettingsWindow(_gh, Settings.Load(), _darkApplied == true) { Owner = _window };
        _settingsDialog = dialog;
        try
        {
            if (dialog.ShowDialog() == true)
            {
                ApplyTheme();
                _ = RefreshAsync(queueIfBusy: true);
            }
        }
        finally
        {
            _settingsDialog = null;
        }
    }

    private async Task RefreshAsync(bool queueIfBusy = false)
    {
        if (_window is null || _tray is null) return;
        if (_busy)
        {
            if (queueIfBusy) _refreshPending = true;
            return;
        }
        _busy = true;
        _refreshPending = false;
        _window.SetBusy(true);
        _flyout?.SetBusy(true);
        try
        {
            // Re-read every time so hand edits apply without a restart.
            var settings = Settings.Load();
            ApplyTheme();
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            if (string.IsNullOrWhiteSpace(settings.Login))
            {
                settings.Login = await _gh.GetActiveLoginAsync(cts.Token);
                settings.Save();
            }
            _window.SetAccount(settings.Login, settings.Org);
            _timer.Interval = TimeSpan.FromMinutes(settings.SafeRefreshMinutes);
            _timer.Start();

            var prs = await _gh.FetchOpenPrsAsync(settings.Login, settings.Org, cts.Token);
            var snap = PrClassifier.Classify(prs, settings.Login, DateTimeOffset.Now);
            _window.Render(snap, settings.Org);
            _flyout?.Render(snap, settings.Org);
            UpdateTray(snap, settings.NotificationsEnabled);
        }
        catch (Exception ex) when (ex is GhException or OperationCanceledException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            var msg = ex is OperationCanceledException ? "gh no respondió en 2 minutos." : ex.Message;
            _window.ShowError(msg);
            _flyout?.ShowError(msg);
            SetTrayIcon(null, true, "PRs: error al actualizar");
        }
        finally
        {
            _busy = false;
            _window.SetBusy(false);
            _flyout?.SetBusy(false);
            if (_refreshPending && !_exiting)
            {
                _refreshPending = false;
                _ = RefreshAsync();
            }
        }
    }

    private void UpdateTray(Snapshot snap, bool notificationsEnabled)
    {
        var n = snap.Todo.Count;
        SetTrayIcon(n, false, n == 0 ? "PRs: nada pendiente" : $"PRs: {n} pendiente{(n == 1 ? "" : "s")}");

        var keys = snap.Todo.Select(t => $"{t.Kind}:{t.Pr.Key}").ToHashSet();
        var fresh = _lastTodoKeys is null
            ? snap.Todo
            : snap.Todo.Where(t => !_lastTodoKeys.Contains($"{t.Kind}:{t.Pr.Key}")).ToList();
        _lastTodoKeys = keys;
        if (!notificationsEnabled || fresh.Count == 0) return;

        _lastBalloonUri = fresh.Count == 1 && Uri.TryCreate(fresh[0].Pr.Url, UriKind.Absolute, out var singleUri)
            ? singleUri
            : null;

        var lines = fresh.Take(3).Select(t => $"{PrReviewPanel.MainWindow.KindLabel(t.Kind)}: {t.Pr.Key}");
        var more = fresh.Count > 3 ? $"\ny {fresh.Count - 3} más" : "";
        _tray!.ShowBalloonTip(8000, fresh.Count == 1 ? "Un PR te espera" : $"{fresh.Count} PRs te esperan",
            string.Join("\n", lines) + more, Forms.ToolTipIcon.None);
    }

    private void OnBalloonClicked()
    {
        var uri = _lastBalloonUri;
        _lastBalloonUri = null;
        if (uri is not null)
        {
            PrReviewPanel.MainWindow.OpenGitHubUri(uri);
            return;
        }
        ShowWindow();
    }

    private void SetTrayIcon(int? count, bool error, string text)
    {
        var old = _tray!.Icon;
        _tray.Icon = TrayIconRenderer.Render(count, error);
        _tray.Text = text.Length > 63 ? text[..63] : text; // NotifyIcon.Text throws past 63 chars
        old?.Dispose();
    }

    private void ExitApp()
    {
        _exiting = true;
        _timer.Stop();
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        if (_tray is not null) { _tray.Visible = false; _tray.Dispose(); }
        _flyout?.Close();
        _window?.Close();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _single?.Dispose();
        base.OnExit(e);
    }
}
