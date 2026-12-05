using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;

namespace Directory.Core;

public static class Entries
{
    public const int NormalAccount = 512;
    public const int DisabledAccount = 514;

    public static ImmutableArray<Entry> Of(Snapshot snapshot) =>
        [Domain(), .. snapshot.Ous.Where(o => o.Path.Length > 0).Select(Ou), .. snapshot.Users.Select(u => User(u, snapshot.Members)),
            .. snapshot.Groups.Select(g => Group(g, snapshot.Members)), .. snapshot.Computers.Select(Computer)];

    public static Entry Domain() => new(Names.Domain, [A("objectClass", "top", "domain"), A("dc", "plat"), A("distinguishedName", Names.Domain)]);

    public static Entry Ou(OrgUnit ou) => new(ou.Dn,
        [A("objectClass", "top", "organizationalUnit"), A("ou", ou.Name), A("description", Some(ou.Description)), A("distinguishedName", ou.Dn)]);

    public static Entry User(User user, ImmutableArray<GroupMember> members) => new(user.Dn,
    [
        A("objectClass", "top", "person", "organizationalPerson", "user"), A("cn", user.Account), A("sAMAccountName", user.Account),
        A("displayName", user.DisplayName), A("mail", Some(user.Mail)), A("userPrincipalName", user.Account + "@" + Names.DomainName),
        A("userAccountControl", (user.Enabled ? NormalAccount : DisabledAccount).ToString(System.Globalization.CultureInfo.InvariantCulture)),
        A("memberOf", [.. MemberOf(user.Id, members)]), A("distinguishedName", user.Dn),
    ]);

    public static Entry Group(Group group, ImmutableArray<GroupMember> members) => new(group.Dn,
    [
        A("objectClass", "top", "group"), A("cn", group.Name), A("sAMAccountName", group.Name), A("description", Some(group.Description)),
        A("member", [.. members.Where(m => m.Group == group.Name).Select(m => m.Member.Dn).Order(StringComparer.Ordinal)]), A("distinguishedName", group.Dn),
    ]);

    public static Entry Computer(Computer computer) => new(computer.Dn,
    [
        A("objectClass", "top", "person", "organizationalPerson", "user", "computer"), A("cn", computer.Name), A("sAMAccountName", computer.Name + "$"),
        A("operatingSystem", computer.Os), A("dNSHostName", computer.Name.ToLowerInvariant() + "." + Names.DomainName), A("distinguishedName", computer.Dn),
    ]);

    public static IEnumerable<string> MemberOf(Guid member, ImmutableArray<GroupMember> members) =>
        members.Where(m => m.Member.Id == member).Select(m => m.GroupDn).Order(StringComparer.Ordinal);

    static Attr A(string name, params string[] values) => new(name, [.. values]);

    static string[] Some(string? value) => string.IsNullOrEmpty(value) ? [] : [value];
}

public static class Ldif
{
    public static string Write(IEnumerable<Entry> entries)
    {
        var text = new StringBuilder().Append("version: 1\n");
        foreach (var entry in entries)
        {
            text.Append('\n').Append(Line("dn", entry.Dn));
            Attributes(text, entry);
        }

        return text.ToString();
    }

    public static string Line(string name, string value) =>
        IsSafe(value) ? name + ": " + value + "\n" : name + ":: " + Convert.ToBase64String(Encoding.UTF8.GetBytes(value)) + "\n";

    public static bool IsSafe(string value) => value.Length == 0 || SafeEnds(value) && value.All(SafeChar);

    static bool SafeChar(char c) => c is > '\0' and < '\u0080' && c is not '\n' and not '\r';

    static bool SafeEnds(string value) => value[0] is not (' ' or ':' or '<') && value[^1] != ' ';

    static void Attributes(StringBuilder text, Entry entry)
    {
        foreach (var value in entry.Attributes.SelectMany(a => a.Values.Select(v => Line(a.Name, v))))
        {
            text.Append(value);
        }
    }
}
