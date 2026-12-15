namespace FloatRead.App;

// Window chrome follows the theme. The page and its text keep independent colors and opacity.
internal static class ReaderPalette
{
    private static readonly (string Key, string Dark, string Light)[] Colors =
    [
        ("Surface",   "#17181A", "#FAFAFB"),
        ("Sidebar",   "#0E0F11", "#F0F0F2"),
        ("Field",     "#202124", "#FFFFFF"),
        ("Outline",   "#303135", "#DFDFE2"),
        ("Track",     "#37383D", "#DADBE0"),
        ("Label",     "#E6E6E8", "#222326"),
        ("Secondary", "#96979F", "#63656D"),
        ("ToolInk",   "#A0A1A9", "#5E6069"),
        ("Accent",    "#B8B9C2", "#555661"),
        ("AccentText","#E5E5EA", "#25262A"),
        ("OnAccent",  "#131416", "#FFFFFF"),
        ("Hover",     "#252629", "#E8E8EB"),
        ("Selected",  "#2B2C30", "#E1E1E6"),
        ("Hint",      "#EEB895", "#9B4621")
    ];

    public static void Apply(bool light)
    {
        var resources = Application.Current.Resources;
        foreach (var (key, dark, day) in Colors)
            resources[key] = ReaderViewModel.BrushFor(light ? day : dark, 100);
    }
}
