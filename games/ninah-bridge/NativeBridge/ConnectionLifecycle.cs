using System;

namespace Ninah.Native;

public sealed record ConnectionSnapshot(string state, long generation, int? controller_pid,
    string? controller_start_ticks, string? reason);

public sealed class ConnectionLifecycle {
    readonly double leaseSeconds;
    string? owner;
    string? lastOwner;
    int pid;
    long startTicks;
    double deadline;
    public long Generation { get; private set; }
    public string State { get; private set; } = "suspended";
    public string? Reason { get; private set; } = "AWAITING_CONTROLLER";
    public ConnectionLifecycle(double leaseSeconds = 25) { this.leaseSeconds = leaseSeconds; }
    public ConnectionSnapshot Snapshot() => new(State, Generation, owner == null ? null : pid,
        owner == null ? null : startTicks.ToString(), Reason);

    public void Attach(string controller, int processId, long processStart, long expectedGeneration,
        double now, Func<int, long, bool> alive) {
        if (State == "stopped") throw new InvalidOperationException("RUN_PERMANENTLY_STOPPED");
        if (expectedGeneration != Generation) throw new InvalidOperationException("STALE_CONNECTION_GENERATION");
        if (owner != null && alive(pid, startTicks)) throw new InvalidOperationException("CONTROLLER_STILL_ACTIVE");
        if (string.IsNullOrWhiteSpace(controller) || processId <= 0 || processStart <= 0)
            throw new InvalidOperationException("INVALID_CONTROLLER_IDENTITY");
        owner = controller; lastOwner = controller; pid = processId; startTicks = processStart; Generation++;
        State = "running"; Reason = null; deadline = now + leaseSeconds;
    }
    public void Require(string? controller, long? generation) {
        RequireBinding(controller, generation);
        if (State != "running") throw new InvalidOperationException(State == "stopped" ? "RUN_STOPPED" : "RUN_SUSPENDED");
    }
    public void RequireBinding(string? controller, long? generation) {
        if (owner == null || controller != owner || generation != Generation)
            throw new InvalidOperationException("CONTROLLER_BINDING_MISMATCH");
    }
    public void RequireStop(string? controller, long? generation) {
        if (controller == null || controller != (owner ?? lastOwner) || generation != Generation)
            throw new InvalidOperationException("CONTROLLER_BINDING_MISMATCH");
    }
    public void Heartbeat(string? controller, long? generation, double now) {
        Require(controller, generation); deadline = now + leaseSeconds;
    }
    public bool Expire(double now, Func<int, long, bool> alive) {
        if (State != "running" || owner == null || now < deadline && alive(pid, startTicks)) return false;
        Suspend("CONTROLLER_DISCONNECTED", false); return true;
    }
    public void Suspend(string reason, bool releaseOwner) {
        if (State == "stopped") return;
        State = "suspended"; Reason = reason;
        if (releaseOwner) owner = null;
    }
    public void Stop() { State = "stopped"; Reason = "PERMANENT_STOP"; }
}
