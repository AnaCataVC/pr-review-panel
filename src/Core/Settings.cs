using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace PrReviewPanel.Core;

/// <summary>User settings in %APPDATA%\PrReviewPanel\settings.json, edited by hand from the tray menu.</summary>
public sealed class Settings
{
    /// <summary>GitHub account whose reviews and PRs are tracked. Empty: seeded from gh's active account.</summary>
    public string Login { get; set; } = "";

    /// <summary>Organization to limit the search to. Empty: every repo the account is involved in.</summary>
    public string Org { get; set; } = "";

    public int RefreshMinutes { get; set; } = 15;

    /// <summary>"system" follows the Windows app theme; "light" or "dark" pin one.</summary>
    public string Theme { get; set; } = "system";

    /// <summary>Named accent palette ("lavender", "mint", "sky", "rose", "peach", or "custom").</summary>
    public string AccentPalette { get; set; } = AccentPalettes.DefaultKey;

    /// <summary>Optional custom accent color in #RRGGBB format (legacy shared fallback).</summary>
    public string CustomAccentHex { get; set; } = "";

    /// <summary>Optional custom accent color in #RRGGBB format for Light theme.</summary>
    public string CustomAccentLightHex { get; set; } = "";

    /// <summary>Optional custom accent color in #RRGGBB format for Dark theme.</summary>
    public string CustomAccentDarkHex { get; set; } = "";

    /// <summary>One-time flag so the tray-minimize hint is only shown on the first close.</summary>
    public bool TrayMinimizeHintShown { get; set; }

    /// <summary>Start hidden in the system tray instead of opening the main window on launch.</summary>
    public bool StartMinimized { get; set; }

    /// <summary>Show tray balloon notifications when new to-do PRs appear.</summary>
    public bool NotificationsEnabled { get; set; } = true;

    /// <summary>Hidden DataGrid column headers per grid key ("reviewer", "author", "readyToMerge").</summary>
    public Dictionary<string, List<string>> HiddenColumns { get; set; } = new();

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PrReviewPanel");

    public static string FilePath => Path.Combine(Dir, "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
                loaded.HiddenColumns ??= new();
                return loaded;
            }
        }
        catch (JsonException)
        {
            // A hand-edit broke the file: run on defaults rather than refuse to start; the file is left as is to fix.
        }
        return new Settings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, FilePath, overwrite: true);
    }

    public int SafeRefreshMinutes => Math.Clamp(RefreshMinutes, 2, 240);
}
