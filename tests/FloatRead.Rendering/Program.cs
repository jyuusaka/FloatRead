using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FloatRead.App;
using FloatRead.Infrastructure;
using FloatRead.Core;
using FloatRead.Models;

// Run from an STA console, never start Application.Run or create a window handle.
// Only detached controls are measured. No desktop input, focus requests or global hotkeys.
internal static class Program
{
    private sealed class NullHost : IShortcutHost
    {
        public bool Register(int id, Shortcut key) => true;
        public void Unregister(int id) { }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        var temp = Directory.CreateTempSubdirectory("FloatRead-Render");
        try
        {
            // WPF queues Startup even without Application.Run(). Never construct
            // FloatRead.App.App here. Its startup handler opens the real reader.
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            bool startupObserved = false;
            app.Startup += (_, _) => startupObserved = true;
            app.Resources = new ResourceDictionary
            {
                Source = new Uri("/FloatRead;component/ReaderStyles.xaml", UriKind.Relative)
            };
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            app.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Require(startupObserved && app.Windows.Count == 0, "Unexpected application startup");
            var task = Check(args.FirstOrDefault() ?? "artifacts/render", temp.FullName);
            while (!task.IsCompleted) app.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            task.GetAwaiter().GetResult();
            app.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var windows = app.Windows.Cast<Window>().ToArray();
            Require(windows.Length == 4 && windows.All(w =>
                !w.IsVisible && !w.IsActive && new WindowInteropHelper(w).Handle == 0),
                "Unexpected window in the rendering process");
            Console.WriteLine("PASS: isolated startup, only four detached views, no window handles.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { temp.Delete(true); }
    }

    private static FrameworkElement Detach(Window window)
    {
        var root = (FrameworkElement)window.Content;
        window.Content = null;
        // Detached trees are outside Application.Windows, so register them with
        // the shared resources to receive the same palette invalidations.
        root.Resources.MergedDictionaries.Add(Application.Current.Resources);
        root.Resources.MergedDictionaries.Add(window.Resources);
        root.DataContext = window.DataContext;
        root.SetValue(System.Windows.Controls.Control.FontFamilyProperty, window.FontFamily);
        root.SetValue(System.Windows.Controls.Control.FontSizeProperty, window.FontSize);
        root.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "Label");
        return root;
    }

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static RenderTargetBitmap Draw(FrameworkElement root, int w, int h, string? file = null)
    {
        Require(PresentationSource.FromVisual(root) == null, "Expected a detached visual");
        root.Measure(new Size(w, h));
        root.Arrange(new Rect(0, 0, w, h));
        root.UpdateLayout();
        var image = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        image.Render(root);
        if (file != null)
        {
            using var output = File.Create(file);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            encoder.Save(output);
        }
        return image;
    }

    private static void CheckWheel(ReadingSurface reader, ReaderViewModel vm, FrameworkElement root, string output)
    {
        // Drive frames with a deterministic clock. No OS input or desktop presentation.
        reader.Jump(0);
        var top = vm.Position;
        reader.QueueWheel(-120, 3, TimeSpan.Zero);
        Require(vm.Position == top, "Wheel jumped before the first frame");
        for (int ms = 16; ms <= 160; ms += 16)
        {
            var previous = vm.Position;
            reader.AdvanceWheel(TimeSpan.FromMilliseconds(ms));
            Require(vm.Position.Offset > previous.Offset ||
                vm.Position.Offset == previous.Offset && vm.Position.Pixels > previous.Pixels,
                $"Expected forward movement at {ms} ms");
            Draw(root, 528, 384, ms is 16 or 80 or 160 ? Path.Combine(output, $"wheel-{ms}.png") : null);
        }
        var end = vm.Position;
        reader.Jump(0);
        var glyph = new FormattedText("阅", System.Globalization.CultureInfo.GetCultureInfo("zh-CN"),
            FlowDirection.LeftToRight, new Typeface(vm.Options.Font), vm.Options.Size, Brushes.Black, 1);
        reader.Scroll(3 * (Math.Ceiling(glyph.Height) + vm.Options.LineGap));
        Require(vm.Position == end, "Wheel changed the configured scroll distance");

        reader.QueueWheel(120, 3, TimeSpan.Zero);
        reader.AdvanceWheel(TimeSpan.FromMilliseconds(80));
        Require(vm.Position.Offset < end.Offset, "Upward motion did not reverse");
        reader.Scroll(40);
        var keyboard = vm.Position;
        reader.AdvanceWheel(TimeSpan.FromSeconds(1));
        Require(vm.Position == keyboard, "Wheel continued after keyboard scrolling");
        reader.QueueWheel(-120, -1, TimeSpan.Zero);
        reader.AdvanceWheel(TimeSpan.FromMilliseconds(160));
        var page = vm.Position;
        reader.Jump(keyboard.Offset);
        reader.Scroll(keyboard.Pixels + reader.ActualHeight);
        Require(vm.Position == page, "Page scrolling did not use the viewport height");
        reader.QueueWheel(-120, 3, TimeSpan.Zero);
        reader.Jump(0);
        reader.AdvanceWheel(TimeSpan.FromSeconds(1));
        Require(vm.Position == top, "Navigation left pending motion");
        reader.QueueWheel(120, 3, TimeSpan.Zero);
        reader.AdvanceWheel(TimeSpan.FromMilliseconds(40));
        reader.AdvanceWheel(TimeSpan.FromMilliseconds(160));
        Require(vm.Position == top, "Wheel moved past the start of the book");
        Console.WriteLine("PASS: 10 detached wheel frames, distance, direction, page, keyboard and navigation.");
    }

    private static async Task Check(string output, string data)
    {
        Directory.CreateDirectory(output);
        using var vm = new ReaderViewModel(new LocalStore(data));
        var window = new MainWindow(vm, null);
        var reader = (ReadingSurface)window.FindName("Reader");
        var tools = (System.Windows.Controls.Grid)window.FindName("Chrome");
        var root = Detach(window);
        Draw(root, 528, 384, Path.Combine(output, "welcome.png"));
        Require(vm.ToolsVisible && !window.ShowInTaskbar, "Welcome screen or taskbar default");
        Require(vm.Options is { LightTheme: false, Size: 16, Ink: "#CDCDD1", Paper: "#18191B", PaperOpacity: 85 }, "Ink defaults");
        string sample = Path.Combine(data, "雾港来信.txt");
        string excerpt = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "雾港来信.txt"));
        File.WriteAllText(sample, string.Concat(Enumerable.Repeat(excerpt + "\n", 12)));
        await vm.OpenAsync(sample);
        Require(vm.HasBook, "Failed to load sample");
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        CheckWheel(reader, vm, root, output);
        reader.Scroll(32);
        var idle = Draw(root, 528, 384, Path.Combine(output, "idle.png"));
        Require(!vm.ToolsVisible && !tools.IsHitTestVisible && tools.Opacity == 0, "Idle tools visible");
        var anchor = vm.Position;
        var bounds = reader.TransformToAncestor(root).TransformBounds(new Rect(reader.RenderSize));
        vm.PointerInside = true;
        var active = Draw(root, 528, 384, Path.Combine(output, "reader.png"));
        Require(tools.IsHitTestVisible && tools.Opacity == 1, "Hover tools hidden");
        Require(vm.Position == anchor && reader.TransformToAncestor(root).TransformBounds(new Rect(reader.RenderSize)) == bounds,
            "Revealing controls displaced the reading viewport");
        var crop = new Int32Rect((int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height);
        var a = new byte[crop.Width * crop.Height * 4];
        var b = new byte[a.Length];
        idle.CopyPixels(crop, a, crop.Width * 4, 0);
        active.CopyPixels(crop, b, crop.Width * 4, 0);
        Require(a.SequenceEqual(b), "Controls changed the rendered text");
        vm.PointerInside = false;
        vm.Options.AutoHideTools = false;
        Require(tools.IsHitTestVisible && tools.Opacity == 1, "Always-visible setting ignored");
        vm.Options.AutoHideTools = true;
        vm.PointerInside = true;
        reader.Jump(0);
        Require(!vm.HasPrevious && vm.HasNext, "First chapter navigation");
        var next = (System.Windows.Controls.Button)window.FindName("Next");
        var previous = (System.Windows.Controls.Button)window.FindName("Previous");
        next.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Require(vm.ChapterNumber == 1 && vm.HasPrevious, "Next chapter navigation");
        previous.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Require(vm.ChapterNumber == 0 && !vm.HasPrevious, "Previous chapter navigation");
        reader.Scroll(40);
        Require(vm.Position.Offset > 0, "Expected reader to scroll");
        vm.Flush();
        var saved = vm.Position;
        await vm.OpenAsync(sample);
        Require(vm.Position == saved, "Progress did not restore");
        reader.Jump(0);
        vm.Options.PaperOpacity = 35;
        Require(vm.PageBrush.Opacity == .35 && vm.Options.InkOpacity == 100, "Linked opacity");
        vm.ToggleMode.Execute(null);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(!vm.ToolsVisible && !tools.IsHitTestVisible && tools.Opacity == 0, "Text-only mode exposed controls");
        var pure = Draw(root, 528, 384, Path.Combine(output, "text.png"));
        var bytes = new byte[528 * 384 * 4];
        pure.CopyPixels(bytes, 528 * 4, 0);
        Require(vm.PageBrush.Opacity == 0 && bytes[(12 * 528 + 12) * 4 + 3] == 0 &&
            Enumerable.Range(0, bytes.Length / 4).Any(i => bytes[4 * i + 3] == 255), "Expected transparent paper and visible ink");
        // Windows skips zero-alpha pixels in layered windows, even if WPF sees a hit.
        // The sample starts with "第一章". Probe all three cells, including the hollow 一.
        int Alpha(int x, int y) => bytes[((crop.Y + y) * 528 + crop.X + x) * 4 + 3];
        int cell = vm.Options.Size;
        int height = (int)Math.Ceiling(new FormattedText("阅", System.Globalization.CultureInfo.GetCultureInfo("zh-CN"),
            FlowDirection.LeftToRight, new Typeface(vm.Options.Font), cell, Brushes.Black, 1).Height);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < 3 * cell; x++)
                Require(Alpha(x, y) > 0, $"Click-through hole at ({x}, {y}) in text-only mode");
        Require(Alpha(cell + 2, 1) == 1, "Expected minimal alpha inside the second cell");
        // InputHitTest excludes detached, non-visible controls. Inspect the visual tree directly.
        DependencyObject? hit = null;
        VisualTreeHelper.HitTest(root,
            candidate => candidate is UIElement element && (!element.IsHitTestVisible || element.Visibility != Visibility.Visible)
                ? HitTestFilterBehavior.ContinueSkipSelfAndChildren : HitTestFilterBehavior.Continue,
            result => { hit = result.VisualHit; return HitTestResultBehavior.Stop; },
            new PointHitTestParameters(new Point(crop.X + cell + 2, crop.Y + 1)));
        Require(hit == reader && reader.Focusable, $"Expected a focusable reader under the second cell, found {hit}");
        Require(Alpha(2, height + 3) == 0 && Alpha(crop.Width - 5, 4) == 0,
            "Line gap or end-of-line whitespace intercepted clicks");
        reader.QueueWheel(-120, 1, TimeSpan.Zero);
        reader.AdvanceWheel(TimeSpan.FromMilliseconds(40));
        Draw(root, 528, 384).CopyPixels(bytes, 528 * 4, 0);
        Require(vm.Position.Pixels > 0 && Alpha(2, 1) > 0 && Alpha(2, height - 1) == 0,
            "Text-only hit area did not follow the animated frame");
        reader.Jump(0);
        vm.Options.Tracking = 5;
        reader.Scroll(6);
        Draw(root, 528, 384).CopyPixels(bytes, 528 * 4, 0);
        Require(Alpha(2 * (cell + 5) + cell - 1, 0) > 0 && Alpha(2, height - 3) == 0,
            "Cell coverage did not follow tracking and scroll offset");
        vm.Options.Tracking = 0;
        reader.Jump(0);
        vm.ToggleMode.Execute(null);
        Require(vm.PageBrush.Opacity == .35, "Background opacity not restored");
        vm.Options.PaperOpacity = 0;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Draw(root, 528, 384).CopyPixels(bytes, 528 * 4, 0);
        Require(Alpha(cell + 2, 1) == 0, "Text-only click area remained after switching modes");
        Console.WriteLine("PASS: full text cells, transparent gaps, scrolling, tracking and mode reset.");
        vm.Options.PaperOpacity = 85;
        reader.Jump(0);
        using var binding = new HotkeyBinding(new NullHost());
        binding.Change(vm.Options.Hotkey);
        var settings = new SettingsWindow(vm, binding);
        var settingsRoot = Detach(settings);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Draw(settingsRoot, 546, 464, Path.Combine(output, "settings.png"));
        vm.Options.SelectTheme(true);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(vm.Options.Ink == "#27282C" && vm.PageBrush.Opacity == .94, "Light palette");
        var light = Draw(root, 528, 384, Path.Combine(output, "light.png"));
        var lightSettings = Draw(settingsRoot, 546, 464, Path.Combine(output, "light-settings.png"));
        Require(IsLight(light) && IsLight(lightSettings), "Light theme not applied to both surfaces");
        vm.Options.SelectTheme(false);
        var tabs = (System.Windows.Controls.TabControl)settings.FindName("SettingsTabs");
        var beforePreview = vm.Position;
        tabs.SelectedIndex = 1;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Draw(settingsRoot, 546, 464, Path.Combine(output, "type.png"));
        Require(vm.Position == beforePreview, "Type sample displaced the book");
        tabs.SelectedIndex = 2;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var dark = Draw(settingsRoot, 546, 464, Path.Combine(output, "keys.png"));
        Require(!IsLight(dark), "Settings did not return to the dark theme");
        Draw(root, 374, 205, Path.Combine(output, "compact.png"));
        Draw(root, 528, 384);
        Require(vm.Options.Ink == "#CDCDD1" && vm.PageBrush.Opacity == .85, "Ink palette not restored");
        var picker = new BookListWindow("章节目录", vm.Book!.Chapters.Select(c => c.Name).ToArray(), 1);
        var pickerRoot = Detach(picker);
        Draw(pickerRoot, 390, 420, Path.Combine(output, "chapters.png"));
        var cloud = new CloudWindow(vm);
        Draw(Detach(cloud), 422, 426, Path.Combine(output, "cloud.png"));
        Require(vm.Cloud.Address == "" && vm.Cloud.Rows.Length == 0, "Cloud sharing must be opt-in");
        Console.WriteLine("PASS: hover leaves text pixels and position unchanged, tray default, pure mode and themes.");
        var input = (System.Windows.Controls.TextBox)settings.FindName("StepInput");
        var before = vm.Position;
        input.SetCurrentValue(System.Windows.Controls.TextBox.TextProperty, "65");
        Require(vm.Position == before && vm.Options.Step == 65, "Settings binding affected progress or failed to apply");
        Require(new WindowInteropHelper(window).Handle == 0 && new WindowInteropHelper(settings).Handle == 0, "Unexpected HWND");
        string large = Path.Combine(data, "长篇.txt");
        File.WriteAllText(large, string.Concat(Enumerable.Repeat(excerpt + "\n", 35000)));
        var sw = Stopwatch.StartNew();
        await vm.OpenAsync(large);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Draw(root, 528, 384);
        Require(vm.Book?.Path == large, "Load failed");
        Console.WriteLine($"Offscreen first frame: {new FileInfo(large).Length} bytes in {sw.ElapsedMilliseconds} ms");
        sw.Restart();
        for (int i = 0; i < 100; i++)
        {
            reader.Scroll(40);
            Draw(root, 528, 384);
        }
        Console.WriteLine($"100 offscreen scrolls with WPF rendering: {sw.ElapsedMilliseconds} ms");
        Console.WriteLine("PASS: detached WPF reader, settings, alpha, progress, large book.");
    }

    private static bool IsLight(BitmapSource image)
    {
        var color = new byte[4];
        image.CopyPixels(new Int32Rect(8, 12, 1, 1), color, 4, 0);
        return color[1] > 180;
    }
}
