using System;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace Ninah.Native;

internal sealed class BridgeDiagnostics : IDisposable {
    readonly string file;
    readonly Timer timer;
    string stage = "starting";
    string snapshot = "{\"state_utc_ms\":null,\"state\":{}}";
    long stageUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public BridgeDiagnostics(string directory) {
        file = Path.Combine(directory, "bridge-health.json");
        timer = new Timer(_ => Write(), null, 0, 1000);
    }
    public void Stage(string value) { Volatile.Write(ref stageUtc, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()); Volatile.Write(ref stage, value); }
    public void Publish(object value) => Volatile.Write(ref snapshot, JsonSerializer.Serialize(new {
        state_utc_ms=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),state=value }));
    public void Flush() => Write();
    void Write() {
        try {
            // Snapshot selection and file replacement share the lock so a timer write cannot overwrite a newer fault flush.
            lock (file) {
                using var published=JsonDocument.Parse(Volatile.Read(ref snapshot));
                var json = JsonSerializer.Serialize(new { state_utc_ms=published.RootElement.GetProperty("state_utc_ms"), utc_ms=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    stage=Volatile.Read(ref stage), stage_utc_ms=Volatile.Read(ref stageUtc),
                    state=published.RootElement.GetProperty("state") });
                File.WriteAllText(file + ".pending", json);
                File.Move(file + ".pending", file, true);
            }
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* Failed diagnostic I/O must not interrupt the game loop. */ }
    }
    public void Dispose() { timer.Dispose(); Stage("destroyed"); Write(); }
}

public sealed class FrameTimingTracker {
    public const double SlowFrameThresholdSeconds = 1.5;
    readonly double reportCooldownSeconds;
    double lastFrameAt = -1;
    double nextReportAt;
    public double LastDeltaSeconds { get; private set; }
    public double MaxDeltaSeconds { get; private set; }
    public int SlowFrameCount { get; private set; }

    public FrameTimingTracker(double reportCooldownSeconds = 5) => this.reportCooldownSeconds = reportCooldownSeconds;

    public bool Observe(double now, out double deltaSeconds) {
        if (lastFrameAt < 0) { lastFrameAt = now; deltaSeconds = 0; return false; }
        deltaSeconds = Math.Max(0, now - lastFrameAt);
        lastFrameAt = now;
        LastDeltaSeconds = deltaSeconds;
        if (deltaSeconds > MaxDeltaSeconds) MaxDeltaSeconds = deltaSeconds;
        if (deltaSeconds < SlowFrameThresholdSeconds) return false;
        SlowFrameCount++;
        if (now < nextReportAt) return false;
        nextReportAt = now + reportCooldownSeconds;
        return true;
    }
}
