using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Ninah.Native;

public sealed class RequestEnvelope {
    public NativeRequest Request { get; }
    public TaskCompletionSource<WireReply> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public volatile bool Abandoned;
    public RequestEnvelope(NativeRequest request) { Request = request; }
}

public sealed class PipeEndpoint : IAsyncDisposable {
    const int MaxConcurrentConnections = 8;
    readonly string name;
    readonly string runId;
    readonly Action<string> log;
    readonly CancellationTokenSource lifetime = new();
    readonly SemaphoreSlim slots = new(MaxConcurrentConnections);
    readonly ConcurrentDictionary<int, Task> clients = new();
    Task? listener;
    int nextClient;
    public ConcurrentQueue<RequestEnvelope> Commands { get; } = new();
    public ConcurrentQueue<RequestEnvelope> Controls { get; } = new();
    public Task Completion => listener ?? throw new InvalidOperationException("NOT_STARTED");
    public PipeEndpoint(string name, string runId, Action<string> log) {
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^ninah-v2-[a-zA-Z0-9-]+$")) throw new ArgumentException("INVALID_PIPE_NAME");
        this.name = name; this.runId = runId; this.log = log;
    }
    public void Start() {
        if (listener != null) throw new InvalidOperationException("ALREADY_STARTED");
        listener = Listen();
    }
    async Task Listen() {
        try {
            while (!lifetime.IsCancellationRequested) {
                await slots.WaitAsync(lifetime.Token);
                NamedPipeServerStream? pipe = null;
                bool transferred = false;
                try {
                    pipe = new NamedPipeServerStream(name, PipeDirection.InOut, MaxConcurrentConnections, PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    try { await pipe.WaitForConnectionAsync(lifetime.Token); }
                    catch (IOException error) when (OperatingSystem.IsWindows() && error.HResult == unchecked((int)0x800700E8)) {
                        // ERROR_NO_DATA means this peer closed during the accept.
                        log("PIPE_ACCEPT_PEER_CLOSED:" + error.Message);
                        continue;
                    }
                    int id = Interlocked.Increment(ref nextClient);
                    var task = HandleOwned(pipe);
                    clients[id] = task;
                    _ = task.ContinueWith(_completed => {
                        clients.TryRemove(id, out _);
                    }, TaskScheduler.Default);
                    transferred = true;
                    pipe = null;
                } finally {
                    if (!transferred) { pipe?.Dispose(); slots.Release(); }
                }
            }
        } catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception error) { log("PIPE_LISTENER_FAILED:" + error); throw; }
    }
    async Task HandleOwned(NamedPipeServerStream pipe) {
        try { await Handle(pipe); }
        finally { slots.Release(); }
    }
    static async Task<string> ReadLine(Stream stream, CancellationToken token) {
        using var bytes = new MemoryStream();
        var buffer = new byte[4096];
        while (true) {
            int count = await stream.ReadAsync(buffer.AsMemory(), token);
            if (count == 0) throw new EndOfStreamException("REQUEST_DISCONNECTED");
            int newline = Array.IndexOf(buffer, (byte)10, 0, count);
            int take = newline < 0 ? count : newline;
            if (bytes.Length + take > 65536) throw new InvalidDataException("REQUEST_TOO_LARGE");
            bytes.Write(buffer, 0, take);
            if (newline >= 0) {
                if (newline + 1 != count) throw new InvalidDataException("ONE_REQUEST_PER_CONNECTION");
                return new UTF8Encoding(false, true).GetString(bytes.ToArray());
            }
        }
    }
    async Task Handle(NamedPipeServerStream pipe) {
        using (pipe)
        using (var connection = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token)) {
            RequestEnvelope? envelope = null;
            try {
                var request = NativeRequest.Parse(await ReadLine(pipe, connection.Token), runId);
                envelope = new RequestEnvelope(request);
                (request.op is "stop" or "status" or "overlay" or "overlay_control" or "attach" or "heartbeat" or "suspend" or "receipt" ? Controls : Commands).Enqueue(envelope);
                var disconnect = pipe.ReadAsync(new byte[1].AsMemory(), connection.Token).AsTask();
                var winner = await Task.WhenAny(envelope.Completion.Task, disconnect);
                if (winner != envelope.Completion.Task) {
                    envelope.Abandoned = true;
                    return;
                }
                var reply = await envelope.Completion.Task;
                var data = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(reply) + "\n");
                await pipe.WriteAsync(data.AsMemory(), connection.Token);
                await pipe.FlushAsync(connection.Token);
            } catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (IOException error) { log("PIPE_CONNECTION_CLOSED:" + error.Message); }
            catch (Exception error) { log("PIPE_REQUEST_REJECTED:" + error.Message); }
            finally {
                if (envelope != null && !envelope.Completion.Task.IsCompleted) envelope.Abandoned = true;
                connection.Cancel();
            }
        }
    }
    public async ValueTask DisposeAsync() {
        lifetime.Cancel();
        while (Commands.TryDequeue(out var command)) { command.Abandoned = true; command.Completion.TrySetCanceled(); }
        while (Controls.TryDequeue(out var control)) { control.Abandoned = true; control.Completion.TrySetCanceled(); }
        try { if (listener != null) await listener; }
        finally {
            await Task.WhenAll(clients.Values);
            lifetime.Dispose(); slots.Dispose();
        }
    }
}
