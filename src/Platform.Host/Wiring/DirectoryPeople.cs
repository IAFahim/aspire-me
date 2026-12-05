using System.Collections.Immutable;
using Directory.Core;
using Office.Core;
using Platform.Core;

namespace Platform.Host.Wiring;

internal sealed class DirectoryPeople(IDirectory directory) : IPeopleSource
{
    static readonly Caller Office = new("office", [], false);

    public async Task<Person?> FindPerson(string account, CancellationToken ct) =>
        await directory.User(Office, account, ct) is { Ok: true, Value: { } found } ? Translate.Person(found.User) : null;

    public async Task<ImmutableArray<Person>> People(string? team, CancellationToken ct) =>
        await directory.Users(Office, null, ct) is { Ok: true, Value: { } list } ? Translate.People(list.Items, team) : [];
}

internal static class Translate
{
    public static Person? Person(User user) =>
        user is { Enabled: true, Mail: { Length: > 0 } mail } ? new Person(user.Id, user.Account, user.DisplayName, Team(user.Ou), mail, user.CreatedAt) : null;

    public static ImmutableArray<Person> People(ImmutableArray<User> users, string? team) =>
        [.. users.Select(Person).OfType<Person>().Where(p => team is null || p.Team == team)];

    public static string Team(string ou) => ou[(ou.LastIndexOf('/') + 1)..];
}

internal static class OfficeWiring
{
    public static WebApplicationBuilder WireOfficeToDirectory(this WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton<IPeopleSource>(s => s.GetService<IDirectory>() is { } directory ? new DirectoryPeople(directory) : NoOtherPeople.Instance);
        return builder;
    }
}
