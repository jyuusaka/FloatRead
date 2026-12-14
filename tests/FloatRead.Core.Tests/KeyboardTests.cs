using FloatRead.Models;

namespace FloatRead.Core.Tests;

public class KeyboardTests
{
    [Fact]
    public void AllOrdinaryKeyRangesAndRepeatedPresses()
    {
        var plain = Enumerable.Range(65, 26).Concat(Enumerable.Range(48, 10))
            .Concat(Enumerable.Range(96, 16)).Concat(Enumerable.Range(186, 7))
            .Concat(Enumerable.Range(219, 5)).Append(226).ToArray();
        foreach (var key in plain)
        {
            for (int i = 0; i < 5; i++)
                Assert.True(KeyboardPolicy.ShouldScroll(key, true, true, false, false));
            Assert.False(KeyboardPolicy.ShouldScroll(key, false, true, false, true));
            Assert.False(KeyboardPolicy.ShouldScroll(key, true, false, false, true));
            Assert.False(KeyboardPolicy.ShouldScroll(key, true, true, true, true));
        }
    }

    [Fact]
    public void SpecialKeysAndSpace()
    {
        int[] special = [8, 9, 13, 16, 17, 18, 20, 27, 33, 34, 35, 36, 37, 38, 39, 40,
            45, 46, 91, 92, 112, 123, 135, 144, 145, 160, 161, 162, 163, 164, 165, 229];
        foreach (int key in special)
            Assert.False(KeyboardPolicy.ShouldScroll(key, true, true, false, true));
        Assert.True(KeyboardPolicy.ShouldScroll(32, true, true, false, true));
        Assert.False(KeyboardPolicy.ShouldScroll(32, true, true, false, false));
        Assert.Equal(40, new Preferences().Step);
    }

    private sealed class Host : IShortcutHost
    {
        public Dictionary<int, Shortcut> Keys { get; } = [];
        public bool Register(int id, Shortcut key) => key.VirtualKey != 65 && Keys.TryAdd(id, key);
        public void Unregister(int id) => Keys.Remove(id);
    }

    [Fact]
    public void ToggleConflictChangeAndExit()
    {
        var host = new Host();
        var hotkey = new HotkeyBinding(host);
        Assert.False(hotkey.Change(new(0, 72)));
        Assert.False(hotkey.Change(new(4, 72)));
        Assert.Empty(host.Keys);
        bool visible = true;
        hotkey.Pressed += () => visible = !visible;
        Assert.True(hotkey.Change(new(3, 72)));
        int first = host.Keys.Single().Key;
        Assert.True(hotkey.Handle(first));
        Assert.False(visible);
        Assert.False(hotkey.Change(new(3, 65)));
        Assert.True(hotkey.Handle(first));
        Assert.True(visible);
        Assert.True(hotkey.Change(new(2, 74)));
        Assert.False(hotkey.Handle(first));
        Assert.Single(host.Keys);
        hotkey.Dispose();
        Assert.Empty(host.Keys);
        Assert.False(hotkey.Handle(first));
    }
}
