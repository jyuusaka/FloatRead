using FloatRead.Models;

namespace FloatRead.Core.Tests;

public class LayoutTests
{
    [Theory]
    [InlineData("雾港来信。", "雾港来", "信。")]
    [InlineData("林遥说「好」", "林遥说", "「好」")]
    [InlineData("看见花🌸！」", "看见花", "🌸！」")]
    public void ChinesePunctuationStaysWithText(string text, string first, string second)
    {
        var page = new PageLayout(text);
        page.Arrange(4, 100, 10, _ => 1, default);
        Assert.Equal(new[] { first, second }, page.VisibleLines().Select(x => x.Text));
    }

    [Fact]
    public void RepeatedStepsRestoreWithSubLinePrecision()
    {
        var page = new PageLayout(new string('字', 1000));
        page.Arrange(120, 80, 30, _ => 12, default);
        for (int i = 0; i < 10; i++) page.Scroll(40);
        Assert.Equal(new Position(130, 10), page.Current);
        var before = page.VisibleLines().ToList();
        page.Seek(new(999, 0));
        page.Scroll(1000);
        Assert.Equal(1, page.Fraction);
        page.Seek(new(130, 10));
        Assert.Equal(before, page.VisibleLines().ToList());
        page.Scroll(-1000);
        Assert.Equal(default, page.Current);
    }

    [Fact]
    public void ChapterOffsetsAndUnicode()
    {
        const string text = "序言\n第十二章 出发\n🌸花园\ne\u0301\nChapter 3 海\n";
        var chapters = ChapterIndex.Scan(text, default);
        Assert.Equal(3, chapters.Count);
        Assert.Equal(1, ChapterIndex.Find(chapters, text.IndexOf("花园", StringComparison.Ordinal)));
        var page = new PageLayout(text);
        page.Arrange(1, 500, 10, _ => 1, default);
        var lines = page.VisibleLines().Select(x => x.Text).ToList();
        Assert.Contains("🌸", lines);
        Assert.Contains("e\u0301", lines);
        Assert.Equal(text.Replace("\n", ""), string.Concat(lines));
    }

    [Fact]
    public void NoWholeBookMeasurementOnSeek()
    {
        int measured = 0;
        var page = new PageLayout(new string('书', 8_000_000));
        page.Arrange(480, 320, 30, _ => { measured++; return 20; }, default);
        page.Seek(new(7_000_000, 0));
        Assert.InRange(measured, 1, 6144);
        for (int i = 0; i < 500; i++) page.Scroll(40);
        Assert.InRange(page.CachedBlocks, 1, 256);
        Assert.InRange(page.VisibleLines().Count(), 10, 12);
    }
}
