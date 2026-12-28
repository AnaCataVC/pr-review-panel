# UX Specification: Settings Dialog, Accent Customization & Main Panel Ergonomics

> **Status:** Implemented
> **Target Interface:** Desktop (WPF .NET 9)
> **Related Files:** `src/SettingsWindow.xaml`, `src/MainWindow.xaml`, `src/TrayFlyoutWindow.xaml`, `src/App.xaml`, `src/Core/AccentPalettes.cs`, `src/Core/Settings.cs`

## 1. User Intent & Mental Model
- **Primary User Goal:** Track pending GitHub PRs and configure the tracked account (`Login`), optional organization (`Org`), refresh cadence, theme mode, and accent palette without hand-editing JSON.
- **Secondary Goals:** Quickly find a specific PR across tabs, jump from summary counters to actionable lists, recover from `gh` errors with one click, and customize the accent color (preset or custom `#RRGGBB`) with harmonious Light/Dark adaptation.
- **Progressive Disclosure Strategy:** Settings are organized into three concise cards: **Cuenta y alcance** (GitHub login & optional org), **Apariencia (tema y colores)** (Light/Dark/System mode, accent palette with dual swatches, and independent Light/Dark custom HEX fields), and **Actualización y sistema** (refresh cadence, startup, and notifications). Raw `settings.json` stays available as a secondary footer action. In `MainWindow`, a dedicated **`⚙ Configuración`** button sits next to `Actualizar` so theme and color settings are immediately discoverable without guessing that `@login` is clickable.

## 2. The 5 Essential UX States

### Settings Dialog (`SettingsWindow`)
| State | Screen Behavior | Actionable Elements & Microcopy |
| :--- | :--- | :--- |
| **Ideal** | Account dropdown populated with authenticated `gh` logins (active account marked), current `Org`, interval preset, theme mode, accent palette (with swatch), startup, start-minimized, and notifications selected. | Primary: `"Guardar y actualizar"` · Secondary: `"Cancelar"` · Link: `"Abrir settings.json"` |
| **Empty** | `gh auth status` returns zero authenticated accounts. Inline notice explains why the list is empty. | `"No encontramos sesiones activas de GitHub CLI."` · `"Copiar gh auth login"` · `"Volver a detectar"` |
| **Loading** | Dialog opens immediately; account detection runs asynchronously without freezing controls. | Inline status: `"Detectando cuentas de GitHub…"` |
| **Error** | `gh` CLI is missing, account token is invalid, or custom HEX is malformed. | Inline error adjacent to offending field (no raw stack traces) + `"Volver a detectar"` |
| **Partial** | Account auto-detection fails, but a saved `Login` exists in `settings.json`. | User can still edit `Org`, interval, theme, accent palette, startup, or type a login manually and save. |

### Main Panel (`MainWindow`) & Tray Flyout (`TrayFlyoutWindow`)
| State | Screen Behavior | Actionable Elements & Microcopy |
| :--- | :--- | :--- |
| **Ideal** | Counters, headline (`"N PRs te esperan"` / `"Nada te espera"`), and lists/grids populated. | Clickable counter cards, filter input, context menu (`Copiar link` / `Abrir en GitHub`), `"Actualizar"` |
| **Empty** | Every tab (`Te toca`, `Como revisora`, `Mis PRs`, `Listos para mergear`) and `TrayFlyoutWindow` show an empathetic badge (`"Al día"` or `"Sin coincidencias"`). | Explanation text + `"Limpiar filtro"` button when a search or kind filter is active |
| **Loading** | On first fetch (`_last is null`), `TodoLoading` / `LoadingState` explain that GitHub is being queried while buttons show `"Actualizando…"`. | Primary/retry buttons disabled during fetch to prevent duplicate requests |
| **Error** | `ErrorBanner` uses the `PinkBg` / `PinkBorder` / `PinkInk` palette consistently across `MainWindow` and `TrayFlyoutWindow`. | `"Reintentar"` (disabled while busy) and `"Configurar cuenta"` |
| **Partial** | A refresh fails after a previous successful load. | Last valid snapshot remains visible with a notice explaining data is from the previous load |

## 3. Microcopy & Button Directory
| UI Element | Label / Text | Purpose & Feedback |
| :--- | :--- | :--- |
| Settings Primary | `"Guardar y actualizar"` | Validates token and custom HEX, saves `settings.json`, applies theme/palette/startup, triggers refresh |
| Settings Cancel | `"Cancelar"` | Closes dialog without saving (`Esc`) |
| Settings Header Button | `"⚙ Configuración"` | Dedicated button in `MainWindow` header (`Ctrl+,`) for account, theme, and color settings |
| Account Header Chip | `"@login · org"` (clickable) | Shows active account scope and also opens Settings (`Ctrl+,`) |
| Error Banner Retry | `"Reintentar"` | Re-runs `RefreshAsync()` (disabled while busy) |
| Error Banner Settings | `"Configurar cuenta"` | Opens Settings dialog to fix account/token |
| Search Clear | `"Limpiar"` / `"Limpiar filtro"` | Clears filter text/kind and restores full list |
| Zero-Pending Headline | `"Nada te espera"` | Unified across `MainWindow` and `TrayFlyoutWindow` |
| Tray Flyout Open Full | `"Abrir panel completo"` | Hides the compact tray popover and opens `MainWindow` |

## 4. Interaction Ergonomics & Safety Guardrails
- **Form Validation Strategy:** Validate `Login` and `CustomAccentHex` on `LostFocus` and before saving; once an error is shown, clear it automatically on text change as soon as the input becomes valid.
- **Interactive States:** Every interactive control (`PrimaryButton`, `SecondaryButton`, `SubtleChipButton`, `CounterButton`, `FieldComboBox`, flyout PR cards, and theme-aware `ScrollBar`) defines hover, pressed, keyboard focus, and disabled visual states.
- **Accessibility:** Explicit `AutomationProperties.Name` on search and settings inputs.
- **Keyboard Shortcuts:** `F5` / `Ctrl+R` refreshes PRs; `Ctrl+,` opens Settings; `Esc` closes Settings or hides `TrayFlyoutWindow`; `Enter` submits Settings.
