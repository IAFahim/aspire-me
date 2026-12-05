using Platform.Core;

namespace Telesales.Core;

public static class Can
{
    public static bool Work(Caller caller) => caller.Holds(Sales.Agent);

    public static bool Manage(Caller caller) => caller.Holds(Sales.Lead);

    public static bool ActAs(Caller caller, string agent) => agent == caller.Account || caller.Holds(Sales.Lead);

    public static bool WorkAs(Caller caller, string agent) => agent == caller.Account ? Work(caller) : ActAs(caller, agent);

    public static string Agent(Caller caller, string? agent) => Text.Trimmed(agent) ?? caller.Account;

    public static bool Acting(Caller caller, string agent) => agent != caller.Account;
}
