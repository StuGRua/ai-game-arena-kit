namespace Ninah.Native;

// This is event evidence, not the game's terminal criterion: credits/loading may follow Ended.
internal sealed class EndingCompletion {
    bool liveEnding, presented, skipped;
    public bool EndedEvent { get; private set; }
    public object Snapshot => new {live_ending=liveEnding,presented,original_skip_flag_seen=skipped,ended_event=EndedEvent};
    public void Begin(bool unlock) { liveEnding=unlock; presented=false; skipped=false; EndedEvent=false; }
    public void Observe(bool showing, bool skipping) { presented |= showing; skipped |= skipping; }
    public void End(bool skipping) { skipped |= skipping; EndedEvent=true; }
}
