namespace Ninah.Native;

public sealed class DayTransitionGate {
    public bool Waiting { get; private set; }

    public bool Begin(int before, int after) {
        if (before == after) return false;
        Waiting = true;
        return true;
    }

    public StateDescription Project(StateDescription state, bool canLeaveRooms, bool specialPresentation = false) {
        if (!Waiting) return state;
        if (canLeaveRooms) {
            Waiting = false;
            return state;
        }
        if (state.PlayerState != null) state = state with { PlayerState = state.PlayerState with {
            time = PlayerTimeReading.Unsettled(state.PlayerState.time) } };
        if (specialPresentation) return state;
        // Sleep can contain dialogue or an inspection; keep those decisions available.
        if (state.Phase is "dialogue" or "choice" || state.Phase == "inspection" && state.CanContinue) return state;
        return state with {
            Phase = "transition", Options = new(), Targets = new(), Places = new(),
            CanContinue = false, CanBack = false,
            Flow = new NativeFlow(state.Flow?.passage_id ?? state.Epoch, stage: "day_transition", progress: state.Flow?.progress),
        };
    }
}
