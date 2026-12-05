using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Telesales.Core;

[JsonConverter(typeof(JsonStringEnumConverter<LeadStatus>))]
public enum LeadStatus
{
    [JsonStringEnumMemberName("new")]
    New,
    [JsonStringEnumMemberName("contacted")]
    Contacted,
    [JsonStringEnumMemberName("callback")]
    Callback,
    [JsonStringEnumMemberName("won")]
    Won,
    [JsonStringEnumMemberName("lost")]
    Lost,
}

[JsonConverter(typeof(JsonStringEnumConverter<Outcome>))]
public enum Outcome
{
    [JsonStringEnumMemberName("no-answer")]
    NoAnswer,
    [JsonStringEnumMemberName("connected")]
    Connected,
    [JsonStringEnumMemberName("callback")]
    Callback,
    [JsonStringEnumMemberName("won")]
    Won,
    [JsonStringEnumMemberName("lost")]
    Lost,
}

public static class Kinds
{
    public static readonly ImmutableArray<string> Statuses = ["new", "contacted", "callback", "won", "lost"];

    public static readonly ImmutableArray<string> Outcomes = ["no-answer", "connected", "callback", "won", "lost"];

    public static string Name(LeadStatus status) => Statuses[(int)status];

    public static string Name(Outcome outcome) => Outcomes[(int)outcome];

    public static LeadStatus? ParseStatus(string? text) => Statuses.IndexOf(text ?? "") is var i and >= 0 ? (LeadStatus)i : null;

    public static Outcome? ParseOutcome(string? text) => Outcomes.IndexOf(text ?? "") is var i and >= 0 ? (Outcome)i : null;
}
