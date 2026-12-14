using FloatRead.Models;

namespace FloatRead.Core;

public interface IShortcutHost
{
    bool Register(int id, Shortcut key);
    void Unregister(int id);
}

public sealed class HotkeyBinding(IShortcutHost host) : IDisposable
{
    private int _id;
    public Shortcut? Current { get; private set; }
    public event Action? Pressed;

    public bool Change(Shortcut key)
    {
        if (Current == key) return true;
        if (!key.IsSupported()) return false;
        // Only release the previous combination once we own the new one.
        int next = _id == 1 ? 2 : 1;
        if (!host.Register(next, key)) return false;
        if (_id != 0) host.Unregister(_id);
        Current = key;
        _id = next;
        return true;
    }

    public bool Handle(int id)
    {
        if (_id == 0 || id != _id) return false;
        Pressed?.Invoke();
        return true;
    }

    public void Dispose()
    {
        if (_id != 0) host.Unregister(_id);
        _id = 0;
        Current = null;
    }
}
