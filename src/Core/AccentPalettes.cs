using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace PrReviewPanel.Core;

/// <summary>Named Pastel-Tech accent palettes and safe custom-hex derivation for Light and Dark themes.</summary>
public static class AccentPalettes
{
    public const string DefaultKey = "lavender";
    public const string CustomKey = "custom";

    public sealed record PaletteOption(string Key, string Label, string SwatchLightHex, string SwatchDarkHex);

    public sealed record AccentTokens(
        string AccentHex,
        string LinkInkHex,
        string GradientStartHex,
        string GradientEndHex,
        string ButtonFgHex,
        string GlowHex);

    public static IReadOnlyList<PaletteOption> Options { get; } =
    [
        new("lavender", "Lavanda (Pastel-Tech)", "#8F6FFF", "#A855F7"),
        new("mint", "Menta", "#0F7A5C", "#34D399"),
        new("sky", "Cielo", "#2A5C9A", "#60A5FA"),
        new("rose", "Rosa", "#C23B6B", "#F472B6"),
        new("peach", "Durazno", "#B45309", "#FBBF24"),
        new(CustomKey, "Personalizado (claro / oscuro)", "#8F6FFF", "#A855F7"),
    ];

    private static readonly Dictionary<string, (AccentTokens Light, AccentTokens Dark)> Presets = new(StringComparer.OrdinalIgnoreCase)
    {
        ["lavender"] = (
            new("#8F6FFF", "#5B3FA8", "#C7B8EA", "#A78BFA", "#2A1B5E", "#8F6FFF"),
            new("#A855F7", "#C7B8EA", "#C7B8EA", "#A78BFA", "#2A1B5E", "#A855F7")),
        ["mint"] = (
            new("#0F7A5C", "#0B6149", "#A7F3D0", "#6EE7B7", "#064E3B", "#10B981"),
            new("#34D399", "#A7F3D0", "#A7F3D0", "#6EE7B7", "#064E3B", "#34D399")),
        ["sky"] = (
            new("#2A5C9A", "#1E4B85", "#BAE6FD", "#93C5FD", "#1E3A5F", "#3B82F6"),
            new("#60A5FA", "#BAE6FD", "#BAE6FD", "#93C5FD", "#1E3A5F", "#60A5FA")),
        ["rose"] = (
            new("#C23B6B", "#9D2B63", "#FBCFE8", "#F9A8D4", "#6B1A3B", "#E11D74"),
            new("#F472B6", "#FBCFE8", "#FBCFE8", "#F9A8D4", "#6B1A3B", "#F472B6")),
        ["peach"] = (
            new("#B45309", "#92400E", "#FDE68A", "#FDBA74", "#5C2D0C", "#F59E0B"),
            new("#FBBF24", "#FDE68A", "#FDE68A", "#FDBA74", "#5C2D0C", "#FBBF24")),
    };

    public static string NormalizeKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return DefaultKey;
        var k = key.Trim().ToLowerInvariant();
        if (k == CustomKey || Presets.ContainsKey(k)) return k;
        return DefaultKey;
    }

    public static bool TryParseHex(string? input, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(input)) return false;
        var s = input.Trim().TrimStart('#');
        if (s.Length != 6) return false;
        if (!uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
            return false;
        color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    public static string FormatHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static AccentTokens Resolve(string? paletteKey, string? customHex, bool dark) =>
        Resolve(paletteKey, customHex, customHex, customHex, dark);

    public static AccentTokens Resolve(
        string? paletteKey,
        string? customLightHex,
        string? customDarkHex,
        string? legacyCustomHex,
        bool dark)
    {
        var key = NormalizeKey(paletteKey);
        if (key == CustomKey)
        {
            var preferred = dark ? customDarkHex : customLightHex;
            var alternate = dark ? customLightHex : customDarkHex;
            if (TryParseHex(preferred, out var preferredColor))
                return DeriveFromColor(preferredColor, dark);
            if (TryParseHex(legacyCustomHex, out var legacyColor))
                return DeriveFromColor(legacyColor, dark);
            if (TryParseHex(alternate, out var alternateColor))
                return DeriveFromColor(alternateColor, dark);
        }
        if (Presets.TryGetValue(key, out var pair))
            return dark ? pair.Dark : pair.Light;
        var fallback = Presets[DefaultKey];
        return dark ? fallback.Dark : fallback.Light;
    }

    public static AccentTokens DeriveFromColor(Color baseColor, bool dark)
    {
        var (h, s, _) = RgbToHsl(baseColor);
        var sat = Math.Clamp(s, 0.25, 0.85);

        var accent = HslToRgb(h, sat, dark ? 0.68 : 0.46);
        var linkInk = HslToRgb(h, Math.Clamp(sat * 0.9, 0.22, 0.78), dark ? 0.82 : 0.36);
        var gradStart = HslToRgb(h, Math.Clamp(sat * 0.75, 0.25, 0.72), 0.84);
        var gradEnd = HslToRgb(h, Math.Clamp(sat * 0.85, 0.30, 0.80), 0.74);
        var buttonFg = HslToRgb(h, Math.Clamp(sat * 0.75, 0.25, 0.75), 0.20);

        return new AccentTokens(
            FormatHex(accent),
            FormatHex(linkInk),
            FormatHex(gradStart),
            FormatHex(gradEnd),
            FormatHex(buttonFg),
            FormatHex(accent));
    }

    /// <summary>Applies the resolved accent tokens onto a theme ResourceDictionary.</summary>
    public static void ApplyTo(ResourceDictionary target, string? paletteKey, string? customHex, bool dark) =>
        ApplyTo(target, paletteKey, customHex, customHex, customHex, dark);

    /// <summary>Applies the resolved accent tokens (with independent Light/Dark custom hex) onto a theme ResourceDictionary.</summary>
    public static void ApplyTo(
        ResourceDictionary target,
        string? paletteKey,
        string? customLightHex,
        string? customDarkHex,
        string? legacyCustomHex,
        bool dark)
    {
        var t = Resolve(paletteKey, customLightHex, customDarkHex, legacyCustomHex, dark);
        target["Accent"] = BrushFromHex(t.AccentHex);
        target["LinkInk"] = BrushFromHex(t.LinkInkHex);
        target["PrimaryButtonFg"] = BrushFromHex(t.ButtonFgHex);
        var grad = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0),
        };
        grad.GradientStops.Add(new GradientStop(ColorFromHex(t.GradientStartHex), 0));
        grad.GradientStops.Add(new GradientStop(ColorFromHex(t.GradientEndHex), 1));
        grad.Freeze();
        target["PrimaryGradient"] = grad;

        var glow = new DropShadowEffect
        {
            Color = ColorFromHex(t.GlowHex),
            Opacity = 0.30,
            BlurRadius = 20,
            ShadowDepth = 0,
        };
        glow.Freeze();
        target["Glow"] = glow;
    }

    public static Color ColorFromHex(string hex) =>
        TryParseHex(hex, out var c) ? c : Color.FromRgb(0x8F, 0x6F, 0xFF);

    public static SolidColorBrush BrushFromHex(string hex)
    {
        var brush = new SolidColorBrush(ColorFromHex(hex));
        brush.Freeze();
        return brush;
    }

    private static (double H, double S, double L) RgbToHsl(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double h = 0, s = 0, l = (max + min) / 2.0;

        if (Math.Abs(max - min) > 1e-6)
        {
            double d = max - min;
            s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
            if (Math.Abs(max - r) < 1e-6) h = ((g - b) / d) + (g < b ? 6 : 0);
            else if (Math.Abs(max - g) < 1e-6) h = ((b - r) / d) + 2;
            else h = ((r - g) / d) + 4;
            h /= 6.0;
        }
        return (h, s, l);
    }

    private static Color HslToRgb(double h, double s, double l)
    {
        double r, g, b;
        if (Math.Abs(s) < 1e-6)
        {
            r = g = b = l;
        }
        else
        {
            static double HueToRgb(double p, double q, double t)
            {
                if (t < 0) t += 1;
                if (t > 1) t -= 1;
                if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
                if (t < 1.0 / 2.0) return q;
                if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
                return p;
            }
            double q = l < 0.5 ? l * (1.0 + s) : l + s - l * s;
            double p = 2.0 * l - q;
            r = HueToRgb(p, q, h + 1.0 / 3.0);
            g = HueToRgb(p, q, h);
            b = HueToRgb(p, q, h - 1.0 / 3.0);
        }
        return Color.FromRgb(
            (byte)Math.Round(Math.Clamp(r, 0, 1) * 255),
            (byte)Math.Round(Math.Clamp(g, 0, 1) * 255),
            (byte)Math.Round(Math.Clamp(b, 0, 1) * 255));
    }
}
