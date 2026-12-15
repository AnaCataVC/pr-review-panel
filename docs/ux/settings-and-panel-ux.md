# UX Specification: Settings Dialog & Main Panel Ergonomics

> **Status:** Approved
> **Target Interface:** Desktop (WPF .NET 9)
> **Related Files:** `src/SettingsWindow.xaml`, `src/MainWindow.xaml`, `src/TrayFlyoutWindow.xaml`, `src/App.xaml.cs`, `src/Core/Settings.cs`

## 1. User Intent & Mental Model
- **Primary User Goal:** Configure which GitHub account (`Login`) and optional organization (`Org`) the panel tracks, along with refresh cadence, Windows startup, and theme, without hand-editing JSON in Notepad.
- **Secondary Goals:** Quickly find a specific PR across tabs, jump from summary counters to actionable lists, recover from `gh` errors with one click, and understand tray-minimize behavior on first close.
- **Progressive Disclosure Strategy:** Group settings into three concise sections (GitHub Account & Scope, Refresh & System, Appearance) with safe presets, keeping raw `settings.json` access as a secondary link for advanced users.

## 2. The 5 Essential UX States (Settings Dialog)
| State | Screen Behavior | Actionable Elements & Microcopy |
| :--- | :--- | :--- |
| **Ideal** | Account dropdown populated with authenticated `gh` logins (active account marked), current `Org`, interval preset, startup, start-minimized, notification toggles, and theme selected. | Primary: `"Guardar y actualizar"` · Secondary: `"Cancelar"` · Link: `"Abrir settings.json"` |
| **Empty** | `gh auth status` returns zero authenticated accounts. Inline notice explains why the list is empty. | `"No encontramos sesiones activas de GitHub CLI"` · `"Copiar gh auth login"` · `"Volver a detectar"` |
| **Loading** | Dialog opens immediately; account detection runs asynchronously without freezing controls. | Inline status: `"Detectando cuentas de GitHub…"` |
| **Error** | `gh` CLI is missing or the selected account has no valid token (`gh auth token --user <login>`). | Inline error adjacent to account field (no raw stack traces) + `"Volver a detectar"` |
| **Partial** | Account auto-detection fails, but a saved `Login` exists in `settings.json`. | User can still edit `Org`, interval, startup, theme, or type a login manually and save. |

## 3. Microcopy & Button Directory
| UI Element | Label / Text | Purpose & Feedback |
| :--- | :--- | :--- |
| Settings Primary | `"Guardar y actualizar"` | Validates token, saves `settings.json`, applies theme/startup, triggers refresh |
| Settings Cancel | `"Cancelar"` | Closes dialog without saving (`Esc`) |
| Account Header Chip | `"@login · org"` (clickable) | Opens Settings dialog (`Ctrl+,`) |
| Error Banner Retry | `"Reintentar"` | Re-runs `RefreshAsync()` |
| Error Banner Settings | `"Configurar cuenta"` | Opens Settings dialog to fix account/token |
| Search Clear | `"Limpiar"` | Clears filter text and restores full list |
| First Tray Minimize | `"PRs pendientes sigue ejecutándose en la bandeja del sistema"` | Shown once on first window close (`X`) |
| Tray Flyout Open Full | `"Abrir panel completo"` | Hides the compact tray popover and opens `MainWindow` |

## 4. Interaction Ergonomics & Safety Guardrails
- **Form Validation Strategy:** Validate `Login` on `LostFocus` and before saving; never interrupt initial typing. Default focus lands on the Account selector.
- **Keyboard Shortcuts:** `F5` / `Ctrl+R` refreshes PRs; `Ctrl+,` opens Settings; `Esc` closes Settings or hides `TrayFlyoutWindow`; `Enter` submits Settings.
- **Data Preservation:** During `MainWindow` refresh, keep the previous snapshot visible while disabling/updating the refresh button (`"Actualizando…"`) to avoid layout shift.
