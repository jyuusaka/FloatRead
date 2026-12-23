using Forms = System.Windows.Forms;

namespace FloatRead.App;

public partial class SettingsWindow : Window
{
    private readonly Preferences _options;
    private readonly HotkeyBinding _binding;

    public SettingsWindow(ReaderViewModel vm, HotkeyBinding binding)
    {
        _options = vm.Options;
        _binding = binding;
        InitializeComponent();
        TypefaceList.ItemsSource = Fonts.SystemFontFamilies.OrderBy(x => x.Source).ToList();
        DataContext = _options;
        SamplePaper.DataContext = vm;
        TypeSample.Preview(_options);
        ShowShortcut();
        SourceInitialized += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Height = Math.Min(Height, area.Height);
            double x = Owner.Left + Owner.ActualWidth + 10;
            if (x + Width > area.Right) x = Owner.Left - Width - 10;
            Left = Math.Max(area.Left, Math.Min(x, area.Right - Width));
            Top = Math.Max(area.Top, Math.Min(Owner.Top, area.Bottom - Height));
        };
        Closed += (_, _) => vm.Flush();
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void ChangeTheme(object sender, RoutedEventArgs e) =>
        _options.SelectTheme(((Button)sender).Tag is "Light");

    private void FinishStep(object sender, KeyboardFocusChangedEventArgs e) =>
        StepInput.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();

    private void ShowShortcut()
    {
        var key = _options.Hotkey;
        Capture.Text = new KeyGestureConverter().ConvertToInvariantString(
            new KeyGesture(KeyInterop.KeyFromVirtualKey(key.VirtualKey), (ModifierKeys)key.Modifiers));
        Hint.Text = _binding.Current == null ? "快捷键不可用，请更换组合。" : "";
    }

    private void RecordKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Tab) return;
        e.Handled = true;
        if (e.IsRepeat || key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        var next = new Shortcut((int)Keyboard.Modifiers, KeyInterop.VirtualKeyFromKey(key));
        if (!next.IsSupported())
        {
            Hint.Text = "请使用 Ctrl、Alt 或 Win 配合字母、数字或功能键。";
            return;
        }
        ApplyShortcut(next);
    }

    private void ApplyShortcut(Shortcut key)
    {
        if (!_binding.Change(key)) { Hint.Text = "该组合已被占用或不可用，原快捷键保持不变。"; return; }
        _options.Hotkey = key;
        ShowShortcut();
    }

    private void ChooseColor(object sender, RoutedEventArgs e)
    {
        bool ink = (string)((Button)sender).Tag == "Ink";
        using var dialog = new Forms.ColorDialog
        {
            FullOpen = true,
            Color = System.Drawing.ColorTranslator.FromHtml(ink ? _options.Ink : _options.Paper)
        };
        if (dialog.ShowDialog() != Forms.DialogResult.OK) return;
        var c = dialog.Color;
        string value = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        if (ink) _options.Ink = value;
        else _options.Paper = value;
    }

    private void Reset(object sender, RoutedEventArgs e)
    {
        var defaults = new Preferences();
        _options.Font = defaults.Font;
        _options.Size = defaults.Size;
        _options.Weight = defaults.Weight;
        _options.Tracking = defaults.Tracking;
        _options.LineGap = defaults.LineGap;
        _options.ResetColors();
        _options.ShowInTaskbar = defaults.ShowInTaskbar;
        _options.AutoHideTools = defaults.AutoHideTools;
        _options.SpaceScroll = defaults.SpaceScroll;
        _options.Step = defaults.Step;
        _options.TextOnly = defaults.TextOnly;
        _options.AlwaysOnTop = defaults.AlwaysOnTop;
        _options.CloseToTray = defaults.CloseToTray;
        ApplyShortcut(defaults.Hotkey);
    }

    private void Done(object sender, RoutedEventArgs e) => Close();

    private void OpenCloud(object sender, RoutedEventArgs e) => (Owner as MainWindow)?.OpenCloud();
}
