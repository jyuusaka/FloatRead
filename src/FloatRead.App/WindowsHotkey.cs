using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace FloatRead.App;

internal sealed class WindowsHotkey : IShortcutHost, IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint hwnd, int id, int modifiers, int key);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(nint hwnd, int id);

    private readonly HwndSource _source;
    public HotkeyBinding Binding { get; }

    public WindowsHotkey(Window window)
    {
        _source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
        Binding = new(this);
        _source.AddHook(OnMessage);
    }

    public bool Register(int id, Shortcut key) =>
        RegisterHotKey(_source.Handle, id, key.Modifiers | 0x4000, key.VirtualKey);
    public void Unregister(int id) => UnregisterHotKey(_source.Handle, id);

    private nint OnMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == 0x0312) handled = Binding.Handle((int)wParam);
        return 0;
    }

    public void Dispose()
    {
        Binding.Dispose();
        _source.RemoveHook(OnMessage);
    }
}
