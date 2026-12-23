using System.ComponentModel;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace FloatRead.App;

public partial class MainWindow : Window
{
    private readonly ReaderViewModel _vm;
    private Forms.NotifyIcon _tray = null!;
    private WindowsHotkey _hotkey = null!;
    private SettingsWindow? _settings;
    private Window? _picker;
    private bool _exit, _sending, _sent;

    public MainWindow(ReaderViewModel vm, string? file)
    {
        _vm = vm;
        var o = vm.Options;
        ReaderPalette.Apply(o.LightTheme);
        DataContext = vm;
        InitializeComponent();
        Reader.Attach(vm);
        o.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(Preferences.LightTheme)) ReaderPalette.Apply(o.LightTheme);
        };
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ReaderViewModel.ToolsVisible)) UpdateTools();
        };
        MouseEnter += (_, _) => vm.PointerInside = true;
        MouseLeave += (_, _) => vm.PointerInside = false;
        UpdateTools();
        Width = Math.Clamp(o.Width, MinWidth, Math.Max(MinWidth, SystemParameters.WorkArea.Width));
        Height = Math.Clamp(o.Height, MinHeight, Math.Max(MinHeight, SystemParameters.WorkArea.Height));
        if (o.Left is double x && o.Top is double y &&
            Forms.Screen.AllScreens.Any(s => s.WorkingArea.Contains((int)(x + 30), (int)(y + 20))))
        {
            Left = x;
            Top = y;
        }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;

        SourceInitialized += (_, _) =>
        {
            CreateTray();
            vm.Error += message => MessageBox.Show(this, message, "浮阅", MessageBoxButton.OK, MessageBoxImage.Warning);
            _hotkey = new(this);
            _hotkey.Binding.Pressed += ToggleVisible;
            if (!_hotkey.Binding.Change(o.Hotkey))
                Dispatcher.InvokeAsync(() => MessageBox.Show(this, "全局快捷键冲突或不可用，请在设置中更改。", "浮阅"));
        };
        Loaded += async (_, _) =>
        {
            LocationChanged += RememberBounds;
            SizeChanged += RememberBounds;
            Reader.Focus();
            string? last = file ?? vm.Recent().FirstOrDefault(h => File.Exists(h.Path))?.Path;
            if (last != null) await vm.OpenAsync(last);
            await vm.Cloud.Refresh();
        };
        Closing += OnClosing;
    }

    private void UpdateTools()
    {
        var show = _vm.ToolsVisible;
        Chrome.IsHitTestVisible = show;
        double target = show ? 1 : 0;
        double previous = Chrome.Opacity;
        Chrome.BeginAnimation(OpacityProperty, null);
        Chrome.Opacity = target;
        if (previous != target && IsVisible && _vm.HasBook && !_vm.Options.TextOnly && SystemParameters.ClientAreaAnimation)
        {
            Chrome.BeginAnimation(OpacityProperty, new DoubleAnimation(previous, target,
                TimeSpan.FromMilliseconds(show ? 120 : 150)) { FillBehavior = FillBehavior.Stop });
        }
    }

    private void TogglePin(object sender, RoutedEventArgs e) =>
        _vm.Options.AlwaysOnTop = !_vm.Options.AlwaysOnTop;

    private void CreateTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("显示 / 隐藏", null, (_, _) => ToggleVisible());
        menu.Items.Add("打开小说", null, (_, _) => { RestoreReader(); OpenFile(this, new()); });
        menu.Items.Add("普通 / 纯文字", null, (_, _) => _vm.ToggleMode.Execute(null));
        menu.Items.Add("阅读设置", null, (_, _) => { RestoreReader(); OpenSettings(this, new()); });
        menu.Items.Add("云书架", null, (_, _) => { RestoreReader(); OpenCloud(); });
        menu.Items.Add("退出浮阅", null, (_, _) => { _exit = true; Close(); });
        _tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = "浮阅 · 双击显示或隐藏", ContextMenuStrip = menu, Visible = true
        };
        _tray.DoubleClick += (_, _) => ToggleVisible();
    }

    private void RememberBounds(object? sender, EventArgs e)
    {
        if (WindowState != WindowState.Normal || !IsVisible) return;
        var o = _vm.Options;
        (o.Left, o.Top, o.Width, o.Height) = (Left, Top, ActualWidth, ActualHeight);
        _vm.SettingsChanged();
    }

    private void OnReaderKey(object sender, KeyEventArgs e)
    {
        if (!_vm.HasBook) return;
        if (!KeyboardPolicy.ShouldScroll(KeyInterop.VirtualKeyFromKey(e.Key), IsActive, Reader.IsKeyboardFocused,
                Keyboard.Modifiers != ModifierKeys.None, _vm.Options.SpaceScroll)) return;
        e.Handled = true;
        Reader.Scroll(_vm.Options.Step);
    }

    private void DragTitle(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || Seek.IsMouseOver) return;
        Reader.Focus();
        DragMove();
    }

    private void OnSeek(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (sender is Slider { IsMouseOver: true } && Mouse.LeftButton == MouseButtonState.Pressed &&
            Math.Abs(e.NewValue - _vm.Fraction) > 0.000001)
        {
            Reader.Seek(e.NewValue);
            Reader.Focus();
        }
    }

    private async void OpenFile(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "打开小说", Filter = "小说文件|*.txt;*.epub|文本文档|*.txt|电子书|*.epub" };
        if (dialog.ShowDialog(this) == true) await _vm.OpenAsync(dialog.FileName);
    }

    private async void OpenDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
            await _vm.OpenAsync(files[0]);
    }

    private void ChangeChapter(object sender, RoutedEventArgs e)
    {
        if (_vm.Book is not { } book) return;
        int next = _vm.ChapterNumber + (sender == Previous ? -1 : 1);
        if (next >= 0 && next < book.Chapters.Count) Reader.Jump(book.Chapters[next].Offset);
    }

    private void OpenChapters(object sender, RoutedEventArgs e)
    {
        if (_vm.Book is not { } book) return;
        int index = _vm.ChapterNumber;
        Choose("章节目录", book.Chapters.Select(c => c.Name).ToArray(), index, selected =>
        {
            if (_vm.Book == book) Reader.Jump(book.Chapters[selected].Offset);
        });
    }

    private void OpenRecent(object sender, RoutedEventArgs e)
    {
        _vm.Flush();
        var recent = _vm.Recent();
        Choose("最近阅读", recent.Select(x =>
            $"{x.Title}    {x.Fraction * 100:0.#}%    {x.LastRead:MM-dd HH:mm}").ToArray(),
            0, selected => _ = _vm.OpenAsync(recent[selected].Path));
    }

    private void Choose(string title, IReadOnlyList<string> labels, int index, Action<int> select)
    {
        _picker?.Close();
        var box = new BookListWindow(title, labels, index) { Owner = this };
        _picker = box;
        box.Selected += select;
        box.Closed += (_, _) => { _picker = null; if (IsVisible) Reader.Focus(); };
        box.Show();
    }

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        if (_settings != null) { _settings.Activate(); return; }
        _settings = new SettingsWindow(_vm, _hotkey.Binding) { Owner = this };
        _settings.Closed += (_, _) => { _settings = null; if (IsVisible) Reader.Focus(); };
        _settings.Show();
    }

    internal void OpenCloud()
    {
        _picker?.Close();
        var box = new CloudWindow(_vm) { Owner = this };
        _picker = box;
        box.Closed += (_, _) => { _picker = null; if (IsVisible) Reader.Focus(); };
        box.Show();
    }

    private void RestoreReader()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
        Reader.Focus();
        _ = _vm.Cloud.Refresh();
    }

    private void ToggleVisible()
    {
        if (IsVisible && WindowState != WindowState.Minimized) HideReader(this, new());
        else RestoreReader();
    }

    private void Minimize(object sender, RoutedEventArgs e)
    {
        if (ShowInTaskbar) WindowState = WindowState.Minimized;
        else HideReader(sender, e);
    }

    private void HideReader(object sender, RoutedEventArgs e)
    {
        Hide();
        _vm.PointerInside = false;
        _picker?.Close();
        _settings?.Close();
        _vm.Flush();
        _ = _vm.Cloud.Refresh();
    }

    private void CloseReader(object sender, RoutedEventArgs e) => Close();

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_exit && _vm.Options.CloseToTray)
        {
            e.Cancel = true;
            HideReader(this, new());
            return;
        }
        if (!_sent && _vm.Cloud.Address.Length > 0)
        {
            e.Cancel = true;
            if (_sending) return;
            _sending = true;
            Hide();
            _vm.Flush();
            await _vm.Cloud.SendBeforeExit();
            _sent = true;
            await Dispatcher.InvokeAsync(Close);
            return;
        }
        _hotkey.Dispose();
        _tray.Visible = false;
        _tray.ContextMenuStrip?.Dispose();
        _tray.Dispose();
        _vm.Dispose();
    }
}
