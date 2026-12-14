using System.ComponentModel;
using System.Runtime.CompilerServices;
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

public sealed class Preferences : Observable
{
    public string Font { get; set => Set(ref field, string.IsNullOrWhiteSpace(value) ? "Microsoft YaHei UI" : value); } = "Microsoft YaHei UI";
    public int Size { get; set => Set(ref field, Math.Clamp(value, 12, 48)); } = 19;
    public int Weight { get; set => Set(ref field, Math.Clamp(value, 100, 900)); } = 400;
    public int LineGap { get; set => Set(ref field, Math.Clamp(value, 0, 36)); } = 11;
    public int Tracking { get; set => Set(ref field, Math.Clamp(value, 0, 12)); }
    public string Ink { get; set { if (IsColor(value)) Set(ref field, value); } } = "#243732";
    public string Paper { get; set { if (IsColor(value)) Set(ref field, value); } } = "#F6F8F2";
    public int PaperOpacity { get; set => Set(ref field, Math.Clamp(value, 0, 100)); } = 94;
    public int InkOpacity { get; set => Set(ref field, Math.Clamp(value, 15, 100)); } = 100;
    public bool TextOnly { get; set => Set(ref field, value); }
    public bool AlwaysOnTop { get; set => Set(ref field, value); } = true;
    public bool CloseToTray { get; set => Set(ref field, value); } = true;
    public int Step { get; set => Set(ref field, Math.Clamp(value, 1, 600)); } = 40;
    public bool SpaceScroll { get; set => Set(ref field, value); } = true;
    public Shortcut Hotkey { get; set => Set(ref field, value?.IsSupported() == true ? value : new()); } = new();
    public double Width { get; set; } = 528;
    public double Height { get; set; } = 384;
    public double? Left { get; set; }
    public double? Top { get; set; }

    private static bool IsColor(string? s) => s != null && Regex.IsMatch(s, @"\A#[0-9a-fA-F]{6}\z");
}
