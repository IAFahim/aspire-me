using System;
using System.Collections.Immutable;

namespace Platform.Core;

public sealed record Caller(string Account, ImmutableArray<string> Roles, bool IsOperator)
{
    public static readonly Caller Operator = new("operator", ImmutableArray<string>.Empty, true);

    public bool Holds(string role) => IsOperator || Roles.Contains(role);
}

public interface IClock
{
    DateTimeOffset Now { get; }
}

public interface IIds
{
    Guid Next();
}

public interface IChanges
{
    void Changed(string module, string topic, string subject);
}

public sealed record ModuleRole(string Name, string Description);

public interface ICallerSource
{
    Caller Current { get; }
}
