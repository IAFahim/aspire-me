using System.Collections.Concurrent;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using Platform.Core;

namespace Platform.Host;

public sealed record Hint(string Module, string Topic, string Subject);

internal sealed class Subscriber(string session) : IDisposable
{
    public const int Limit = 256;
    public static readonly Hint Everything = new("*", "*", "*");

    readonly Lock gate = new();
    readonly HashSet<Hint> dirty = [];
    readonly SemaphoreSlim signal = new(0);
    readonly CancellationTokenSource closed = new();

    public string Session => session;

    public CancellationToken Closed => closed.Token;

    public void Mark(Hint hint)
    {
        lock (gate)
        {
            Add(dirty.Count < Limit ? hint : Everything);
        }
    }

    public Hint[] Drain()
    {
        lock (gate)
        {
            Hint[] hints = [.. dirty];
            dirty.Clear();
            return hints;
        }
    }

    public Task<bool> Wait(TimeSpan timeout, CancellationToken ct) => signal.WaitAsync(timeout, ct);

    public void Close() => closed.Cancel();

    public void Dispose()
    {
        closed.Dispose();
        signal.Dispose();
    }

    void Add(Hint hint)
    {
        if (dirty.Add(hint) && signal.CurrentCount == 0)
        {
            signal.Release();
        }
    }
}

internal sealed class EventHub(TimeProvider time) : IChanges
{
    public static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(15);

    readonly ConcurrentDictionary<Subscriber, byte> subscribers = new();

    public long Epoch { get; } = time.GetUtcNow().ToUnixTimeMilliseconds();

    public void Changed(string module, string topic, string subject)
    {
        var hint = new Hint(module, topic, subject);
        foreach (var subscriber in subscribers.Keys)
        {
            subscriber.Mark(hint);
        }
    }

    public Subscriber Subscribe(string session)
    {
        var subscriber = new Subscriber(session);
        subscribers[subscriber] = 0;
        return subscriber;
    }

    public void Leave(Subscriber subscriber) => subscribers.TryRemove(subscriber, out _);

    public void EndSession(string session)
    {
        foreach (var subscriber in subscribers.Keys.Where(s => s.Session == session))
        {
            subscriber.Close();
        }
    }

    public void Refresh()
    {
        foreach (var subscriber in subscribers.Keys)
        {
            subscriber.Mark(Subscriber.Everything);
        }
    }
}

internal static class EventStream
{
    public static async IAsyncEnumerable<SseItem<Hint>> Run(
        EventHub hub, Visibility visibility, ClaimsPrincipal user, [EnumeratorCancellation] CancellationToken ct)
    {
        var subscriber = hub.Subscribe(user.FindFirstValue(PlatformAuth.SessionId) ?? "");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, subscriber.Closed);
        try
        {
            yield return new SseItem<Hint>(new Hint("platform", "hello", hub.Epoch.ToString()), "hello");
            while (!stop.IsCancellationRequested)
            {
                foreach (var item in await Next(subscriber, visibility, user, stop.Token))
                {
                    yield return item;
                }
            }
        }
        finally
        {
            hub.Leave(subscriber);
            subscriber.Dispose();
        }
    }

    static async Task<SseItem<Hint>[]> Next(Subscriber subscriber, Visibility visibility, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Wake(subscriber, ct))
        {
            return [new SseItem<Hint>(new Hint("platform", "ping", ""), "ping")];
        }

        var modules = await visibility.Modules(user, ct);
        return [.. subscriber.Drain().Where(h => h.Module == "*" || modules.Contains(h.Module)).Select(h => new SseItem<Hint>(h, "change"))];
    }

    static async Task<bool> Wake(Subscriber subscriber, CancellationToken ct)
    {
        try
        {
            return await subscriber.Wait(EventHub.Heartbeat, ct);
        }
        catch (OperationCanceledException)
        {
            return true;
        }
    }
}
