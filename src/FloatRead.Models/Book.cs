namespace FloatRead.Models;

public record Chapter(string Name, int Offset);
public record Book(string Path, string Title, string Text, IReadOnlyList<Chapter> Chapters, string Format);
public readonly record struct Position(int Offset, double Pixels);
public record History(string Path, string Title, Position Position, double Fraction, DateTime LastRead);
