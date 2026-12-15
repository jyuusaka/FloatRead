using System.Windows.Threading;

namespace FloatRead.App;

internal sealed class ActionCommand(Action execute) : ICommand
{
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => execute();
    public event EventHandler? CanExecuteChanged { add { } remove { } }
}

public sealed class ReaderViewModel : Observable, IDisposable
{
    private readonly LocalStore _store;
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private CancellationTokenSource? _loading;
    private bool _settingsDirty, _bookDirty;
    public Preferences Options { get; }
    public Book? Book { get; private set; }
    public string Title => _loading != null ? "正在打开…" : Book?.Title ?? "浮阅";
    public string Welcome => _loading != null ? "正在整理章节…" : "打开本地书籍";
    public bool HasBook => Book != null;
    public bool PointerInside
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            Notify(nameof(ToolsVisible));
        }
    }
    public bool ToolsVisible => !HasBook || (!Options.TextOnly && (PointerInside || !Options.AutoHideTools));
    public Visibility EmptyVisibility => HasBook ? Visibility.Collapsed : Visibility.Visible;
    public Position Position { get; private set; }
    public int ChapterNumber => Book == null ? -1 : ChapterIndex.Find(Book.Chapters, Position.Offset);
    public string Section => Book == null ? "" : Book.Chapters[ChapterNumber].Name;
    public bool HasPrevious => ChapterNumber > 0;
    public bool HasNext => Book != null && ChapterNumber + 1 < Book.Chapters.Count;
    public double Fraction { get; private set; }
    public string Percent => $"{Fraction * 100:0.0}%";
    public Brush PageBrush => BrushFor(Options.Paper, Options.TextOnly ? 0 : Options.PaperOpacity);
    public ICommand ToggleMode { get; }
    public event Action<PageLayout, Position>? Loaded;
    public event Action<string>? Error;

    public ReaderViewModel(LocalStore store)
    {
        _store = store;
        Options = store.LoadOptions();
        ToggleMode = new ActionCommand(() => Options.TextOnly = !Options.TextOnly);
        Options.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Preferences.Paper) or nameof(Preferences.PaperOpacity) or nameof(Preferences.TextOnly))
                Notify(nameof(PageBrush));
            if (e.PropertyName is nameof(Preferences.TextOnly) or nameof(Preferences.AutoHideTools))
                Notify(nameof(ToolsVisible));
            SettingsChanged();
        };
        _save.Tick += (_, _) => Flush();
    }

    public static Brush BrushFor(string value, int opacity)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value)) { Opacity = opacity / 100d };
        brush.Freeze();
        return brush;
    }

    public List<History> Recent()
    {
        try { return _store.Recent(); }
        catch (Exception ex)
        {
            Error?.Invoke("读取最近记录失败。\n" + ex.Message);
            return [];
        }
    }

    public async Task OpenAsync(string path)
    {
        _loading?.Cancel();
        using var request = new CancellationTokenSource();
        _loading = request;
        Notify(nameof(Title));
        Notify(nameof(Welcome));
        try
        {
            var (book, layout) = await Task.Run(() =>
            {
                var next = BookLoader.Load(path, request.Token);
                return (next, new PageLayout(next.Text, request.Token));
            }, request.Token);
            if (request.IsCancellationRequested) return;
            Flush();
            var saved = _store.Restore(book.Path);
            Book = book;
            Position = saved;
            Loaded?.Invoke(layout, saved);
            Notify(nameof(HasBook));
            Notify(nameof(ToolsVisible));
            Notify(nameof(EmptyVisibility));
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!request.IsCancellationRequested) Error?.Invoke("无法打开书籍。\n" + ex.Message);
        }
        finally
        {
            if (_loading == request)
            {
                _loading = null;
                Notify(nameof(Title));
                Notify(nameof(Welcome));
            }
        }
    }

    public void Progress(Position position, double fraction)
    {
        Position = position;
        Fraction = fraction;
        Notify(nameof(Fraction));
        Notify(nameof(Percent));
        Notify(nameof(Section));
        Notify(nameof(HasPrevious));
        Notify(nameof(HasNext));
        _bookDirty = true;
        _save.Start();
    }

    public void SettingsChanged()
    {
        _settingsDirty = true;
        _save.Start();
    }

    public void Flush()
    {
        _save.Stop();
        try
        {
            if (Book != null && _bookDirty) _store.SaveProgress(Book, Position, Fraction);
            _bookDirty = false;
            if (_settingsDirty) _store.SaveOptions(Options);
            _settingsDirty = false;
        }
        catch (Exception ex) { Error?.Invoke("保存阅读数据失败。\n" + ex.Message); }
    }

    public void Dispose()
    {
        _loading?.Cancel();
        Flush();
        _store.Dispose();
    }
}
