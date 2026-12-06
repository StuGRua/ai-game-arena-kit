namespace Ninah.Native;

public static class IdentityRevealPolicy {
    // Frozen MakeCorpse branch: IsImposter false selects Bags(9), true selects Corpse(4).
    public static string? Evaluate(bool playerKill, bool sameCharacter, bool makeCorpseObserved,
        bool visible, bool settledResultView, int pose, int renderedFrame, int changedFrame) {
        if (!playerKill || !sameCharacter || !makeCorpseObserved || !visible || !settledResultView || renderedFrame <= changedFrame) return null;
        return pose == 9 ? "human" : pose == 4 ? "visitor" : null;
    }
}
