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
            Require(windows.Length == 2 && windows.All(w =>
                !w.IsVisible && !w.IsActive && new WindowInteropHelper(w).Handle == 0),
                "Unexpected window in the rendering process");
            Console.WriteLine("PASS: isolated startup, only two detached views, no window handles.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { temp.Delete(true); }
    }

    private static FrameworkElement Detach(Window window)
    {
        var root = (FrameworkElement)window.Content;
        window.Content = null;
        root.Resources.MergedDictionaries.Add(window.Resources);
        root.DataContext = window.DataContext;
        root.SetValue(System.Windows.Controls.Control.FontFamilyProperty, window.FontFamily);
        root.SetValue(System.Windows.Controls.Control.FontSizeProperty, window.FontSize);
        root.SetValue(System.Windows.Controls.Control.ForegroundProperty, window.Foreground);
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

    private static async Task Check(string output, string data)
    {
        Directory.CreateDirectory(output);
        using var vm = new ReaderViewModel(new LocalStore(data));
        var window = new MainWindow(vm, null);
        var reader = (ReadingSurface)window.FindName("Reader");
        var root = Detach(window);
        Draw(root, 528, 384);
        string sample = Path.Combine(data, "雾港来信.txt");
        string excerpt = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "雾港来信.txt"));
        File.WriteAllText(sample, string.Concat(Enumerable.Repeat(excerpt + "\n", 12)));
        await vm.OpenAsync(sample);
        Require(vm.HasBook, "Failed to load sample");
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Draw(root, 528, 384, Path.Combine(output, "reader.png"));
        reader.Scroll(40);
        Require(vm.Position.Offset > 0, "Expected reader to scroll");
        vm.Flush();
        var saved = vm.Position;
        await vm.OpenAsync(sample);
        Require(vm.Position == saved, "Progress did not restore");
        vm.Options.PaperOpacity = 35;
        Require(vm.PageBrush.Opacity == .35 && vm.Options.InkOpacity == 100, "Linked opacity");
        vm.ToggleMode.Execute(null);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var pure = Draw(root, 528, 384, Path.Combine(output, "text.png"));
        var bytes = new byte[528 * 384 * 4];
        pure.CopyPixels(bytes, 528 * 4, 0);
        Require(vm.PageBrush.Opacity == 0 && bytes[(12 * 528 + 12) * 4 + 3] == 0 &&
            Enumerable.Range(0, bytes.Length / 4).Any(i => bytes[4 * i + 3] == 255), "Expected transparent paper and visible ink");
        vm.ToggleMode.Execute(null);
        Require(vm.PageBrush.Opacity == .35, "Background opacity not restored");
        vm.Options.PaperOpacity = 94;
        using var binding = new HotkeyBinding(new NullHost());
        binding.Change(vm.Options.Hotkey);
        var settings = new SettingsWindow(vm, binding);
        var settingsRoot = Detach(settings);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Draw(settingsRoot, 388, 550, Path.Combine(output, "settings.png"));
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
}
