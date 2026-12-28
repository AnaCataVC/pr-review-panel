using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using PrReviewPanel.Core;

namespace PrReviewPanel;

public partial class SettingsWindow : Window
{
    private sealed record AccountOption(string Login, string Label)
    {
        public override string ToString() => Login;
    }

    private sealed record IntOption(int Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record ThemeOption(string Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record PaletteChoice(string Key, string Label, Brush LightSwatchBrush, Brush DarkSwatchBrush)
    {
        public override string ToString() => Label;
    }

    private static readonly IntOption[] BaseIntervals =
    [
        new(5, "Cada 5 minutos"),
        new(10, "Cada 10 minutos"),
        new(15, "Cada 15 minutos"),
        new(30, "Cada 30 minutos"),
        new(60, "Cada 1 hora"),
    ];

    private static readonly ThemeOption[] ThemeOptions =
    [
        new("system", "Como Windows"),
        new("light", "Claro"),
        new("dark", "Oscuro"),
    ];

    private readonly GhClient _gh;
    private readonly Settings _initial;
    private readonly bool _initialStartup;
    private readonly CancellationTokenSource _lifetimeCts = new();
    private bool _saving;
    private bool _closed;
    private bool _accountErrorShown;
    private bool _customHexErrorShown;

    public SettingsWindow(GhClient gh, Settings current, bool darkChrome = false)
    {
        _gh = gh;
        _initial = current;
        _initialStartup = WindowsStartup.IsEnabled();
        InitializeComponent();
        PrReviewPanel.MainWindow.SetDarkChrome(this, darkChrome);

        OrgBox.Text = current.Org;
        StartupCheck.IsChecked = _initialStartup;
        StartMinimizedCheck.IsChecked = current.StartMinimized;
        NotificationsCheck.IsChecked = current.NotificationsEnabled;

        var intervals = BaseIntervals.ToList();
        var safeMinutes = current.SafeRefreshMinutes;
        if (intervals.All(i => i.Value != safeMinutes))
            intervals.Add(new(safeMinutes, $"Cada {safeMinutes} minutos"));
        intervals.Sort((a, b) => a.Value.CompareTo(b.Value));
        IntervalBox.ItemsSource = intervals;
        IntervalBox.SelectedItem = intervals.First(i => i.Value == safeMinutes);

        ThemeBox.ItemsSource = ThemeOptions;
        ThemeBox.SelectedItem = ThemeOptions.FirstOrDefault(t =>
            string.Equals(t.Value, current.Theme.Trim(), StringComparison.OrdinalIgnoreCase)) ?? ThemeOptions[0];

        var paletteChoices = AccentPalettes.Options
            .Select(o => new PaletteChoice(
                o.Key,
                o.Label,
                AccentPalettes.BrushFromHex(o.SwatchLightHex),
                AccentPalettes.BrushFromHex(o.SwatchDarkHex)))
            .ToList();
        PaletteBox.ItemsSource = paletteChoices;
        var selectedPalette = AccentPalettes.NormalizeKey(current.AccentPalette);
        PaletteBox.SelectedItem = paletteChoices.FirstOrDefault(p => p.Key == selectedPalette) ?? paletteChoices[0];
        var lightInitial = !string.IsNullOrWhiteSpace(current.CustomAccentLightHex)
            ? current.CustomAccentLightHex.Trim()
            : !string.IsNullOrWhiteSpace(current.CustomAccentHex) ? current.CustomAccentHex.Trim() : "#8F6FFF";
        var darkInitial = !string.IsNullOrWhiteSpace(current.CustomAccentDarkHex)
            ? current.CustomAccentDarkHex.Trim()
            : !string.IsNullOrWhiteSpace(current.CustomAccentHex) ? current.CustomAccentHex.Trim() : "#A855F7";
        CustomLightHexBox.Text = lightInitial;
        CustomDarkHexBox.Text = darkInitial;
        UpdateCustomHexVisibility();
        UpdateCustomHexPreview(CustomLightHexBox.Text, CustomLightPreview);
        UpdateCustomHexPreview(CustomDarkHexBox.Text, CustomDarkPreview);

        AccountBox.Text = current.Login;

        Closed += (_, _) =>
        {
            _closed = true;
            _lifetimeCts.Cancel();
            _lifetimeCts.Dispose();
        };

        Loaded += async (_, _) =>
        {
            AccountBox.Focus();
            await DetectAccountsAsync();
        };
    }

    private async Task DetectAccountsAsync()
    {
        if (_closed) return;
        RedetectButton.IsEnabled = false;
        EmptyAccountsPanel.Visibility = Visibility.Collapsed;
        AccountErrorText.Visibility = Visibility.Collapsed;
        AccountStatusText.Text = "Detectando cuentas de GitHub…";
        AccountStatusText.Visibility = Visibility.Visible;

        var typedLogin = CurrentLoginInput();
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
            cts.CancelAfter(TimeSpan.FromSeconds(15));
            var accounts = await _gh.GetAuthenticatedAccountsAsync(cts.Token);
            if (_closed) return;
            if (accounts.Count == 0)
            {
                AccountBox.ItemsSource = Array.Empty<AccountOption>();
                AccountBox.Text = typedLogin;
                AccountStatusText.Visibility = Visibility.Collapsed;
                EmptyAccountsPanel.Visibility = Visibility.Visible;
                return;
            }

            var options = accounts
                .Select(a => new AccountOption(a.Login, a.IsActive ? $"{a.Login} (activa en gh)" : a.Login))
                .ToList();
            AccountBox.ItemsSource = options;

            var target = !string.IsNullOrWhiteSpace(typedLogin)
                ? typedLogin
                : accounts.FirstOrDefault(a => a.IsActive)?.Login ?? accounts[0].Login;
            var match = options.FirstOrDefault(o => string.Equals(o.Login, target, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
                AccountBox.SelectedItem = match;
            else
                AccountBox.Text = target;

            AccountStatusText.Text = options.Count == 1
                ? "1 cuenta detectada en GitHub CLI."
                : $"{options.Count} cuentas detectadas en GitHub CLI.";
        }
        catch (OperationCanceledException)
        {
            if (_closed) return;
            HandleDetectionFailure(typedLogin, "gh no respondió a tiempo al detectar cuentas.");
        }
        catch (GhException ex)
        {
            if (_closed) return;
            HandleDetectionFailure(typedLogin, ex.Message);
        }
        finally
        {
            if (!_closed) RedetectButton.IsEnabled = true;
        }
    }

    private void HandleDetectionFailure(string typedLogin, string errorMessage)
    {
        AccountBox.ItemsSource = Array.Empty<AccountOption>();
        AccountBox.Text = typedLogin;
        if (!string.IsNullOrWhiteSpace(typedLogin))
        {
            // Partial/degraded state: keep saved login editable and explain auto-detection failed.
            AccountStatusText.Text = "No se pudieron detectar cuentas automáticamente; puedes editar los demás ajustes o escribir tu usuario.";
        }
        else
        {
            AccountStatusText.Visibility = Visibility.Collapsed;
            ShowAccountError(errorMessage);
        }
    }

    private string CurrentLoginInput()
    {
        if (AccountBox.SelectedItem is AccountOption opt &&
            string.Equals(AccountBox.Text.Trim(), opt.Label, StringComparison.OrdinalIgnoreCase))
            return opt.Login;
        return AccountBox.Text.Trim();
    }

    private void ShowAccountError(string message)
    {
        _accountErrorShown = true;
        AccountErrorText.Text = message;
        AccountErrorText.Visibility = Visibility.Visible;
    }

    private void AccountBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (!_accountErrorShown) return;
        if (!string.IsNullOrWhiteSpace(CurrentLoginInput()))
        {
            _accountErrorShown = false;
            AccountErrorText.Visibility = Visibility.Collapsed;
        }
    }

    private void AccountBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(CurrentLoginInput()))
            ShowAccountError("Ingresa o selecciona una cuenta de GitHub.");
        else
        {
            _accountErrorShown = false;
            AccountErrorText.Visibility = Visibility.Collapsed;
        }
    }

    private void PaletteBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        UpdateCustomHexVisibility();

    private void UpdateCustomHexVisibility()
    {
        var isCustom = (PaletteBox.SelectedItem as PaletteChoice)?.Key == AccentPalettes.CustomKey;
        CustomHexRow.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateCustomHexPreview(string text, System.Windows.Controls.Border preview)
    {
        if (AccentPalettes.TryParseHex(text, out var color))
        {
            preview.Background = new SolidColorBrush(color);
            if (_customHexErrorShown
                && AccentPalettes.TryParseHex(CustomLightHexBox.Text, out _)
                && AccentPalettes.TryParseHex(CustomDarkHexBox.Text, out _))
            {
                _customHexErrorShown = false;
                CustomHexErrorText.Visibility = Visibility.Collapsed;
            }
        }
    }

    private void CustomLightHexBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        UpdateCustomHexPreview(CustomLightHexBox.Text, CustomLightPreview);

    private void CustomDarkHexBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        UpdateCustomHexPreview(CustomDarkHexBox.Text, CustomDarkPreview);

    private void ValidateCustomHexField(string text, string modeLabel)
    {
        if ((PaletteBox.SelectedItem as PaletteChoice)?.Key != AccentPalettes.CustomKey) return;
        if (!AccentPalettes.TryParseHex(text, out _))
        {
            _customHexErrorShown = true;
            CustomHexErrorText.Text = $"Usa un color hexadecimal válido para {modeLabel}, por ejemplo #8F6FFF.";
            CustomHexErrorText.Visibility = Visibility.Visible;
        }
    }

    private void CustomLightHexBox_LostFocus(object sender, RoutedEventArgs e) =>
        ValidateCustomHexField(CustomLightHexBox.Text, "modo claro");

    private void CustomDarkHexBox_LostFocus(object sender, RoutedEventArgs e) =>
        ValidateCustomHexField(CustomDarkHexBox.Text, "modo oscuro");

    private async void Redetect_Click(object sender, RoutedEventArgs e) => await DetectAccountsAsync();

    private void CopyGhLogin_Click(object sender, RoutedEventArgs e) => Clipboard.SetText("gh auth login");

    private void OpenJson_Click(object sender, RoutedEventArgs e)
    {
        var s = Settings.Load();
        s.Save();
        Process.Start(new ProcessStartInfo("notepad.exe", $"\"{Settings.FilePath}\"") { UseShellExecute = false });
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_saving) return;
        var login = CurrentLoginInput();
        if (string.IsNullOrWhiteSpace(login))
        {
            ShowAccountError("Ingresa o selecciona una cuenta de GitHub.");
            AccountBox.Focus();
            return;
        }

        var paletteKey = (PaletteBox.SelectedItem as PaletteChoice)?.Key ?? AccentPalettes.DefaultKey;
        var customLightHex = CustomLightHexBox.Text.Trim();
        var customDarkHex = CustomDarkHexBox.Text.Trim();
        if (paletteKey == AccentPalettes.CustomKey)
        {
            if (!AccentPalettes.TryParseHex(customLightHex, out _))
            {
                _customHexErrorShown = true;
                CustomHexErrorText.Text = "Usa un color hexadecimal válido para modo claro, por ejemplo #8F6FFF.";
                CustomHexErrorText.Visibility = Visibility.Visible;
                CustomLightHexBox.Focus();
                return;
            }
            if (!AccentPalettes.TryParseHex(customDarkHex, out _))
            {
                _customHexErrorShown = true;
                CustomHexErrorText.Text = "Usa un color hexadecimal válido para modo oscuro, por ejemplo #A855F7.";
                CustomHexErrorText.Visibility = Visibility.Visible;
                CustomDarkHexBox.Focus();
                return;
            }
        }

        _saving = true;
        SaveButton.IsEnabled = false;
        SaveButton.Content = "Validando…";
        AccountErrorText.Visibility = Visibility.Collapsed;

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
            cts.CancelAfter(TimeSpan.FromSeconds(15));
            var valid = await _gh.HasValidTokenAsync(login, cts.Token);
            if (_closed) return;
            if (!valid)
            {
                ShowAccountError($"La cuenta \"{login}\" no tiene sesión activa en gh. Corre: gh auth login");
                AccountBox.Focus();
                return;
            }

            var updated = new Settings
            {
                Login = login,
                Org = OrgBox.Text.Trim(),
                RefreshMinutes = (IntervalBox.SelectedItem as IntOption)?.Value ?? _initial.SafeRefreshMinutes,
                Theme = (ThemeBox.SelectedItem as ThemeOption)?.Value ?? _initial.Theme,
                AccentPalette = paletteKey,
                CustomAccentHex = AccentPalettes.TryParseHex(customLightHex, out var parsedLight)
                    ? AccentPalettes.FormatHex(parsedLight)
                    : "",
                CustomAccentLightHex = AccentPalettes.TryParseHex(customLightHex, out parsedLight)
                    ? AccentPalettes.FormatHex(parsedLight)
                    : "",
                CustomAccentDarkHex = AccentPalettes.TryParseHex(customDarkHex, out var parsedDark)
                    ? AccentPalettes.FormatHex(parsedDark)
                    : "",
                TrayMinimizeHintShown = _initial.TrayMinimizeHintShown,
                StartMinimized = StartMinimizedCheck.IsChecked == true,
                NotificationsEnabled = NotificationsCheck.IsChecked == true,
                HiddenColumns = Settings.Load().HiddenColumns,
            };
            updated.Save();

            var wantStartup = StartupCheck.IsChecked == true;
            if (wantStartup != _initialStartup && !WindowsStartup.SetEnabled(wantStartup))
            {
                MessageBox.Show(this,
                    "No se pudo cambiar el inicio automático. Verifica que ejecutas PrReviewPanel.exe publicado.",
                    "Inicio con Windows", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            if (_closed) return;
            DialogResult = true;
            Close();
        }
        catch (OperationCanceledException)
        {
            if (!_closed) ShowAccountError("gh no respondió a tiempo al validar la cuenta. Intenta de nuevo.");
        }
        catch (GhException ex)
        {
            if (!_closed) ShowAccountError(ex.Message);
        }
        finally
        {
            _saving = false;
            if (!_closed)
            {
                SaveButton.IsEnabled = true;
                SaveButton.Content = "Guardar y actualizar";
            }
        }
    }
}
