using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PrReviewPanel.Tests;

public class ThemeParityTests
{
    private static readonly XNamespace XamlX = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly Regex DynamicResourceRegex = new(@"\{DynamicResource\s+([A-Za-z0-9_]+)\}", RegexOptions.Compiled);
    private static readonly Regex HexColorRegex = new(@"#[0-9A-Fa-f]{3,8}\b", RegexOptions.Compiled);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "PrReviewPanel.csproj")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate repository root.");
    }

    private static HashSet<string> ThemeKeys(string relativePath)
    {
        var doc = XDocument.Load(Path.Combine(RepoRoot(), relativePath));
        return doc.Root!
            .Elements()
            .Select(e => e.Attribute(XamlX + "Key")?.Value)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
    }

    [Fact]
    public void Light_and_dark_themes_define_identical_resource_keys()
    {
        var light = ThemeKeys(Path.Combine("src", "Themes", "Light.xaml"));
        var dark = ThemeKeys(Path.Combine("src", "Themes", "Dark.xaml"));

        Assert.NotEmpty(light);
        Assert.Equal(light, dark);
    }

    [Fact]
    public void Views_only_reference_defined_theme_keys_and_contain_no_hardcoded_hex_brushes()
    {
        var root = RepoRoot();
        var themeKeys = ThemeKeys(Path.Combine("src", "Themes", "Light.xaml"));
        var mainWindowXaml = File.ReadAllText(Path.Combine(root, "src", "MainWindow.xaml"));
        var settingsWindowXaml = File.ReadAllText(Path.Combine(root, "src", "SettingsWindow.xaml"));
        var trayFlyoutXaml = File.ReadAllText(Path.Combine(root, "src", "TrayFlyoutWindow.xaml"));
        var appXaml = File.ReadAllText(Path.Combine(root, "src", "App.xaml"));

        Assert.Empty(HexColorRegex.Matches(mainWindowXaml));
        Assert.Empty(HexColorRegex.Matches(settingsWindowXaml));
        Assert.Empty(HexColorRegex.Matches(trayFlyoutXaml));
        Assert.Empty(HexColorRegex.Matches(appXaml));

        var referencedKeys = DynamicResourceRegex.Matches(mainWindowXaml + "\n" + settingsWindowXaml + "\n" + trayFlyoutXaml + "\n" + appXaml)
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(referencedKeys);
        Assert.Subset(themeKeys, referencedKeys);
    }
}
