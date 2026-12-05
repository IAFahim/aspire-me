using System;
using System.Collections.Immutable;
using System.Linq;
using Platform.Core;

namespace Telesales.Core;

public static class Rules
{
    const string PhoneChars = "0123456789+-() ";

    public static Error? Name(string? name) =>
        Text.Trimmed(name) is { Length: <= Sales.MaxName }
            ? null
            : Errors.Invalid("name", "required", "A name is 1 to 100 characters.");

    public static Error? Company(string? company) =>
        Text.Fits(Text.Trimmed(company), Sales.MaxName) ? null : Errors.Invalid("company", "too_long", "A company is at most 100 characters.");

    public static Error? Phone(string? phone) =>
        IsPhone(Text.Trimmed(phone))
            ? null
            : Errors.Invalid("phone", "phone", "A phone number is 3 to 32 characters: digits, spaces, '+', '-', '(' or ')', with at least 3 digits.");

    public static Error? Agent(string agent) =>
        Text.IsName(agent, Sales.MaxAccount)
            ? null
            : Errors.Invalid("agent", "name", "An agent is an account name: 1 to 64 letters, digits, '-', '_' or '.'.");

    public static Error? Outcome(string? outcome) =>
        Kinds.ParseOutcome(outcome) is null
            ? Errors.Invalid("outcome", "outcome", "The outcome is one of " + string.Join(", ", Kinds.Outcomes) + ".")
            : null;

    public static Error? Status(string? status) =>
        status is not null && Kinds.ParseStatus(status) is null
            ? Errors.Invalid("status", "status", "The status is one of " + string.Join(", ", Kinds.Statuses) + ".")
            : null;

    public static Error? Seconds(int seconds) =>
        seconds is >= 0 and <= Sales.MaxSeconds ? null : Errors.Invalid("seconds", "range", "A call lasts 0 to 86400 seconds.");

    public static Error? Notes(string? notes) =>
        Text.Fits(Text.Trimmed(notes), Sales.MaxNotes) ? null : Errors.Invalid("notes", "too_long", "Notes are at most 2000 characters.");

    public static Error? Limit(int limit) =>
        limit is >= 1 and <= Sales.MaxLimit ? null : Errors.Invalid("limit", "range", "The limit is 1 to 500.");

    public static Error? Callback(Outcome? outcome, DateTimeOffset? at, DateTimeOffset now) => (outcome == Core.Outcome.Callback, at) switch
    {
        (true, null) => Errors.Invalid("callbackAt", "required", "A callback needs a time to call back."),
        (true, { } time) when time <= now => Errors.Invalid("callbackAt", "past", "The callback time must be in the future."),
        (false, not null) => Errors.Invalid("callbackAt", "only_for_callback", "Only the callback outcome takes a callback time."),
        _ => null,
    };

    public static Error? Manage(Caller caller) => Can.Manage(caller) ? null : Errors.Forbidden(Sales.Lead);

    public static Error? Watch(Caller caller, string agent) => Can.ActAs(caller, agent) ? null : ActingRefused();

    public static Error? Work(Caller caller, string agent) =>
        Can.WorkAs(caller, agent) ? null : Can.Acting(caller, agent) ? ActingRefused() : Errors.Forbidden(Sales.Agent);

    public static ImmutableArray<Error> Campaign(Caller caller, CampaignRequest request) => Errors.Check(Manage(caller), Name(request.Name));

    public static ImmutableArray<Error> Lead(Caller caller, string? name, string? company, string? phone) =>
        Errors.Check(Manage(caller), Name(name), Company(company), Phone(phone));

    public static ImmutableArray<Error> Leads(LeadQuery query) => Errors.Check(Status(query.Status), Limit(query.Limit));

    public static ImmutableArray<Error> Calls(CallQuery query) =>
        Errors.Check(query.Agent is null ? null : Agent(query.Agent), Limit(query.Limit));

    public static ImmutableArray<Error> Next(Caller caller, string agent) => Errors.Check(Agent(agent), Work(caller, agent));

    public static ImmutableArray<Error> Card(Caller caller, string agent) => Errors.Check(Agent(agent), Watch(caller, agent));

    public static ImmutableArray<Error> Audit(Caller caller, Page page) => Errors.Check(Manage(caller), Limit(page.Limit));

    public static ImmutableArray<Error> Log(Caller caller, string agent, CallRequest request, DateTimeOffset now) => Errors.Check(
        Agent(agent),
        Work(caller, agent),
        Outcome(request.Outcome),
        Seconds(request.Seconds),
        Notes(request.Notes),
        Callback(Kinds.ParseOutcome(request.Outcome), request.CallbackAt, now));

    static Error ActingRefused() =>
        new(Fault.Forbidden, "agent", "acting_as", "Acting as another agent needs the role " + Sales.Lead + ".");

    static bool IsPhone(string? phone) =>
        phone is { Length: >= 3 and <= 32 } && phone.All(c => PhoneChars.Contains(c)) && phone.Count(char.IsAsciiDigit) >= 3;
}
