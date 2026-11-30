using System.IO;
using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace JacquardStudio;

/// <summary>Applies the Jacquard Vazir default palette while retaining the application's earlier themes.</summary>
public static class ThemeManager
{
    public const string ThemeId = "jacquard";
    private static readonly string[] ThemeKeys = { ThemeId, "dark", "light", "calm", "ocean" };
    public static IReadOnlyList<(string Id, string Name)> AvailableThemes { get; } = Array.AsReadOnly(new[]
    {
        (ThemeId, "ژاکارد — آبی کبالت"),
        ("dark", "تیره — مسی"),
        ("light", "روشن — سبز"),
        ("calm", "آرام — سبز مریم‌گلی"),
        ("ocean", "اقیانوس"),
    });

    public static bool IsLight { get; private set; } = true;
    public static string Current { get; private set; } = ThemeId;
    public static event EventHandler? Changed;
    private static string SettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JacquardStudio", "theme.txt");

    public static bool ReadLight() => Current is ThemeId or "light" or "calm";

    public static void Apply(bool light, bool persist) => Apply(light ? ThemeId : "dark", persist);

    public static void Apply(string theme, bool persist)
    {
        if (!ThemeKeys.Contains(theme, StringComparer.Ordinal)) theme = ThemeId;
        Current = theme;
        IsLight = theme is ThemeId or "light" or "calm";

        var app = Application.Current ?? throw new InvalidOperationException("Application resources are unavailable.");
        var libraryTheme = IsLight ? ApplicationTheme.Light : ApplicationTheme.Dark;
        ApplicationThemeManager.Apply(libraryTheme, WindowBackdropType.None, updateAccent: false);

        var core = Palette(theme);
        var colors = new Dictionary<string, Color>
        {
            ["AppBackground"] = core.App,
            ["HeaderBackground"] = core.Header,
            ["CanvasBackground"] = core.Canvas,
            ["Surface"] = core.Surface,
            ["Border"] = core.Border,
            ["Muted"] = core.Muted,
            ["Accent"] = core.Accent,
            ["IconGlyph"] = core.Accent,
            ["PrimaryText"] = core.Text,
            ["ButtonBackground"] = core.Button,
            ["ButtonBorder"] = core.ButtonBorder,
            ["GalleryBackground"] = core.Gallery,
            ["ListBackground"] = core.List,
            ["ActionBackground"] = core.Action,
            ["AccentForeground"] = core.AccentForeground,
            ["SelectionFill"] = core.Selection,
            ["DangerBackground"] = core.Danger,
            ["GraphBackground"] = core.Graph,
            ["GraphGrid"] = core.Grid,
            ["GraphHeader"] = core.Header,
            ["GraphSurface"] = core.Surface,
            ["GraphNode"] = core.Node,
            ["GraphNodeHeader"] = core.NodeHeader,
            ["GraphPreview"] = core.Preview,
            ["GraphSelection"] = core.Accent,
            ["GraphSelectedItem"] = core.Selected,
            ["GraphSourceImage"] = core.SourceImage,
            ["GraphSourceWeave"] = core.SourceWeave,
            ["GraphSourceBlank"] = core.SourceBlank,
            ["GraphSourceDesign"] = core.SourceDesign,
            ["GraphSourceMachine"] = core.SourceMachine,
            ["GraphSourceDefault"] = core.SourceDefault,
            ["WindowBackground"] = core.App,
            ["WindowForeground"] = core.Text,
        };

        foreach (var (key, color) in colors) app.Resources[key] = new SolidColorBrush(color);
        ApplicationAccentColorManager.Apply(core.Accent, libraryTheme);
        Changed?.Invoke(null, EventArgs.Empty);
        if (!persist) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, theme);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The selected palette remains active in memory if preferences cannot be persisted.
        }
    }

    private static ThemePalette Palette(string theme)
    {
        if (theme == "dark")
            return Make(
                "#1A1A1A", "#202020", "#1D1D1D", "#252525", "#3C3A38", "#ABA59F", "#C9A58B", "#E9E5E0",
                "#30302F", "#464341", "#292827", "#1F1F1F", "#222222", "#31302F", "#1F1F1F", "#252525",
                "#343332", "#2B2A29", "#202020", "#3C3936", "#3B3B49", "#36413C", "#514334", "#453548", "#394452", "#3B3B3B");
        if (theme == "light")
            return Make(
                "#F2F5F8", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#C9D4DD", "#536778", "#147F6E", "#172B3B",
                "#E3EAF0", "#BAC9D4", "#E8EFF3", "#EDF2F5", "#DFE2E4", "#C5C9CD", "#F0F1F2", "#E9EBED",
                "#F8F9FA", "#E2E6E9", "#CDD2D5", "#BDDAED", "#E9F0F7", "#EAF3EE", "#F7EFE2", "#F3EAF4", "#E6EEF3", "#F0F2F4");
        if (theme == "calm")
            return Make(
                "#F4EFE8", "#FCF9F4", "#F3EEE6", "#FBF8F2", "#D7D0C5", "#716D65", "#557361", "#26342E",
                "#EAE5DC", "#CFC8BD", "#F0EBE3", "#FFFCF7", "#EDE8DF", "#DCD5C9", "#F7F2EA", "#F5F0E8",
                "#FBF8F2", "#E5E4D9", "#EEEAE2", "#D4DDD1", "#EAF0E7", "#E7EFE5", "#F7F0E2", "#F3EAF0", "#E8EFE8", "#F1EEE8");
        if (theme == "ocean")
            return Make(
                "#101D2C", "#17293B", "#0B1928", "#1D3042", "#385064", "#A8BECC", "#73C6CB", "#E7F2F4",
                "#294459", "#456277", "#233C4C", "#142636", "#142637", "#253C4C", "#1B3143", "#1D3446",
                "#294257", "#20384A", "#142635", "#365C6C", "#354A59", "#344B4C", "#51483B", "#443D50", "#344C5A", "#334956");

        // Default reference palette: Vazir, white surfaces and restrained Jacquard cobalt.
        return Make(
            "#F4F6FA", "#FBFCFE", "#F8FAFD", "#FFFFFF", "#E1E5EC", "#707887", "#2C60F6", "#181F2B",
            "#F1F4F8", "#D8E0EA", "#F1F5FA", "#FFFFFF", "#F8FAFD", "#E5EBF3", "#FBFCFE", "#FFFFFF",
            "#FFFFFF", "#F2F5FA", "#F4F6FA", "#EDF2FF", "#EDF2FF", "#EAF3F0", "#FFF4E5", "#F5E8F1", "#E9F0F7", "#F3F4F6");
    }

    private static ThemePalette Make(
        string app, string header, string canvas, string surface, string border, string muted, string accent, string text,
        string button, string buttonBorder, string gallery, string list, string graph, string grid, string graphHeader,
        string graphSurface, string node, string nodeHeader, string preview, string selected,
        string sourceImage, string sourceWeave, string sourceBlank, string sourceDesign, string sourceMachine, string sourceDefault)
    {
        Color C(string value) => (Color)ColorConverter.ConvertFromString(value);
        Color selection = C(accent);
        byte alpha = (byte)(accent == "#2C60F6" ? 0x33 : 0x33);
        selection = Color.FromArgb(alpha, selection.R, selection.G, selection.B);
        string action = accent;
        string actionText = IsDarkThemeColor(app) ? "#211D19" : "#FFFFFF";
        string danger = IsDarkThemeColor(app) ? "#563638" : "#FCEBED";
        if (accent == "#147F6E") { action = "#E3EAF0"; actionText = "#172B3B"; selection = C("#33147F6E"); danger = "#F4DFE1"; }
        else if (accent == "#557361") { action = "#EAE5DC"; actionText = "#26342E"; selection = C("#33557361"); danger = "#EBDDD8"; }
        else if (accent == "#73C6CB") { action = accent; actionText = "#10252C"; selection = C("#3373C6CB"); danger = "#543943"; }
        else if (accent == "#C9A58B") { action = accent; actionText = "#211D19"; selection = C("#33C9A58B"); danger = "#563638"; }
        else { action = accent; actionText = "#FFFFFF"; selection = C("#332C60F6"); danger = "#FCEBED"; }
        return new ThemePalette(
            C(app), C(header), C(canvas), C(surface), C(border), C(muted), C(accent), C(text), C(button), C(buttonBorder),
            C(gallery), C(list), C(action), C(actionText), selection, C(danger), C(graph), C(grid), C(graphHeader),
            C(graphSurface), C(node), C(nodeHeader), C(preview), C(selected), C(sourceImage), C(sourceWeave), C(sourceBlank),
            C(sourceDesign), C(sourceMachine), C(sourceDefault));
    }

    private static bool IsDarkThemeColor(string app) => app is "#1A1A1A" or "#101D2C";

    private sealed record ThemePalette(
        Color App, Color Header, Color Canvas, Color Surface, Color Border, Color Muted, Color Accent, Color Text,
        Color Button, Color ButtonBorder, Color Gallery, Color List, Color Action, Color AccentForeground,
        Color Selection, Color Danger, Color Graph, Color Grid, Color GraphHeader, Color GraphSurface, Color Node,
        Color NodeHeader, Color Preview, Color Selected, Color SourceImage, Color SourceWeave, Color SourceBlank,
        Color SourceDesign, Color SourceMachine, Color SourceDefault);
}
