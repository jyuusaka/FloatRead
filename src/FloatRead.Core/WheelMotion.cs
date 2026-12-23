namespace FloatRead.Core;

// Each notch has its own short curve. Overlapping notches add their motion
// without restarting the previous curve or queuing a long tail.
public sealed class WheelMotion
{
    private readonly record struct Pulse(double Pixels, TimeSpan Start, double DurationMs, double Applied);
    private readonly List<Pulse> _pulses = [];
    private double _remainder;

    public bool IsMoving => _pulses.Count != 0;

    public void Add(int delta, double pixelsPerNotch, TimeSpan now)
    {
        if (delta == 0 || pixelsPerNotch <= 0) return;
        double pixels = -delta / 120d * pixelsPerNotch;
        if (IsMoving && Math.Sign(pixels) != Math.Sign(_pulses[0].Pixels)) Clear();
        // Precision wheels already deliver small, frequent deltas.
        _pulses.Add(new(pixels, now, Math.Abs((double)delta) < 120 ? 80 : 160, 0));
    }

    public double Advance(TimeSpan now, double dpiScale)
    {
        double move = _remainder;
        for (int i = _pulses.Count - 1; i >= 0; i--)
        {
            var pulse = _pulses[i];
            double t = Math.Clamp((now - pulse.Start).TotalMilliseconds / pulse.DurationMs, 0, 1);
            double position = pulse.Pixels * (t * t * (3 - 2 * t));
            move += position - pulse.Applied;
            if (t == 1) _pulses.RemoveAt(i);
            else _pulses[i] = pulse with { Applied = position };
        }

        // Keep intermediate frames aligned to physical pixels. Carry the fraction
        // forward and deliver the exact outstanding distance on the last frame.
        double step = IsMoving ? Math.Truncate(move * dpiScale) / dpiScale : move;
        _remainder = move - step;
        return step;
    }

    public void Clear()
    {
        _pulses.Clear();
        _remainder = 0;
    }
}
