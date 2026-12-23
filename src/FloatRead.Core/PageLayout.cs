using System.Globalization;
using FloatRead.Models;

namespace FloatRead.Core;

// Stable paragraph boundaries let us wrap backwards after a seek without measuring the whole book.
public sealed class PageLayout
{
    private readonly string _text;
    private readonly List<int> _blocks = [0];
    private readonly Dictionary<int, int[]> _cache = [];
    private Func<string, double> _measure = _ => 1;
    private double _width, _height, _line = 1;
    private int _block, _row;
    private double _pixels;

    public PageLayout(string text, CancellationToken token = default)
    {
        _text = text;
        for (int i = 0; i < text.Length;)
        {
            token.ThrowIfCancellationRequested();
            int end = text.IndexOf('\n', i, Math.Min(2048, text.Length - i));
            i = end >= 0 ? end + 1 : Math.Min(i + 2048, text.Length);
            if (i < text.Length && char.IsLowSurrogate(text[i])) i++;
            if (i < text.Length) _blocks.Add(i);
        }
    }

    public int CachedBlocks => _cache.Count;
    public Position Current => new(Rows(_block)[_row], _pixels);
    public double Fraction => AtEnd() && Current.Offset > 0 ? 1 : (double)Current.Offset / Math.Max(1, _text.Length);

    public void Arrange(double width, double height, double lineHeight, Func<string, double> measure, Position position)
    {
        _width = Math.Max(width, 1);
        _height = Math.Max(height, 1);
        _line = Math.Max(lineHeight, 1);
        _measure = measure;
        _cache.Clear();
        Seek(position);
    }

    public void Seek(Position p)
    {
        int offset = Math.Clamp(p.Offset, 0, Math.Max(0, _text.Length - 1));
        _block = FloorIndex(_blocks.BinarySearch(offset));
        _row = FloorIndex(Array.BinarySearch(Rows(_block), offset));
        _pixels = Math.Clamp(p.Pixels, 0, _line - 0.001);
        ClampBottom();
    }

    private static int FloorIndex(int result) => result >= 0 ? result : ~result - 1;

    public void Scroll(double delta)
    {
        _pixels += delta;
        // Fractional DPI steps can leave a whole-line scroll a few ulps short.
        // Normalize before choosing the row used for chapter and resume offsets.
        double boundary = Math.Round(_pixels / _line) * _line;
        if (Math.Abs(_pixels - boundary) < 1e-8) _pixels = boundary;
        while (_pixels >= _line)
        {
            if (!Advance(ref _block, ref _row)) break;
            _pixels -= _line;
        }
        while (_pixels < 0)
        {
            if (_row > 0) _row--;
            else if (_block > 0) _row = Rows(--_block).Length - 1;
            else { _pixels = 0; break; }
            _pixels += _line;
        }
        if (delta > 0) ClampBottom();
    }

    private double BottomGap()
    {
        int block = _block, row = _row;
        double bottom = _line - _pixels;
        while (bottom <= _height && Advance(ref block, ref row)) bottom += _line;
        return _height - bottom;
    }

    private bool AtEnd() => BottomGap() >= -0.001;
    private void ClampBottom()
    {
        double gap = BottomGap();
        if (gap > 0) Scroll(-gap);
    }

    private bool Advance(ref int block, ref int row)
    {
        if (row + 1 < Rows(block).Length) { row++; return true; }
        if (block + 1 >= _blocks.Count) return false;
        block++;
        row = 0;
        return true;
    }

    public IEnumerable<(string Text, double Y)> VisibleLines()
    {
        int block = _block, row = _row;
        for (double y = -_pixels; y < _height; y += _line)
        {
            int start = Rows(block)[row];
            bool more = Advance(ref block, ref row);
            int end = more ? Rows(block)[row] : _text.Length;
            yield return (_text[start..end].TrimEnd('\n'), y);
            if (!more) break;
        }
    }

    private int[] Rows(int block)
    {
        if (_cache.TryGetValue(block, out var rows)) return rows;
        int start = _blocks[block];
        int end = block + 1 < _blocks.Count ? _blocks[block + 1] : _text.Length;
        List<int> starts = [start];
        // Remember the last legal break so punctuation can travel with its word
        // without measuring a glyph twice or splitting a Unicode text element.
        int lastBreak = start;
        double widthBeforeBreak = 0;
        double x = 0;
        for (int i = start; i < end && _text[i] != '\n';)
        {
            string glyph = StringInfo.GetNextTextElement(_text, i);
            double width = _measure(glyph);
            if (i > starts[^1] && !"，。！？、；：）》】」』”’…％".Contains(_text[i])
                && !"（《【「『“‘".Contains(_text[i - 1]))
            {
                lastBreak = i;
                widthBeforeBreak = x;
            }
            if (x > 0 && x + width > _width)
            {
                bool fits = lastBreak > starts[^1] && x - widthBeforeBreak + width <= _width;
                starts.Add(fits ? lastBreak : i);
                x = fits ? x - widthBeforeBreak : 0;
            }
            x += width;
            i += glyph.Length;
        }
        if (_cache.Count >= 256) _cache.Clear();
        return _cache[block] = starts.ToArray();
    }
}
