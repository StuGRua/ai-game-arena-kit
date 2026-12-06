namespace Ninah.Native;

public sealed class VisitorTransitionGate {
    long? pendingRoom;
    bool dialogueStarted;
    public bool Waiting => pendingRoom != null;
    public void Announce(long room, bool looking) { if (looking) { pendingRoom = room; dialogueStarted = false; } }
    public void DialogueStarted(long room) { if (pendingRoom == room) dialogueStarted = true; }
    public void Clear() { pendingRoom = null; dialogueStarted = false; }
    public StateDescription Project(StateDescription state, long? room, bool looking) {
        if (pendingRoom == null) return state;
        if (!looking || room != pendingRoom) { Clear(); return state; }
        if (dialogueStarted && state.Phase is "dialogue" or "choice") { Clear(); return state; }
        // The original entrance has scheduled another visitor; a quiet peephole frame is not a decision boundary.
        return state with { Phase = "transition", Options = new(), Targets = new(), Places = new(),
            CanContinue = false, CanBack = false,
            Flow = new NativeFlow(state.Flow?.passage_id ?? state.Epoch, stage: "visitor_transition") };
    }
}
