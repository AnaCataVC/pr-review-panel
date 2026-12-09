# Repository Automations

Inventory and operational guide for the engineering, CI/CD, and runtime automations implemented in **PR Review Panel**.

## Summary Inventory

| Component | Path | Category | Trigger | Status |
| :--- | :--- | :--- | :--- | :--- |
| Continuous Integration | `.github/workflows/ci.yml` | `CI/CD` | `push` and `pull_request` on `main` | `[HEALTHY]` |
| Tag-Driven Release | `.github/workflows/release.yml` | `CI/CD` | `push` of `v*` tags | `[HEALTHY]` |
| Root Solution | `PrReviewPanel.slnx` | `Build/Dev` | Local / CI `dotnet` CLI commands | `[HEALTHY]` |
| Theme & View Guardrails | `tests/PrReviewPanel.Tests/ThemeParityTests.cs` | `Build/Dev` | Every `dotnet test` execution | `[HEALTHY]` |
| Pre-Push Quality Gate | `.githooks/pre-push` | `Git Hook` | `git push` (when `core.hooksPath` is set) | `[HEALTHY]` |
| Windows Sign-In Startup | `src/Core/WindowsStartup.cs` | `Domain/Job` | Tray context menu (*Iniciar con Windows*) | `[HEALTHY]` |
| Background PR Polling | `src/App.xaml.cs` (`DispatcherTimer`) | `Domain/Job` | Startup + interval (`2..240` min, default `15`) | `[HEALTHY]` |
| System Theme Sync | `src/App.xaml.cs` (`SystemEvents.UserPreferenceChanged`) | `Domain/Job` | Windows light/dark app theme change | `[HEALTHY]` |

---

## 1. CI/CD Workflows

CI verification and release publishing are intentionally decoupled into separate workflows.

### Continuous Integration (`.github/workflows/ci.yml`)
- **Triggers:** Every `push` to `main` and every `pull_request` targeting `main`. Superseded runs on feature branches cancel automatically via `concurrency`.
- **Permissions:** Read-only (`contents: read`).
- **Steps (`windows-latest`, .NET `9.0.x`):**
  1. `dotnet restore PrReviewPanel.slnx`
  2. `dotnet build PrReviewPanel.slnx -c Release --no-restore -warnaserror`
  3. `dotnet test PrReviewPanel.slnx -c Release --no-build --nologo --verbosity minimal`

### Automated Releases (`.github/workflows/release.yml`)
- **Triggers:** Pushing a semantic version tag matching `v*` (for example, `v1.1.0`).
- **Permissions:** `contents: write` (to create the GitHub Release and upload the executable).
- **Steps (`windows-latest`, .NET `9.0.x`):**
  1. Executes the full `Release` xUnit suite (`dotnet test PrReviewPanel.slnx -c Release`).
  2. Extracts the version from `GITHUB_REF_NAME`, publishes the deterministic `win-x64` application (`publish/`) with `Version`, `AssemblyVersion`, and `FileVersion` stamped, and compiles the Inno Setup installer (`dist/PrReviewPanel-Setup-<version>.exe`).
  3. Publishes a GitHub Release via `gh release create --generate-notes --verify-tag` containing only `PrReviewPanel-Setup-<version>.exe` (GitHub computes SHA-256 digests natively for release assets).

To cut a release from `main`:

```powershell
git tag v1.1.0
git push origin v1.1.0
```

---

## 2. Build, Solution & Architecture Guardrails

### Root Solution (`PrReviewPanel.slnx`)
Aggregates `src/PrReviewPanel.csproj` and `tests/PrReviewPanel.Tests/PrReviewPanel.Tests.csproj` so developers and CI pipelines can restore, build, and test from the repository root:

```powershell
dotnet build PrReviewPanel.slnx -c Release -warnaserror
dotnet test PrReviewPanel.slnx -c Release
```

### Theme Parity & View Invariants (`ThemeParityTests.cs`)
Automated unit tests enforce the Pastel-Tech UI rules on every test run:
- `src/Themes/Light.xaml` and `src/Themes/Dark.xaml` must expose the exact same set of `x:Key` resource tokens.
- `src/MainWindow.xaml` must not contain hard-coded `#RRGGBB` brush literals.
- Every `{DynamicResource ...}` referenced across `src/MainWindow.xaml` and `src/App.xaml` must exist in the theme dictionaries.

---

## 3. Git Lifecycle Hooks (`.githooks/pre-push`)

A versioned POSIX `sh` hook (pinned to `LF` line endings via `.gitattributes`) runs automatically prior to `git push`:
1. Scans tracked files to block accidental leaks of local Windows user-profile paths (`%USERPROFILE%`).
2. Runs `dotnet test PrReviewPanel.slnx -c Release --nologo --verbosity quiet`.

### One-Time Local Activation

```powershell
git config core.hooksPath .githooks
```

---

## 4. Runtime & Desktop Automations

- **Windows Sign-In Toggle (`src/Core/WindowsStartup.cs`):** The tray menu item *Iniciar con Windows* manages `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\PrReviewPanel` for the current user without requiring administrator privileges or manual `shell:startup` shortcuts. It syncs its checked state dynamically whenever the tray menu opens and ignores `dotnet.exe` host invocations during development.
- **Periodic PR Refresh (`src/App.xaml.cs`):** A `DispatcherTimer` guarded by a single-instance named mutex (`Local\PrReviewPanel.Single`), a non-reentrant `_busy` flag, and a 2-minute `CancellationTokenSource` queries GitHub GraphQL at the configured `SafeRefreshMinutes` interval (`2` to `240` minutes) and emits balloon notifications only for newly surfaced `Todo` items.
- **OS Theme Synchronization (`src/App.xaml.cs`):** Subscribes to `SystemEvents.UserPreferenceChanged` when `Theme` is `"system"`, swapping `Themes/Light.xaml` and `Themes/Dark.xaml` and updating the DWM dark title-bar attribute automatically.
