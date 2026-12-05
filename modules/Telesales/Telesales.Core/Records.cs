using System;
using System.Collections.Immutable;

namespace Telesales.Core;

public sealed record Campaign(Guid Id, string Name, bool Active, DateTimeOffset CreatedAt);

public sealed record Lead(
    Guid Id,
    Guid Campaign,
    string Name,
    string? Company,
    string Phone,
    LeadStatus Status,
    DateTimeOffset? CallbackAt,
    string? HeldBy,
    DateTimeOffset? LeaseUntil,
    DateTimeOffset? LastCalledAt,
    DateTimeOffset CreatedAt);

public sealed record Call(
    Guid Id,
    Guid Lead,
    string Agent,
    Outcome Outcome,
    int Seconds,
    string? Notes,
    DateTimeOffset? CallbackAt,
    DateTimeOffset At);

public sealed record CallLogged(Call Call, Lead Lead);

public sealed record AuditEntry(Guid Id, string Actor, string AsAgent, string Action, string? Subject, DateTimeOffset At);

public sealed record CampaignList(ImmutableArray<Campaign> Campaigns);

public sealed record LeadList(ImmutableArray<Lead> Leads, Guid? Next);

public sealed record CallList(ImmutableArray<Call> Calls, Guid? Next);

public sealed record AuditList(ImmutableArray<AuditEntry> Entries, Guid? Next);

public sealed record CardCall(DateTimeOffset At, string Agent, Outcome Outcome, int Seconds, string? Notes);

public sealed record LeadCard(
    string Agent,
    bool Holding,
    string Headline,
    string? Campaign,
    string? Company,
    string? Phone,
    LeadStatus? Status,
    DateTimeOffset? LeaseUntil,
    Guid? Lead,
    ImmutableArray<CardCall> History,
    string Telephony);

public sealed record AgentRow(string Agent, long Calls, long Connects, long Wins, long TalkSeconds, double Conversion);

public sealed record Panel(
    DateOnly Day,
    long Calls,
    long Connects,
    long Wins,
    double Conversion,
    long CallbacksDue,
    long TalkSeconds,
    ImmutableArray<AgentRow> Agents,
    ImmutableArray<long> PerHour);

public sealed record CallRow(string Agent, Outcome Outcome, DateTimeOffset At, int Seconds);

public sealed record PanelData(ImmutableArray<CallRow> Calls, long CallbacksDue);

public sealed record Saved<T>(T? Value, bool Taken) where T : class;

public sealed record CampaignRequest(string? Name, bool Active = true);

public sealed record LeadRequest(Guid Campaign, string? Name, string? Company, string? Phone);

public sealed record LeadEdit(string? Name, string? Company, string? Phone);

public sealed record CallRequest(Guid Lead, string? Outcome, int Seconds, string? Notes = null, DateTimeOffset? CallbackAt = null);

public sealed record LeadQuery(Guid? Campaign = null, string? Status = null, Guid? After = null, int Limit = Sales.DefaultLimit);

public sealed record CallQuery(Guid? Lead = null, string? Agent = null, DateOnly? Day = null, Guid? After = null, int Limit = Sales.DefaultLimit);

public sealed record Page(Guid? After = null, int Limit = Sales.DefaultLimit);

public sealed record LeadFilter(Guid? Campaign, LeadStatus? Status, Guid? After, int Limit);

public sealed record CallFilter(Guid? Lead, string? Agent, DateTimeOffset? From, DateTimeOffset? To, Guid? After, int Limit);
