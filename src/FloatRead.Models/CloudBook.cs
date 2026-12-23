using System.Text.RegularExpressions;

namespace FloatRead.Models;

// The wire format deliberately excludes local paths, settings and screen coordinates.
public sealed record CloudBook(string Id, string Title, string Ext, int Length, int Offset, long Updated, bool Finished)
{
    public const int MaxBytes = 64 * 1024 * 1024;
    public static bool ValidId(string? id) => id != null && Regex.IsMatch(id, @"\A[0-9a-f]{64}\z");
    public bool IsValid(long now) => ValidId(Id) && Ext is "epub" or "txt" &&
        !string.IsNullOrWhiteSpace(Title) && Title.Length <= 256 && !Title.Any(char.IsControl) &&
        Length > 0 && Offset >= 0 && Offset <= Length && Updated > 0 && Updated <= now + 300000;
    public int AtLength(int length) => Finished ? length : (int)Math.Min(length, (long)Offset * length / Length);
    public override string ToString() => $"{Title}    {(Finished ? 100 : 100d * Offset / Length):0.#}%";
}
