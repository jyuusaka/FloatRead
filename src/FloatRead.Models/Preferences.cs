using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace FloatRead.Models;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Notify([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new(name));

    protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Notify(name);
    }
}

public record Shortcut(int Modifiers = 3, int VirtualKey = 72)
{
    public bool IsSupported() => Modifiers is > 0 and <= 15 && (Modifiers & 0xB) != 0 &&
        VirtualKey is >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A or >= 0x70 and <= 0x87;
}

public record ReadingColors(string Ink, string Paper, int InkOpacity, int PaperOpacity)
{
    public static readonly ReadingColors Dark = new("#CDCDD1", "#18191B", 100, 85);
    public static readonly ReadingColors Light = new("#27282C", "#FBFBFC", 100, 94);
}

public sealed class Preferences : Observable
{
    public string Font { get; set => Set(ref field, string.IsNullOrWhiteSpace(value) ? "Microsoft YaHei UI" : value); } = "Microsoft YaHei UI";
    public int Size { get; set => Set(ref field, Math.Clamp(value, 12, 48)); } = 16;
    public int Weight { get; set => Set(ref field, Math.Clamp(value, 100, 900)); } = 400;
    public int LineGap { get; set => Set(ref field, Math.Clamp(value, 0, 36)); } = 11;
    public int Tracking { get; set => Set(ref field, Math.Clamp(value, 0, 12)); }
    public string Ink { get; set { if (IsColor(value)) Set(ref field, value); } } = ReadingColors.Dark.Ink;
    public string Paper { get; set { if (IsColor(value)) Set(ref field, value); } } = ReadingColors.Dark.Paper;
    public int PaperOpacity { get; set => Set(ref field, Math.Clamp(value, 0, 100)); } = ReadingColors.Dark.PaperOpacity;
    public int InkOpacity { get; set => Set(ref field, Math.Clamp(value, 15, 100)); } = 100;
    public bool TextOnly { get; set => Set(ref field, value); }
    public bool AutoHideTools { get; set => Set(ref field, value); } = true;
    public bool ShowInTaskbar { get; set => Set(ref field, value); }
    [JsonInclude] public bool LightTheme { get; private set => Set(ref field, value); }
    [JsonInclude] public ReadingColors? AlternateColors { get; private set; }
    public bool AlwaysOnTop { get; set => Set(ref field, value); } = true;
    public bool CloseToTray { get; set => Set(ref field, value); } = true;
    public int Step { get; set => Set(ref field, Math.Clamp(value, 1, 600)); } = 40;
    public bool SpaceScroll { get; set => Set(ref field, value); } = true;
    public Shortcut Hotkey { get; set => Set(ref field, value?.IsSupported() == true ? value : new()); } = new();
    public double Width { get; set; } = 528;
    public double Height { get; set; } = 384;
    public double? Left { get; set; }
    public double? Top { get; set; }

    public void SelectTheme(bool light)
    {
        if (LightTheme == light) return;
        var next = AlternateColors ?? (light ? ReadingColors.Light : ReadingColors.Dark);
        AlternateColors = new(Ink, Paper, InkOpacity, PaperOpacity);
        ApplyColors(next);
        LightTheme = light;
    }

    public void ResetColors()
    {
        AlternateColors = null;
        ApplyColors(ReadingColors.Dark);
        LightTheme = false;
    }

    public void UpgradeLegacyColors(bool singlePalette)
    {
        // Only replace exact stock palettes. User-picked colors survive upgrades.
        var oldLight = new ReadingColors("#243732", "#F6F8F2", 100, 94);
        var oldDark = new ReadingColors("#AAAAAA", "#181818", 100, 85);
        var current = new ReadingColors(Ink, Paper, InkOpacity, PaperOpacity);
        if (!singlePalette)
        {
            if (current == (LightTheme ? oldLight : oldDark))
                ApplyColors(LightTheme ? ReadingColors.Light : ReadingColors.Dark);
            if (AlternateColors == (LightTheme ? oldDark : oldLight)) AlternateColors = null;
            return;
        }
        LightTheme = true;
        if (current != oldLight) return;
        ResetColors();
        if (Size == 19) Size = 16;
    }

    private void ApplyColors(ReadingColors colors)
    {
        Ink = colors.Ink;
        Paper = colors.Paper;
        InkOpacity = colors.InkOpacity;
        PaperOpacity = colors.PaperOpacity;
    }

    private static bool IsColor(string? s) => s != null && Regex.IsMatch(s, @"\A#[0-9a-fA-F]{6}\z");
}
