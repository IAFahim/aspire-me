using System;
using System.Collections.Immutable;
using System.Linq;

namespace Telesales.Core;

public static class Queue
{
    public static readonly ImmutableArray<LeadStatus> AfterOutcome =
        [LeadStatus.Contacted, LeadStatus.Contacted, LeadStatus.Callback, LeadStatus.Won, LeadStatus.Lost];

    public static LeadStatus StatusAfter(Outcome outcome) => AfterOutcome[(int)outcome];

    public static DateTimeOffset LeaseUntil(DateTimeOffset now) => now + Sales.LeaseLength;

    public static bool IsOpen(LeadStatus status) => status is LeadStatus.New or LeadStatus.Contacted or LeadStatus.Callback;

    public static bool Holds(Lead lead, string agent, DateTimeOffset now) => lead.HeldBy == agent && lead.LeaseUntil > now;

    public static Lead Visible(Lead lead, DateTimeOffset now) => lead.LeaseUntil > now ? lead : lead with { HeldBy = null, LeaseUntil = null };

    public static ImmutableArray<Lead> Visible(ImmutableArray<Lead> leads, DateTimeOffset now) => [.. leads.Select(l => Visible(l, now))];

    public static DateTimeOffset? CallbackAt(Outcome outcome, DateTimeOffset? at) => outcome == Outcome.Callback ? at?.ToUniversalTime() : null;

    public static Call Call(Guid id, Guid lead, string agent, Outcome outcome, CallRequest request, DateTimeOffset now) =>
        new(id, lead, agent, outcome, request.Seconds, Clean(request.Notes), CallbackAt(outcome, request.CallbackAt), now);

    public static string? Clean(string? value) => Platform.Core.Text.Trimmed(value);

    public static Guid? Next<T>(ImmutableArray<T> items, int limit, Func<T, Guid> id) => items.Length == limit && limit > 0 ? id(items[^1]) : null;
}
