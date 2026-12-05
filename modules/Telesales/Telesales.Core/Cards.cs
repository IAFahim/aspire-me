using System.Collections.Immutable;
using System.Linq;

namespace Telesales.Core;

public static class Cards
{
    public static LeadCard Empty(string agent) =>
        new(agent, false, "No lead held. Take the next one.", null, null, null, null, null, null, [], Sales.Telephony);

    public static LeadCard Of(string agent, Lead lead, Campaign? campaign, ImmutableArray<Call> history) =>
        new(agent, true, lead.Name, campaign?.Name, lead.Company, lead.Phone, lead.Status, lead.LeaseUntil, lead.Id,
            [.. history.Select(c => new CardCall(c.At, c.Agent, c.Outcome, c.Seconds, c.Notes))], Sales.Telephony);
}
