using Office.Core;
using Office.Module;
using Office.Postgres;
using Platform.Core;
using Platform.Sql;

namespace Office.Tests;

public sealed class StepClock : IClock
{
    long ticks = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).UtcTicks;

    public DateTimeOffset Now => new(Interlocked.Add(ref ticks, TimeSpan.TicksPerMillisecond), TimeSpan.Zero);
}

public sealed class Ids : IIds
{
    public Guid Next() => Guid.CreateVersion7();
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

public static class Db
{
    public const string ServerVariable = "PLATFORM_TEST_SERVER";
    public static readonly string? Server = Environment.GetEnvironmentVariable(ServerVariable) is { Length: > 0 } s ? s : null;
    public static readonly string? Secret = Environment.GetEnvironmentVariable(Logins.SecretKey) is { Length: > 0 } s ? s : null;
    public static readonly string? App = Server is null || Secret is null ? null : Logins.AppConnectionString(Server, Secret, Staff.Module);
    static readonly Lazy<OfficeStore> Shared = new(() => new OfficeStore(Sources.Open(App!)));

    public static bool Missing => App is null;

    public static string Why => ServerVariable + " and " + Logins.SecretKey + " are not set";

    public static OfficeStore Store() => Shared.Value;
}

public static class Local
{
    public static readonly Caller Operator = Caller.Operator;

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static OfficeOps Ops(IOfficeStore store, IChanges? changes = null) => new(store, new StepClock(), new Ids(), changes ?? new ChangeLog());

    public static OfficeOps Memory(IChanges? changes = null) => Ops(new MemoryStore(), changes);

    public static string Prefix() => "t" + Guid.NewGuid().ToString("N")[..8] + "-";
}
