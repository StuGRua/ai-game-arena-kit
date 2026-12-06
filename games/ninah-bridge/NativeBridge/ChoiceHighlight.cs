using System;

namespace Ninah.Native;

/// <summary>
/// Controller-requested window in which the original option control keeps its
/// selected/hover presentation before the actual submit is sent.
/// Pure timing state so the native contract can be exercised without Unity.
/// </summary>
public sealed class ChoiceHighlight {
    public double Until { get; private set; } = double.NaN;
    public bool Active => !double.IsNaN(Until);
    public bool Due(double now) => Active && now >= Until;
    public void Begin(int milliseconds, double now) {
        if (milliseconds <= 0 || milliseconds > 5000) throw new InvalidOperationException("INVALID_HIGHLIGHT_MS");
        Until = now + milliseconds / 1000.0;
    }
    public void Clear() => Until = double.NaN;
}
