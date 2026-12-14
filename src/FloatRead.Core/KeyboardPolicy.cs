namespace FloatRead.Core;

public static class KeyboardPolicy
{
    // Windows virtual keys, independent of WPF focus scopes and the hotkey registration.
    public static bool ShouldScroll(int key, bool active, bool readerFocused, bool modified, bool spaceEnabled)
    {
        if (!active || !readerFocused || modified) return false;
        return key switch
        {
            >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A => true,
            >= 0x60 and <= 0x6F => true, // number pad, including arithmetic
            >= 0xBA and <= 0xC0 or >= 0xDB and <= 0xDF or 0xE2 => true,
            0x20 => spaceEnabled,
            _ => false
        };
    }
}
