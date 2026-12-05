using System;
using System.Collections.Immutable;
using Platform.Core;

namespace Telesales.Core;

public static class Sales
{
    public const string Module = "telesales";
    public const string Agent = "telesales.agent";
    public const string Lead = "telesales.lead";
    public const int MaxName = 100;
    public const int MaxAccount = 64;
    public const int MaxNotes = 2000;
    public const int MaxSeconds = 86_400;
    public const int MaxLimit = 500;
    public const int DefaultLimit = 100;
    public const int HistoryLength = 5;
    public const string Telephony = "No telephony: dial is a timer and an outcome form. Call the number yourself, then log the outcome.";

    public static readonly TimeSpan LeaseLength = TimeSpan.FromMinutes(10);

    public static readonly ImmutableArray<ModuleRole> Roles =
    [
        new(Agent, "Take the next lead and log calls."),
        new(Lead, "Act as another agent and manage campaigns and leads."),
    ];
}
