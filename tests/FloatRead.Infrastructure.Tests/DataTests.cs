using System.IO.Compression;
using System.Text;
using FloatRead.Models;
using FloatRead.Core;
using System.Diagnostics;
using Xunit.Abstractions;

namespace FloatRead.Infrastructure.Tests;

public class DataTests(ITestOutputHelper log) : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("FloatRead").FullName;
    public void Dispose() => Directory.Delete(_root, true);

    [Theory]
    [InlineData(65001, true)]
    [InlineData(65001, false)]
    [InlineData(1200, true)]
    [InlineData(1201, true)]
    [InlineData(1200, false)]
    [InlineData(54936, false)]
    public void DecodeChinese(int codePage, bool bom)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var encoding = Encoding.GetEncoding(codePage);
        const string sample = "第一章 开始\r\n中文段落 123\r\n第二章 结尾\r\n四字节𠮷";
        var path = Path.Combine(_root, "测试.txt");
        File.WriteAllBytes(path, [.. (bom ? encoding.GetPreamble() : Array.Empty<byte>()), .. encoding.GetBytes(sample)]);
        var book = BookLoader.Load(path);
        Assert.Equal(sample.ReplaceLineEndings("\n"), book.Text);
        Assert.Equal(2, book.Chapters.Count);
        Assert.StartsWith("第二章", book.Text[book.Chapters[1].Offset..]);
    }

    [Fact]
    public void EpubSpineOrderRelativePathsAndMarkup()
    {
        var path = Path.Combine(_root, "测试.epub");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            void Entry(string file, string text)
            {
                using var writer = new StreamWriter(zip.CreateEntry(file).Open());
                writer.Write(text);
            }
            Entry("META-INF/container.xml", """<container><rootfiles><rootfile full-path="OPS/book.opf"/></rootfiles></container>""");
            Entry("OPS/book.opf", """
                <package xmlns="http://www.idpf.org/2007/opf">
                <metadata><title>夜航</title></metadata>
                <manifest>
                <item id="a" href="a.xhtml" media-type="application/xhtml+xml"/>
                <item id="b" href="../b%20x.xhtml#first" media-type="application/xhtml+xml"/>
                </manifest><spine><itemref idref="b"/><itemref idref="a"/></spine></package>
                """);
            Entry("OPS/a.xhtml", "<html><body><h1>归途</h1><p>日落</p></body></html>");
            Entry("b x.xhtml", "<html><body><h2>清晨</h2><p>山&amp;水<br/>船</p><script>ignore</script></body></html>");
        }
        var book = BookLoader.Load(path);
        Assert.Equal("夜航", book.Title);
        Assert.Equal("清晨\n山&水\n船\n归途\n日落\n", book.Text);
        Assert.Equal("归途", book.Chapters[1].Name);
        Assert.StartsWith("归途", book.Text[book.Chapters[1].Offset..]);
    }

    [Fact]
    public void ThemeSwitchRemembersColorsAndDoesNotAffectLayoutOrKeys()
    {
        using var store = new LocalStore(_root);
        var settings = store.LoadOptions();
        Assert.False(settings.LightTheme);
        Assert.True(settings.AutoHideTools);
        Assert.False(settings.ShowInTaskbar);
        settings.Ink = "#8B9392";
        settings.PaperOpacity = 73;
        settings.Size = 21;
        settings.Step = 18;
        settings.ShowInTaskbar = true;
        settings.AutoHideTools = false;
        settings.SelectTheme(true);
        Assert.Equal("#FBFBFC", settings.Paper);
        settings.Paper = "#EEEEDD";
        settings.InkOpacity = 88;
        store.SaveOptions(settings);

        var reopened = store.LoadOptions();
        Assert.True(reopened.LightTheme);
        reopened.SelectTheme(false);
        Assert.Equal(("#8B9392", 73, 100), (reopened.Ink, reopened.PaperOpacity, reopened.InkOpacity));
        reopened.SelectTheme(true);
        Assert.Equal(("#EEEEDD", 88), (reopened.Paper, reopened.InkOpacity));
        Assert.Equal((21, 18, true, false), (reopened.Size, reopened.Step, reopened.ShowInTaskbar, reopened.AutoHideTools));
        reopened.ResetColors();
        Assert.False(reopened.LightTheme);
        Assert.Null(reopened.AlternateColors);
        Assert.Equal(("#CDCDD1", "#18191B", 85), (reopened.Ink, reopened.Paper, reopened.PaperOpacity));
    }

    [Fact]
    public void PreviewDefaultsUseNeutralColorsInBothThemes()
    {
        using var store = new LocalStore(_root);
        File.WriteAllText(Path.Combine(_root, "settings.json"), """
            {"LightTheme":true,"Ink":"#243732","Paper":"#F6F8F2","PaperOpacity":94,
             "AlternateColors":{"Ink":"#AAAAAA","Paper":"#181818","PaperOpacity":85,"InkOpacity":100}}
            """);
        var options = store.LoadOptions();
        Assert.Equal(("#27282C", "#FBFBFC"), (options.Ink, options.Paper));
        options.SelectTheme(false);
        Assert.Equal(("#CDCDD1", "#18191B"), (options.Ink, options.Paper));
    }

    [Fact]
    public void LegacyDefaultMigratesToDarkWhileCustomAppearanceIsPreserved()
    {
        using var store = new LocalStore(_root);
        string path = Path.Combine(_root, "settings.json");
        File.WriteAllText(path, """{"Ink":"#243732","Paper":"#F6F8F2","PaperOpacity":94,"Size":19,"Step":55}""");
        var stock = store.LoadOptions();
        Assert.Equal((false, "#18191B", 16, 55), (stock.LightTheme, stock.Paper, stock.Size, stock.Step));
        File.WriteAllText(path, """{"Ink":"#112233","Paper":"#DDEEFF","Size":20,"PaperOpacity":75}""");
        var custom = store.LoadOptions();
        Assert.Equal(("#112233", "#DDEEFF", 20, 75), (custom.Ink, custom.Paper, custom.Size, custom.PaperOpacity));
        custom.SelectTheme(false);
        Assert.Equal("#CDCDD1", custom.Ink);
        custom.SelectTheme(true);
        Assert.Equal("#112233", custom.Ink);
    }

    [Fact]
    public void IndependentProgressAndJsonSurviveReopening()
    {
        var a = new Book("a.txt", "甲", "文本", [], "txt");
        var b = a with { Path = "b.txt", Title = "乙" };
        using (var store = new LocalStore(_root))
        {
            store.SaveProgress(a, new(300, 1), .3);
            store.SaveProgress(b, new(80, 5), .7);
            store.SaveProgress(a, new(500, 8.5), .5);
            store.SaveOptions(new() { PaperOpacity = 11, InkOpacity = 88, TextOnly = true, Step = 55, Hotkey = new(2, 89) });
        }
        using var reopened = new LocalStore(_root);
        Assert.Equal(new Position(500, 8.5), reopened.Restore("a.txt"));
        Assert.Equal(new Position(80, 5), reopened.Restore("b.txt"));
        Assert.Equal(2, reopened.Recent().Count);
        var options = reopened.LoadOptions();
        Assert.True(options.TextOnly);
        Assert.Equal((11, 88, 55), (options.PaperOpacity, options.InkOpacity, options.Step));
        Assert.Equal(new Shortcut(2, 89), options.Hotkey);
        File.WriteAllText(Path.Combine(_root, "settings.json"), "{broken");
        Assert.Equal(40, reopened.LoadOptions().Step);
        Assert.Single(Directory.GetFiles(_root, "*.bak"));
    }

    [Fact]
    public void LargeTxt()
    {
        var path = Path.Combine(_root, "大文件.txt");
        using (var writer = new StreamWriter(path))
        {
            var paragraph = new string('书', 200) + "\n";
            for (int i = 0; i < 50000; i++) writer.Write(paragraph);
        }
        var watch = Stopwatch.StartNew();
        var book = BookLoader.Load(path);
        var page = new PageLayout(book.Text);
        page.Arrange(480, 320, 30, _ => 20, default);
        log.WriteLine($"bytes={new FileInfo(path).Length}, load+index={watch.ElapsedMilliseconds}ms");
        watch.Restart();
        for (int i = 0; i < 10000; i++)
        {
            page.Scroll(40);
            _ = page.VisibleLines().Count();
        }
        log.WriteLine($"10000 scrolls (layout only)={watch.ElapsedMilliseconds}ms");
        Assert.Equal(10050000, book.Text.Length);
        Assert.True(page.Current.Offset > 200000);
        Assert.InRange(page.CachedBlocks, 1, 256);
    }
}
