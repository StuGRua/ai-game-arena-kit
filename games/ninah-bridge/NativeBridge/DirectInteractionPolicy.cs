namespace Ninah.Native;

// Original availability and effect checks; elapsed time and unrelated observation changes
// are never sufficient evidence of completion.
public static class DirectInteractionPolicy {
    public static bool SceneExited(bool settled, bool originalSceneLoaded, int originalHandle, int currentHandle) =>
        settled && !originalSceneLoaded && originalHandle != currentHandle;
    public static bool OriginalAvailable(bool enabled, int lockCount, bool hard, bool soft,
        bool targetActive, bool targetLocked) =>
        enabled && lockCount == 0 && hard && soft && targetActive && !targetLocked;

    public static bool PhoneEntered(bool settled, bool phoneCloseUpReady, bool dialogue) =>
        settled && (phoneCloseUpReady || dialogue);

    public static bool RadioEntered(bool settled, bool radioCloseUpReady, bool dialogue) =>
        settled && (radioCloseUpReady || dialogue);

    public static bool WindowBoarded(bool alreadyInteracted, bool boardsWereShown, bool boardsShown,
        bool canMove, bool transitioning, bool endingStarted) =>
        alreadyInteracted && !boardsWereShown && (endingStarted || boardsShown && canMove && !transitioning);

    public static bool LocationChanged(int? before, int after, bool transitioning) =>
        before.HasValue && before.Value != after && !transitioning;

    public static bool ProgressChanged(int groundBefore, int groundAfter, int stageBefore, int stageAfter,
        int? energyBefore, int? energyAfter, bool busy) => !busy &&
        (groundBefore != groundAfter || stageBefore != stageAfter ||
         energyBefore.HasValue && energyAfter.HasValue && energyAfter.Value < energyBefore.Value);
}

public sealed class DirectReadbackWindow {
    const double DefaultSeconds = 12;
    const double PresentationTransitionSeconds = 20;
    const double LocationTransitionSeconds = 28;
    readonly double submittedAt;
    bool presentationTransitionObserved;
    bool locationTransitionObserved;

    public DirectReadbackWindow(double submittedAt) => this.submittedAt = submittedAt;

    public bool Expired(double now, bool locationTransitionInProgress, bool presentationTransitionInProgress = false) {
        // Slow Unity frames can consume the normal deadline while the original hatch or scene is still transitioning.
        locationTransitionObserved |= locationTransitionInProgress;
        presentationTransitionObserved |= presentationTransitionInProgress;
        double limit = locationTransitionObserved ? LocationTransitionSeconds
            : presentationTransitionObserved ? PresentationTransitionSeconds : DefaultSeconds;
        return now - submittedAt >= limit;
    }
}
