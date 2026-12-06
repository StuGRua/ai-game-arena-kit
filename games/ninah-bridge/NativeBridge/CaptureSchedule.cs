using System;

namespace Ninah.Native;

public sealed class CaptureSchedule {
    readonly double start;
    readonly int count;
    readonly double intervalMs;
    double next;
    public static double DeadlineSeconds(bool sampleEntry, int windowMs) =>
        sampleEntry ? Math.Min(18, Math.Max(14, windowMs / 1000d + 8)) : 16;

    public int Samples { get; private set; }
    public bool Complete => Samples >= count;
    public CaptureSchedule(double now, bool inspection, int windowMs = 1750) {
        if (windowMs < 1750 || windowMs > 10000) throw new ArgumentOutOfRangeException(nameof(windowMs));
        start = next = now;
        count = inspection ? windowMs > 1750 ? 16 : 8 : 1;
        intervalMs = inspection ? (double)windowMs / (count - 1) : 0;
    }
    public int? Due(double now) {
        if (Complete || now < next) return null;
        return (int)Math.Round((now - start) * 1000);
    }
    public void Sampled(double now) {
        if (Due(now) == null) throw new InvalidOperationException("CAPTURE_NOT_DUE");
        Samples++;
        next = now + intervalMs / 1000d;
    }
}
