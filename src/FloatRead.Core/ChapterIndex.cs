using System.Text.RegularExpressions;
using FloatRead.Models;

namespace FloatRead.Core;

public static partial class ChapterIndex
{
    [GeneratedRegex(@"^(?:第[零〇一二三四五六七八九十百千万两壹贰叁肆伍陆柒捌玖拾\d]+[章节卷回部篇集]|卷[零一二三四五六七八九十百\d]+|序章|楔子|尾声|后记|番外|chapter\s+[\divxlcdm]+\b)", RegexOptions.IgnoreCase)]
    private static partial Regex Heading();

    public static IReadOnlyList<Chapter> Scan(string text, CancellationToken token)
    {
        var chapters = new List<Chapter>();
        int start = 0;
        foreach (var line in text.AsSpan().EnumerateLines())
        {
            token.ThrowIfCancellationRequested();
            var trimmed = line.Trim();
            if (trimmed.Length is > 0 and <= 96 && Heading().IsMatch(trimmed))
                chapters.Add(new(trimmed.ToString(), start));
            start += line.Length + 1;
        }
        if (chapters.Count == 0 || chapters[0].Offset != 0) chapters.Insert(0, new("开篇", 0));
        return chapters;
    }

    public static int Find(IReadOnlyList<Chapter> chapters, int offset)
    {
        int lo = 0, hi = chapters.Count;
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) / 2;
            if (chapters[mid].Offset <= offset) lo = mid;
            else hi = mid;
        }
        return lo;
    }
}
