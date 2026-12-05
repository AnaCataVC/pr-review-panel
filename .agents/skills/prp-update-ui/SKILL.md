---
name: prp-update-ui
description: Use when editing WPF views, row view-models, or Pastel-Tech theme tokens in PrReviewPanel — enforces Light/Dark DynamicResource parity, WPF/WinForms disambiguation, safe GitHub URI navigation, and ThemeParityTests.
tools: [read_file, grep_search, find_by_name, list_dir, edit_file, write_file, run_command, manage_task]
---

# Skill: Update Pastel-Tech WPF UI and Themes

Follow this workflow whenever modifying XAML views, styles, context menus, tray interactions, or theme dictionaries in **PR Review Panel**.

## Design System & WPF Constraints

1. **Dual-Theme Token Parity (`Light.xaml` & `Dark.xaml`):**
   - Every color brush used by views or row badges must exist with the exact same `x:Key` in both `src/Themes/Light.xaml` and `src/Themes/Dark.xaml`.
   - **Light palette:** Opaque surfaces (`#FDFBFF`, `#FFFFFF`, `#F6F3FC`); darkest ink is lavender-graphite (`#3A3550`), never pure `#000000`. Badge fills stay opaque (flattened onto white).
   - **Dark palette:** Same hue family darkened onto low-luminance surfaces (`#1E1A2B`, `#2A243D`, `#342C4C`) with high-contrast pastel inks.
2. **Zero Hard-Coded View Brushes:**
   - In `src/MainWindow.xaml`, reference colors exclusively via `{DynamicResource <Key>}` (or `Transparent` for hit-test containers). Never place `#RRGGBB` hex literals in `MainWindow.xaml`.
   - In code-behind row view-models (`TodoRow`) that resolve brushes via `FindResource(...)`, ensure `MainWindow.Rerender()` rebuilds rows when `App.ApplyTheme()` swaps `Resources.MergedDictionaries[0]`.
3. **High-DPI GPU Budget:**
   - Never attach `DropShadowEffect` to `Card`, `DataGridRow`, or `ItemsControl` rows (each shadow allocates an offscreen bitmap per card/row at high DPI). Reserve `Glow` strictly for `PrimaryButton` hover/focus triggers in `App.xaml`.
4. **WPF + WinForms Coexistence (`ImplicitUsings=disable`):**
   - Always declare explicit `using` statements in `src/`.
   - Inside `src/App.xaml.cs`, alias `using Forms = System.Windows.Forms;` and qualify `PrReviewPanel.MainWindow` to avoid clashing with `Application.MainWindow`.
   - Truncate `NotifyIcon.Text` to at most 63 characters (`App.SetTrayIcon`) and dispose replaced `Icon` handles (`TrayIconRenderer`).
5. **Untrusted Data & Navigation Allowlist:**
   - Bind GitHub strings (`Title`, `Author`, `Reason`, `Labels`) strictly as plain text (`Run.Text` or `DataGridTextColumn`), never raw XAML/HTML.
   - Route every external link or context-menu open action through `OpenGitHubUri(Uri?)`, which only launches `UseShellExecute = true` when `uri is { Scheme: "https", Host: "github.com" }`.
   - Any new PR list or grid row view-model must implement `MainWindow.IPrRow` (`Uri Url { get; }`) so `PrRowContextMenu` (*Copiar link* / *Abrir en GitHub*) works uniformly.

---

## Implementation Checklist

1. Read `src/Themes/Light.xaml`, `src/Themes/Dark.xaml`, `src/App.xaml`, and `src/MainWindow.xaml` before introducing new styles or brushes.
2. Add any new brush key to both `Light.xaml` and `Dark.xaml` in the same edit phase.
3. Keep UI labels and microcopy in Spanish (`es-CL`, gender-neutral or consistent with existing tab headers) while keeping XAML `x:Name`/`x:Key` identifiers and C# comments in English.
4. Update or add unit tests in `tests/PrReviewPanel.Tests/ThemeParityTests.cs` and `SettingsAndUiHelpersTests.cs` for any new formatting helpers or row view-model properties.

---

## Verification Gate

Execute the Release build (warnings as errors) and theme/UI test suite from the repository root using PowerShell (`;` separator, never `&&`):

```powershell
dotnet build PrReviewPanel.slnx -c Release -warnaserror; dotnet test PrReviewPanel.slnx -c Release --no-build --nologo
```

---
**Language Rule:** Write all code, XAML identifiers, comments, and documentation in English, and communicate with the user in the language of the conversation.
