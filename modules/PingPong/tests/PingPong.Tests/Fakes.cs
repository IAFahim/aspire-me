using PingPong.Cli;
using PingPong.Core;
using Platform.Core;

namespace PingPong.Tests;

public sealed class StepClock : IClock
{
    long ticks = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).UtcTicks;

    public DateTimeOffset Now => new(Interlocked.Add(ref ticks, TimeSpan.TicksPerMillisecond), TimeSpan.Zero);
}

public sealed class ChangeLog : IChanges
{
    public List<(string Module, string Topic, string Subject)> Seen { get; } = [];

    public void Changed(string module, string topic, string subject)
    {
        lock (Seen)
        {
            Seen.Add((module, topic, subject));
        }
    }
}

public static class Local
{
    public static readonly Caller Admin = Caller.Operator;
    public static readonly Caller Player = new("ann", [], false);

    public static PingPongOps Ops(ChangeLog? changes = null) => new(new MemoryStore(), new StepClock(), changes ?? new ChangeLog());

    public static CancellationToken Ct => TestContext.Current.CancellationToken;
}
