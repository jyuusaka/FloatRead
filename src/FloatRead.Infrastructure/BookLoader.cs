using System.Text;
using FloatRead.Core;
using FloatRead.Models;

namespace FloatRead.Infrastructure;

public static class BookLoader
{
    public static Book Load(string path, CancellationToken token = default)
    {
        path = Path.GetFullPath(path);
        using var stream = File.OpenRead(path);
        var book = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".txt" => ReadText(stream, path, token),
            ".epub" => EpubReader.Read(stream, path, token),
            _ => throw new InvalidDataException("请选择 TXT 或 EPUB 文件。")
        };
        if (string.IsNullOrWhiteSpace(book.Text)) throw new InvalidDataException("书中没有可阅读的文字。");
        return book;
    }

    private static Book ReadText(FileStream stream, string path, CancellationToken token)
    {
        Span<byte> sample = stackalloc byte[4096];
        sample = sample[..stream.ReadAtLeast(sample, sample.Length, false)];
        var encoding = Detect(sample);
        string text;
        try { text = Decode(stream, encoding, token); }
        catch (DecoderFallbackException) when (encoding.CodePage == 65001)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            encoding = Encoding.GetEncoding("GB18030");
            text = Decode(stream, encoding, token);
        }
        text = text.ReplaceLineEndings("\n");
        return new(path, Path.GetFileNameWithoutExtension(path), text, ChapterIndex.Scan(text, token), encoding.WebName);
    }

    private static Encoding Detect(ReadOnlySpan<byte> sample)
    {
        if (sample.StartsWith(Encoding.Unicode.Preamble)) return Encoding.Unicode;
        if (sample.StartsWith(Encoding.BigEndianUnicode.Preamble)) return Encoding.BigEndianUnicode;
        if (sample.StartsWith(Encoding.UTF8.Preamble)) return Encoding.UTF8;

        // Without a BOM, look for aligned ASCII and line separators in UTF-16.
        int even = 0, odd = 0;
        for (int i = 1; i < sample.Length; i += 2)
        {
            if (sample[i - 1] == 0 && sample[i] is > 0 and < 128) even++;
            if (sample[i] == 0 && sample[i - 1] is > 0 and < 128) odd++;
        }
        if (odd > even * 3 && odd >= 2) return Encoding.Unicode;
        if (even > odd * 3 && even >= 2) return Encoding.BigEndianUnicode;
        return new UTF8Encoding(false, true);
    }

    private static string Decode(Stream stream, Encoding encoding, CancellationToken token)
    {
        stream.Position = 0;
        using var reader = new StreamReader(stream, encoding, true, 65536, true);
        var text = new StringBuilder();
        var buffer = new char[32768];
        int n;
        while ((n = reader.Read(buffer)) > 0)
        {
            token.ThrowIfCancellationRequested();
            text.Append(buffer, 0, n);
        }
        return text.ToString();
    }
}
