# AGENTS.md

Guide for AI agents working in this repository. Product overview and usage: `README.md`.

## Stack

.NET 9 WPF (`net9.0-windows`), with WinForms used only for the tray `NotifyIcon`. No third-party runtime dependencies. `ImplicitUsings` is off because WPF and WinForms both define `Application`, `MessageBox` and others: add explicit usings and qualify `PrReviewPanel.MainWindow` inside `App` (it clashes with `Application.MainWindow`).

## Layout

```text
PrReviewPanel.slnx      root solution (app + unit tests)
.github/workflows/      decoupled ci.yml (push/PR) and release.yml (v* tags)
.githooks/pre-push      local path-privacy and unit-test gate
docs/automations.md     inventory and guide for repository and runtime automations
docs/ux/settings-and-panel-ux.md  UX specification, 5-state matrix, and microcopy
src/
  App.xaml(.cs)          tray, refresh timer, notifications, theme switching
  MainWindow.xaml(.cs)   the panel; row view models are nested classes
  TrayFlyoutWindow.xaml(.cs)  compact tray popover for pending PRs and quick actions
  SettingsWindow.xaml(.cs)    GUI settings dialog
  Themes/Light.xaml      Pastel-Tech color tokens, light
  Themes/Dark.xaml       same keys, dark
  Core/AccentPalettes.cs named accent presets and custom HEX token derivation
  Core/GhClient.cs       one paginated GraphQL search through `gh api graphql`, run with the tracked account's token
  Core/PrClassifier.cs   pure decision rules (reviewer and author side, to-do ordering)
  Core/Settings.cs       %APPDATA%\PrReviewPanel\settings.json
  Core/TrayIconRenderer.cs  tray icon with the pending count
  Core/WindowsStartup.cs per-user HKCU Run registry toggle ("Iniciar con Windows")
  Models/                records for PRs and classification results
tests/PrReviewPanel.Tests/  xUnit tests for classifier, GraphQL parser, theme parity, and helpers
icon.ico / icon.png      app icon
```

## Rules to keep

- Read-only against GitHub: only `gh auth token`, `gh api user` and `gh api graphql` queries. Never add mutations.
- All decision logic stays in `PrClassifier` as pure functions with tests; the UI only renders a `Snapshot`.
- Colors are `DynamicResource` keys defined in both theme dictionaries. A new color needs a key in `Light.xaml` and `Dark.xaml`; never a hard-coded brush in a view.
- Values from GitHub are shown as text. Links open only `https://github.com/` URLs.
- Release notes: write bilingual notes in English and Spanish (`[English](#english) | [Español](#español)`, no flags or emojis) in `docs/releases/<tag>.md` before pushing a `v*` tag; `release.yml` picks up that file automatically.

## Verify

```powershell
dotnet build PrReviewPanel.slnx -c Release -warnaserror
```

```powershell
dotnet test PrReviewPanel.slnx
```
