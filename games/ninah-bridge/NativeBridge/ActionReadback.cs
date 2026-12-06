using System;

namespace Ninah.Native;

public sealed class ActionReadback {
    const double DefaultTransitionTimeoutSeconds = 20;
    readonly string id;
    readonly long initialRevision;
    readonly double timeoutSeconds;
    readonly double transitionTimeoutSeconds;
    double deadline;
    double transitionDeadline;
    bool accepted;
    bool transitionObserved;
    public string Operation { get; }
    public ActionReadback(string id, string operation, long revision, double now, double timeoutSeconds = 8,
        double transitionTimeoutSeconds = DefaultTransitionTimeoutSeconds) {
        this.id = id; Operation = operation; initialRevision = revision;
        this.timeoutSeconds = timeoutSeconds;
        this.transitionTimeoutSeconds = Math.Max(timeoutSeconds, transitionTimeoutSeconds);
        deadline = now + timeoutSeconds;
        transitionDeadline = now + this.transitionTimeoutSeconds;
    }
    public void BeginReadback(double now) {
        deadline = now + timeoutSeconds;
        transitionDeadline = now + transitionTimeoutSeconds;
    }
    public void Accepted() { accepted = true; }
    public NativeResult? Poll(long revision, bool inputReleased, bool motionObserved, double now, bool abandoned,
        bool effectConfirmed = false, bool transitionInProgress = false) {
        if (abandoned) return new NativeResult(false, "unknown", id, "CALLER_DISCONNECTED");
        if (Operation == "move" || Operation == "look") {
            if (inputReleased && accepted) return motionObserved
                ? new NativeResult(true, "completed", id, "VISIBLE_MOTION_OBSERVED")
                : new NativeResult(false, "rejected", id, "NO_VISIBLE_MOTION");
        } else if (accepted && inputReleased && (revision != initialRevision || effectConfirmed)) {
            return new NativeResult(true, "completed", id, effectConfirmed ? "ORIGINAL_EFFECT_CONFIRMED" : "VISIBLE_RESPONSE_OBSERVED");
        }
        transitionObserved |= transitionInProgress;
        return now >= (transitionObserved ? transitionDeadline : deadline)
            ? new NativeResult(false, "unknown", id, "READBACK_NOT_CONFIRMED") : null;
    }
}
