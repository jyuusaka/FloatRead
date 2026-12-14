using System.ComponentModel;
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
    private bool _exit;

    public MainWindow(ReaderViewModel vm, string? file)
    {
        _vm = vm;
        DataContext = vm;
        InitializeComponent();
        Reader.Attach(vm);
        var o = vm.Options;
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
        };
        Closing += OnClosing;
    }

    private void CreateTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("显示 / 隐藏", null, (_, _) => ToggleVisible());
        menu.Items.Add("打开小说", null, (_, _) => { RestoreReader(); OpenFile(this, new()); });
        menu.Items.Add("普通 / 纯文字", null, (_, _) => _vm.ToggleMode.Execute(null));
        menu.Items.Add("阅读设置", null, (_, _) => { RestoreReader(); OpenSettings(this, new()); });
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

    private void OpenChapters(object sender, RoutedEventArgs e)
    {
        if (_vm.Book is not { } book) return;
        int index = ChapterIndex.Find(book.Chapters, _vm.Position.Offset);
        Choose("章节目录", book.Chapters, nameof(Chapter.Name), index, item =>
        {
            if (_vm.Book == book) Reader.Jump(((Chapter)item).Offset);
        });
    }

    private void OpenRecent(object sender, RoutedEventArgs e)
    {
        _vm.Flush();
        Choose("最近阅读", _vm.Recent().Select(x => new RecentRow(
            $"{x.Title}    {x.Fraction * 100:0.#}%    {x.LastRead:MM-dd HH:mm}", x.Path
        )).ToList(), nameof(RecentRow.Label), 0, item => _ = _vm.OpenAsync(((RecentRow)item).Path));
    }

    private record RecentRow(string Label, string Path);

    private void Choose(string title, System.Collections.IEnumerable items, string label, int index, Action<object> select)
    {
        _picker?.Close();
        var list = new ListBox { ItemsSource = items, DisplayMemberPath = label, SelectedIndex = index,
            BorderThickness = new Thickness(0), Padding = new Thickness(8), FontSize = 15 };
        var box = new Window { Title = title, Owner = this, Width = 390, Height = 420,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        _picker = box;
        var panel = new DockPanel { Margin = new Thickness(12) };
        var button = new Button { Content = "打开选中项", Background = BrushForButton(), Margin = new Thickness(0, 10, 0, 0), IsDefault = true };
        DockPanel.SetDock(button, Dock.Bottom);
        panel.Children.Add(button);
        panel.Children.Add(list);
        box.Content = panel;
        void Accept()
        {
            if (list.SelectedItem == null) return;
            box.Close();
            select(list.SelectedItem);
        }
        list.MouseDoubleClick += (_, _) => Accept();
        button.Click += (_, _) => Accept();
        box.Closed += (_, _) => { _picker = null; Reader.Focus(); };
        box.PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) box.Close(); };
        box.Show();
        list.Focus();
        if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
        else button.Content = "暂无阅读记录";
    }

    private static Brush BrushForButton() => ReaderViewModel.BrushFor("#CDEADE", 100);

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        if (_settings != null) { _settings.Activate(); return; }
        _settings = new SettingsWindow(_vm, _hotkey.Binding) { Owner = this };
        _settings.Closed += (_, _) => { _settings = null; Reader.Focus(); };
        _settings.Show();
    }

    private void RestoreReader()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
        Reader.Focus();
    }

    private void ToggleVisible()
    {
        if (IsVisible && WindowState != WindowState.Minimized) HideReader(this, new());
        else RestoreReader();
    }

    private void HideReader(object sender, RoutedEventArgs e)
    {
        _picker?.Close();
        _settings?.Close();
        _vm.Flush();
        Hide();
    }

    private void CloseReader(object sender, RoutedEventArgs e) => Close();

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_exit && _vm.Options.CloseToTray)
        {
            e.Cancel = true;
            HideReader(this, new());
            return;
        }
        _hotkey.Dispose();
        _tray.Visible = false;
        _tray.ContextMenuStrip?.Dispose();
        _tray.Dispose();
        _vm.Dispose();
    }
}
