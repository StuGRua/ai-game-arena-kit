namespace Ninah.Native;

public static class DialogueAdvance {
    // A sign can wait on an empty Yarn line while the picture carries the visible content.
    public static bool CanContinue(bool pendingLine, bool visibleText, bool visibleSign, int options) =>
        pendingLine && options == 0 && (visibleText || visibleSign);
}
