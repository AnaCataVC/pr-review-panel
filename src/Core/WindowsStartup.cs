using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace PrReviewPanel.Core;

/// <summary>Manages the per-user "Run at Windows sign-in" registry entry under HKCU.</summary>
internal static class WindowsStartup
{
    internal const string DefaultRunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string ValueName = "PrReviewPanel";

    public static bool IsEnabled() => IsEnabled(DefaultRunSubKey, Environment.ProcessPath);

    public static bool SetEnabled(bool enabled) => SetEnabled(enabled, DefaultRunSubKey, Environment.ProcessPath);

    internal static bool IsEnabled(string subKeyPath, string? currentExePath = null)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(subKeyPath, writable: false);
            if (key?.GetValue(ValueName) is not string cmd || string.IsNullOrWhiteSpace(cmd))
                return false;

            return FormatCommand(currentExePath) is { } expected
                ? string.Equals(cmd.Trim(), expected, StringComparison.OrdinalIgnoreCase)
                : true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            return false;
        }
    }

    internal static bool SetEnabled(bool enabled, string subKeyPath, string? exePath)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(subKeyPath, writable: true);
            if (key is null) return false;

            if (!enabled)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                return true;
            }

            if (FormatCommand(exePath) is not { } command)
                return false;

            key.SetValue(ValueName, command, RegistryValueKind.String);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            return false;
        }
    }

    internal static string? FormatCommand(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return null;
        var trimmed = exePath.Trim().Trim('"');
        if (trimmed.Length == 0) return null;
        var name = Path.GetFileNameWithoutExtension(trimmed);
        if (string.Equals(name, "dotnet", StringComparison.OrdinalIgnoreCase)) return null;
        return $"\"{trimmed}\"";
    }
}
