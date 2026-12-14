using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using FloatRead.Models;
using HtmlAgilityPack;

namespace FloatRead.Infrastructure;

internal static class EpubReader
{
    public static Book Read(Stream input, string path, CancellationToken token)
    {
        using var zip = new ZipArchive(input, ZipArchiveMode.Read);
        long budget = 256L * 1024 * 1024;
        ZipArchiveEntry Entry(string name)
        {
            var entry = zip.GetEntry(name) ?? throw new InvalidDataException($"EPUB 缺少文件 {name}");
            if (entry.Length > 32 * 1024 * 1024 || (budget -= entry.Length) < 0)
                throw new InvalidDataException("EPUB 文本解压后过大。");
            return entry;
        }
        XDocument Xml(string name)
        {
            using var data = Entry(name).Open();
            using var reader = XmlReader.Create(data, new() { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            return XDocument.Load(reader);
        }

        var container = Xml("META-INF/container.xml");
        var package = container.Descendants().FirstOrDefault(x => x.Name.LocalName == "rootfile")?
            .Attribute("full-path")?.Value ?? throw new InvalidDataException("无法定位 EPUB 书目。");
        var opf = Xml(package);
        var title = opf.Descendants().FirstOrDefault(x => x.Name.LocalName == "title")?.Value.Trim();
        var manifest = opf.Descendants().Where(x => x.Name.LocalName == "item" && x.Attribute("id") != null)
            .ToDictionary(x => x.Attribute("id")!.Value);
        var bodyText = new StringBuilder();
        var chapters = new List<Chapter>();
        var baseUri = new Uri("https://book.invalid/" + package);
        foreach (var item in opf.Descendants().Where(x => x.Name.LocalName == "itemref"))
        {
            token.ThrowIfCancellationRequested();
            if (!manifest.TryGetValue((string?)item.Attribute("idref") ?? "", out var source)) continue;
            if ((string?)source.Attribute("media-type") is not ("application/xhtml+xml" or "text/html")) continue;
            var uri = new Uri(baseUri, source.Attribute("href")?.Value ?? "");
            using var data = Entry(Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'))).Open();
            var html = new HtmlDocument();
            html.Load(data, Encoding.UTF8, true);
            var body = html.DocumentNode.SelectSingleNode("//body") ?? html.DocumentNode;
            var page = new StringBuilder();
            Extract(body, page, 0);
            var content = page.ToString().Trim();
            if (content.Length == 0) continue;
            var heading = body.SelectSingleNode(".//h1|.//h2|.//h3") ?? html.DocumentNode.SelectSingleNode("//title");
            var label = HtmlEntity.DeEntitize(heading?.InnerText ?? "").Trim();
            if (label.Length == 0) label = $"第 {chapters.Count + 1} 节";
            chapters.Add(new(label, bodyText.Length));
            bodyText.Append(content).Append('\n');
        }
        if (chapters.Count == 0) throw new InvalidDataException("未找到 EPUB 正文，请确认书籍未加密且包含文本。");
        return new(path, string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(path) : title,
            bodyText.ToString(), chapters, "EPUB");
    }

    private static void Extract(HtmlNode node, StringBuilder output, int depth)
    {
        if (depth > 256) throw new InvalidDataException("EPUB 标签嵌套过深。");
        if (node.Name is "head" or "style" or "script" or "nav" or "rt" or "noscript") return;
        if (node is HtmlTextNode text)
        {
            var s = HtmlEntity.DeEntitize(text.Text).ReplaceLineEndings(" ");
            if (!string.IsNullOrWhiteSpace(s)) output.Append(s);
            else if (output.Length > 0 && output[^1] != '\n') output.Append(' ');
            return;
        }
        bool block = node.Name is "p" or "div" or "li" or "section" or "h1" or "h2" or "h3" or "h4" or "blockquote";
        if (block && output.Length > 0 && output[^1] != '\n') output.Append('\n');
        foreach (var child in node.ChildNodes) Extract(child, output, depth + 1);
        if (node.Name == "br" || (block && output.Length > 0 && output[^1] != '\n')) output.Append('\n');
    }
}
