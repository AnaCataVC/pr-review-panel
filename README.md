# PR Review Panel

A small Windows tray app that shows which GitHub pull requests are waiting on you: PRs where you are a reviewer, and your own PRs with comments to answer. It is the desktop version of a weekly "PR Reviews Check" routine. It only reads: it never reviews, comments, approves or merges.

The tray icon shows how many PRs wait on you. Left-clicking the tray icon opens a compact popover with your pending PRs (`Te toca`) and quick actions (click any PR to open it in GitHub, refresh, or open the full panel); double-clicking or choosing *Abrir* opens the full window. When notifications are enabled, a balloon appears for newly detected pending PRs—clicking a single-PR notification opens that PR directly in GitHub.

## What it shows

- **Te toca**: everything waiting on you, most urgent first.
  1. *Responder*: your PRs with a change request newer than your last commit, an unresolved thread where someone else has the last word, or a comment after your latest activity.
  2. *Re-review*: PRs where you requested changes or only commented, and the author has since pushed or replied.
  3. *Revisar*: PRs where your review was requested and you have not reviewed yet. A comment-only review counts as reviewed.
- **Como revisora**: every open PR where you are a reviewer, with its overall review status, your verdict and what it asks of you.
- **Mis PRs**: all your open PRs, with overall review status, who reviewed and who is still pending.
- **Listos para mergear**: your open, non-draft, non-hold PRs that are approved and ready to merge.

Each PR row shows its overall review status (`Aprobado`, `Cambios pedidos`, `Comentado`, `Pendiente`, `Draft`) and supports right-clicking to **Copiar link** or **Abrir en GitHub**. The header also displays the active `@login` (and organization filter, if set).

Drafts, titles starting with `WIP` and hold labels (`wip`, `do not review`, `on hold`, `blocked`) are treated as on hold.

### Known limits

- A hold or abandonment declared only in a comment ("don't review yet", "continues in #123") is not detected, and neither are duplicate PRs. Both need reading prose; mark such PRs as draft or label them.
- A top-level comment counts as waiting on you unless its author approved afterwards; the app cannot tell a question from a thank-you.

## Requirements

- Windows 10 or 11 with the [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0).
- [GitHub CLI](https://cli.github.com/) signed in to the account you want to track (`gh auth login`). The app asks `gh` for that account's token, so it works even when another account is active.
- Optional: the [Outfit](https://fonts.google.com/specimen/Outfit) and [Inter](https://fonts.google.com/specimen/Inter) fonts. Without them the app falls back to Segoe UI Variable.

## Install

Download and run `PrReviewPanel-Setup-<version>.exe` from [GitHub Releases](https://github.com/AnaCataVC/pr-review-panel/releases). It installs per-user into `%LOCALAPPDATA%\Programs\PR Review Panel` (no administrator privileges required), adds a Start Menu shortcut, optionally registers Windows sign-in startup, and includes a standard Windows uninstaller.

## Build and run

```powershell
dotnet build PrReviewPanel.slnx -c Release
```

```powershell
dotnet publish src\PrReviewPanel.csproj -c Release -o publish
```

To build the Windows installer locally (requires [Inno Setup 6](https://jrsoftware.org/isinfo.php)):

```powershell
iscc installer\PrReviewPanel.iss
```

This produces `dist\PrReviewPanel-Setup-<version>.exe`.

Tests and local pre-push hook:

```powershell
dotnet test PrReviewPanel.slnx
git config core.hooksPath .githooks
```

CI/CD workflows, git hooks, and runtime automations are documented in [docs/automations.md](docs/automations.md).

## Settings

`%APPDATA%\PrReviewPanel\settings.json`, opened from the tray menu (*Configuración…*). Changes apply on the next refresh. The tray menu also includes *Iniciar con Windows* to toggle automatic launch at Windows sign-in (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`).

| Key | Default | Meaning |
|---|---|---|
| `Login` | active `gh` account on first run | GitHub account to track |
| `Org` | empty (all) | Limit the search to one organization |
| `RefreshMinutes` | `15` | Refresh interval, 2 to 240 |
| `Theme` | `system` | `system` follows Windows; `light` or `dark` pins one. Also in the tray menu (*Tema*). |
| `AccentPalette` | `lavender` | Accent color preset: `lavender`, `mint`, `sky`, `rose`, `peach`, or `custom` |
| `CustomAccentHex` | empty | Legacy shared `#RRGGBB` fallback when mode-specific custom colors are empty |
| `CustomAccentLightHex` | empty | Custom `#RRGGBB` accent color for Light mode when `AccentPalette` is `custom` |
| `CustomAccentDarkHex` | empty | Custom `#RRGGBB` accent color for Dark mode when `AccentPalette` is `custom` |
| `StartMinimized` | `false` | Start hidden in the system tray instead of opening the main window on launch |
| `NotificationsEnabled` | `true` | Show tray balloon notifications when new pending PRs appear |

## Design

Colors, type and shapes follow the Pastel-Tech design system, in light and dark, with theme-aware scrollbars, complete interactive states, and configurable accent palettes (`lavender`, `mint`, `sky`, `rose`, `peach`, or a custom `#RRGGBB` hex derived into harmonious light/dark tokens). All color tokens live in `src/Themes/Light.xaml` and `src/Themes/Dark.xaml`—no hardcoded hex colors exist in views or `App.xaml`. Its soft card shadow is left out on purpose: in WPF it renders each card to a separate bitmap and costs tens of MB at high DPI.

UX states, microcopy, and form ergonomics are documented in [docs/ux/settings-and-panel-ux.md](docs/ux/settings-and-panel-ux.md).
