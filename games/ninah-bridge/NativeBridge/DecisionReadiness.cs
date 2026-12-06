namespace Ninah.Native;

public static class DecisionReadiness {
    public static bool AwaitingDialogue(bool activeView, bool visibleText, bool visibleOptions, bool visibleInspection) =>
        activeView && !visibleText && !visibleOptions && !visibleInspection;

    public static string ActionablePhase(bool hasView, bool animating, bool canLeave) =>
        hasView && !animating && canLeave ? "inspection" : "transition";
}
