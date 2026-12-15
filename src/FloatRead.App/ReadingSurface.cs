using System.Globalization;
using System.ComponentModel;

namespace FloatRead.App;

public sealed class ReadingSurface : FrameworkElement
{
    // A layered HWND passes clicks through alpha-zero pixels before WPF gets to hit-test.
    private static readonly Brush CellBackground = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
    private readonly Dictionary<string, FormattedText> _glyphs = [];
    private readonly List<(FormattedText Glyph, double X)> _row = [];
    private PageLayout? _layout;
    private ReaderViewModel? _vm;
    private Preferences? _options;
    private Typeface _typeface = null!;
    private Brush _ink = null!;
    private double _dpi;
    private double _line;
    private Point? _drag;

    public void Attach(ReaderViewModel vm)
    {
        _vm = vm;
        _options = vm.Options;
        vm.Loaded += (layout, position) =>
        {
            _layout = layout;
            Reflow(position);
            if (Window.GetWindow(this)?.IsActive == true) Focus();
        };
        vm.Options.PropertyChanged += OptionsChanged;
    }

    // A detached sample shares the renderer but never owns or writes reading progress.
    public void Preview(Preferences options)
    {
        _options = options;
        _layout = new PageLayout("清晨六点，渡船第一次拉响了汽笛。江面上的雾还没有散，码头像是浮在一只白瓷碗里。", default);
        PropertyChangedEventManager.AddHandler(options, OptionsChanged, string.Empty);
        Reflow();
    }

    private void OptionsChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(Preferences.TextOnly)) InvalidateVisual();
        if (args.PropertyName is nameof(Preferences.Font) or nameof(Preferences.Size) or nameof(Preferences.Weight)
            or nameof(Preferences.LineGap) or nameof(Preferences.Tracking) or nameof(Preferences.Ink)
            or nameof(Preferences.InkOpacity)) Reflow();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        Reflow();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Reflow();
    }

    private void Reflow(Position? position = null)
    {
        if (_layout == null || _options == null || ActualWidth <= 0 || ActualHeight <= 0) return;
        var o = _options;
        _typeface = new Typeface(new FontFamily(o.Font), FontStyles.Normal,
            FontWeight.FromOpenTypeWeight(o.Weight), FontStretches.Normal);
        _ink = ReaderViewModel.BrushFor(o.Ink, o.InkOpacity);
        _dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        _glyphs.Clear();
        _line = Math.Ceiling(Glyph("阅").Height) + o.LineGap;
        _layout.Arrange(ActualWidth, ActualHeight, _line, MeasureGlyph, position ?? _vm?.Position ?? default);
        UpdatePosition();
    }

    private FormattedText Glyph(string text)
    {
        if (_glyphs.TryGetValue(text, out var glyph)) return glyph;
        if (_glyphs.Count >= 4096) _glyphs.Clear();
        return _glyphs[text] = new(text == "\t" ? "    " : text, CultureInfo.GetCultureInfo("zh-CN"),
            FlowDirection.LeftToRight, _typeface, _options!.Size, _ink, _dpi);
    }

    private double MeasureGlyph(string text) => Glyph(text).WidthIncludingTrailingWhitespace + _options!.Tracking;

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (_layout == null) return;
        foreach (var (line, y) in _layout.VisibleLines())
        {
            // Avoid a strip of the next line at the bottom after a resize or scroll.
            if (y > 0 && y + Glyph("阅").Height > ActualHeight && ActualHeight >= 2 * _line) break;
            _row.Clear();
            double x = 0, textEnd = 0;
            var chars = StringInfo.GetTextElementEnumerator(line);
            while (chars.MoveNext())
            {
                var text = chars.GetTextElement();
                var glyph = Glyph(text);
                _row.Add((glyph, x));
                x += glyph.WidthIncludingTrailingWhitespace;
                if (!string.IsNullOrWhiteSpace(text)) textEnd = x;
                x += _options!.Tracking;
            }

            // One continuous strip avoids subpixel seams between adjacent cells at fractional DPI.
            if (_vm?.Options.TextOnly == true && textEnd > 0)
                dc.DrawRectangle(CellBackground, null, new Rect(0, y, textEnd, _line - _options!.LineGap));
            foreach (var (glyph, left) in _row)
                dc.DrawText(glyph, new Point(left, y));
        }
    }

    private void UpdatePosition()
    {
        _vm?.Progress(_layout!.Current, _layout.Fraction);
        InvalidateVisual();
    }

    public void Seek(double fraction)
    {
        if (_layout == null) return;
        Jump((int)(_vm!.Book!.Text.Length * fraction));
    }

    public void Jump(int offset)
    {
        if (_layout == null) return;
        _layout.Seek(new(offset, 0));
        UpdatePosition();
    }

    public void Scroll(double pixels)
    {
        if (_layout == null) return;
        _layout.Scroll(pixels);
        UpdatePosition();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        int lines = SystemParameters.WheelScrollLines;
        double distance = lines < 0 ? ActualHeight : lines * _line;
        Scroll(-e.Delta / 120.0 * distance);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        if (e.ClickCount == 2) _vm?.ToggleMode.Execute(null);
        else { _drag = e.GetPosition(this); CaptureMouse(); }
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag is not Point start || e.LeftButton != MouseButtonState.Pressed) return;
        var delta = e.GetPosition(this) - start;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        ReleaseMouseCapture();
        Window.GetWindow(this)?.DragMove();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
    protected override void OnLostMouseCapture(MouseEventArgs e) => _drag = null;
}
