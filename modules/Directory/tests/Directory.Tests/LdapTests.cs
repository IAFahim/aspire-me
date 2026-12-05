using System.Formats.Asn1;
using System.Net.Sockets;
using System.Text;
using Directory.Core;
using Directory.Module.Ldap;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Platform.Core;

namespace Directory.Tests;

public static class F
{
    static Asn1Tag C(int n, bool constructed) => new(TagClass.ContextSpecific, n, constructed);

    static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

    public static Action<AsnWriter> And(params Action<AsnWriter>[] parts) => w => Set(w, 0, parts);

    public static Action<AsnWriter> Or(params Action<AsnWriter>[] parts) => w => Set(w, 1, parts);

    public static Action<AsnWriter> Not(Action<AsnWriter> inner) => w =>
    {
        using (w.PushSequence(C(2, true)))
        {
            inner(w);
        }
    };

    public static Action<AsnWriter> Eq(string attribute, string value) => w =>
    {
        using (w.PushSequence(C(3, true)))
        {
            w.WriteOctetString(B(attribute));
            w.WriteOctetString(B(value));
        }
    };

    public static Action<AsnWriter> Sub(string attribute, string? initial, string[] middle, string? final) => w =>
    {
        using (w.PushSequence(C(4, true)))
        {
            w.WriteOctetString(B(attribute));
            using (w.PushSequence())
            {
                Piece(w, 0, initial);
                foreach (var m in middle)
                {
                    Piece(w, 1, m);
                }

                Piece(w, 2, final);
            }
        }
    };

    public static Action<AsnWriter> Present(string attribute) => w => w.WriteOctetString(B(attribute), C(7, false));

    static void Piece(AsnWriter w, int kind, string? text)
    {
        if (text is not null)
        {
            w.WriteOctetString(B(text), C(kind, false));
        }
    }

    static void Set(AsnWriter w, int tag, Action<AsnWriter>[] parts)
    {
        using (w.PushSetOf(C(tag, true)))
        {
            foreach (var part in parts)
            {
                part(w);
            }
        }
    }
}

public sealed record Found(int Code, List<Entry> Entries);

public sealed class LdapClient : IAsyncDisposable
{
    readonly TcpClient tcp = new();
    NetworkStream stream = null!;
    int next = 1;

    static Asn1Tag App(int n, bool constructed = true) => new(TagClass.Application, n, constructed);

    public static async Task<LdapClient> Connect(int port)
    {
        var client = new LdapClient();
        await client.tcp.ConnectAsync("127.0.0.1", port, Env.Ct);
        client.stream = client.tcp.GetStream();
        return client;
    }

    public ValueTask DisposeAsync()
    {
        tcp.Dispose();
        return ValueTask.CompletedTask;
    }

    byte[] Message(Action<AsnWriter> op)
    {
        var w = new AsnWriter(AsnEncodingRules.BER);
        using (w.PushSequence())
        {
            w.WriteInteger(next++);
            op(w);
        }

        return w.Encode();
    }

    public async Task Send(byte[] raw) => await stream.WriteAsync(raw, Env.Ct);

    public async Task<(int Op, AsnReader Body)?> Receive()
    {
        var bytes = await LdapWire.ReadMessage(stream, Env.Ct);
        if (bytes is null)
        {
            return null;
        }

        var outer = new AsnReader(bytes, AsnEncodingRules.BER).ReadSequence();
        outer.ReadInteger();
        var tag = outer.PeekTag();
        return (tag.TagValue, outer.ReadSequence(tag));
    }

    static int Code(AsnReader result) => (int)new System.Numerics.BigInteger(result.ReadEnumeratedBytes().Span, isUnsigned: false, isBigEndian: true);

    public async Task<int?> Bind(string name, string password)
    {
        await Send(Message(w =>
        {
            using (w.PushSequence(App(0)))
            {
                w.WriteInteger(3);
                w.WriteOctetString(Encoding.UTF8.GetBytes(name));
                w.WriteOctetString(Encoding.UTF8.GetBytes(password), new Asn1Tag(TagClass.ContextSpecific, 0));
            }
        }));
        return await Receive() is { } answer ? Code(answer.Body) : null;
    }

    public static byte[] SearchMessage(int id, string baseDn, Scope scope, Action<AsnWriter> filter, string[]? attributes = null, int sizeLimit = 0, bool typesOnly = false)
    {
        var w = new AsnWriter(AsnEncodingRules.BER);
        using (w.PushSequence())
        {
            w.WriteInteger(id);
            using (w.PushSequence(App(3)))
            {
                w.WriteOctetString(Encoding.UTF8.GetBytes(baseDn));
                w.WriteEnumeratedValue(scope);
                w.WriteEnumeratedValue(Scope.Base);
                w.WriteInteger(sizeLimit);
                w.WriteInteger(0);
                w.WriteBoolean(typesOnly);
                filter(w);
                using (w.PushSequence())
                {
                    foreach (var a in attributes ?? [])
                    {
                        w.WriteOctetString(Encoding.UTF8.GetBytes(a));
                    }
                }
            }
        }

        return w.Encode();
    }

    public async Task<Found?> Search(string baseDn, Scope scope, Action<AsnWriter> filter, string[]? attributes = null, int sizeLimit = 0, bool typesOnly = false)
    {
        await Send(SearchMessage(next++, baseDn, scope, filter, attributes, sizeLimit, typesOnly));
        var entries = new List<Entry>();
        while (await Receive() is { } answer)
        {
            if (answer.Op == 5)
            {
                return new Found(Code(answer.Body), entries);
            }

            entries.Add(ReadEntry(answer.Body));
        }

        return null;
    }

    static Entry ReadEntry(AsnReader body)
    {
        var dn = Encoding.UTF8.GetString(body.ReadOctetString());
        var attributes = body.ReadSequence();
        var list = new List<Attr>();
        while (attributes.HasData)
        {
            var attribute = attributes.ReadSequence();
            var name = Encoding.UTF8.GetString(attribute.ReadOctetString());
            var values = attribute.ReadSetOf();
            var read = new List<string>();
            while (values.HasData)
            {
                read.Add(Encoding.UTF8.GetString(values.ReadOctetString()));
            }

            list.Add(new Attr(name, [.. read]));
        }

        return new Entry(dn, [.. list]);
    }
}

[Collection(OneHost.Name)]
public sealed class LdapTests(DirectoryHost host)
{
    const string Password = "Correct-horse-1";

    static Caller Me => Caller.Operator;

    static IEnumerable<string> Values(Entry e, string name) => Filter.Values(e, name);

    async Task<(string Ou, string Account, string Group, string OuDn)> Company()
    {
        Assert.SkipWhen(Env.Missing, Env.Why);
        _ = host.Services;
        var remote = host.Remote();
        var ou = Env.Prefix("o");
        var account = Env.Prefix("u");
        var other = Env.Prefix("v");
        var group = Env.Prefix("g");
        Assert.True((await remote.CreateOu(Me, new NewOu(ou), Env.Ct)).Ok);
        Assert.True((await remote.CreateUser(Me, new NewUser(account, "Ann Ldap", Password, account + "@example.com", ou), Env.Ct)).Ok);
        Assert.True((await remote.CreateUser(Me, new NewUser(other, "Vic Ldap", Password, null, ou), Env.Ct)).Ok);
        Assert.True((await remote.CreateGroup(Me, new NewGroup(group, ou), Env.Ct)).Ok);
        Assert.True((await remote.AddMember(Me, group, new NewMember(Names.UserKind, account), Env.Ct)).Ok);
        return (ou, account, group, Dn.OfOu(ou));
    }

    static async Task<LdapClient> Bound(string account)
    {
        var client = await LdapClient.Connect(DirectoryHost.LdapPort);
        Assert.Equal(LdapCodes.Success, await client.Bind(account, Password));
        return client;
    }

    [Fact]
    public void Ldap_is_off_unless_switched_on_and_listens_only_on_loopback()
    {
        Assert.False(LdapServer.Enabled(new ConfigurationBuilder().Build()));
        Assert.False(LdapServer.Enabled(new ConfigurationBuilder().AddInMemoryCollection([new(LdapServer.EnabledKey, "nope")]).Build()));
        Assert.SkipWhen(Env.Missing, Env.Why);
        Assert.Contains(host.Services.GetServices<IHostedService>(), s => s is LdapServer);
        var outside = System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName())
            .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a));
        Assert.SkipWhen(outside is null, "this machine has no address besides loopback");
        using var tcp = new TcpClient();
        Assert.ThrowsAny<SocketException>(() => tcp.Connect(outside, DirectoryHost.LdapPort));
    }

    [Fact]
    public async Task Anonymous_empty_and_wrong_binds_are_refused_and_nothing_is_read_before_a_bind()
    {
        var (ou, account, _, ouDn) = await Company();
        await using var client = await LdapClient.Connect(DirectoryHost.LdapPort);
        Assert.Equal(LdapCodes.OperationsError, (await client.Search(ouDn, Scope.Sub, F.Present("objectClass")))!.Code);
        Assert.Equal(LdapCodes.InvalidCredentials, await client.Bind("", ""));
        Assert.Equal(LdapCodes.InvalidCredentials, await client.Bind(account, ""));
        Assert.Equal(LdapCodes.InvalidCredentials, await client.Bind(account, "wrong-password"));
        Assert.Equal(LdapCodes.InvalidCredentials, await client.Bind(Env.Prefix("n"), Password));
        Assert.Equal(LdapCodes.OperationsError, (await client.Search(ouDn, Scope.Sub, F.Present("objectClass")))!.Code);
        Assert.Equal(LdapCodes.Success, await client.Bind(Dn.Of(account, ou), Password));
        Assert.Equal(3, (await client.Search(ouDn, Scope.One, F.Present("objectClass")))!.Entries.Count);
    }

    [Fact]
    public async Task Scopes_and_filters_find_what_they_should()
    {
        var (ou, account, group, ouDn) = await Company();
        await using var client = await Bound(account + "@" + Names.DomainName);
        Assert.Equal([ouDn], (await client.Search(ouDn, Scope.Base, F.Present("objectClass")))!.Entries.Select(e => e.Dn));
        Assert.Equal(3, (await client.Search(ouDn, Scope.One, F.Present("objectClass")))!.Entries.Count);
        Assert.Equal(4, (await client.Search(ouDn, Scope.Sub, F.Present("objectClass")))!.Entries.Count);

        var mine = await client.Search(ouDn, Scope.Sub, F.And(F.Eq("objectClass", "USER"), F.Eq("sAMAccountName", account)));
        var entry = Assert.Single(mine!.Entries);
        Assert.Equal(Dn.Of(account, ou), entry.Dn);
        Assert.Equal([Dn.Of(group, ou)], Values(entry, "memberOf"));

        Assert.Equal(2, (await client.Search(ouDn, Scope.Sub, F.Sub("displayName", null, ["ldap"], null)))!.Entries.Count);
        Assert.Single((await client.Search(ouDn, Scope.Sub, F.Sub("displayName", "ann", [], "dap")))!.Entries);
        Assert.Empty((await client.Search(ouDn, Scope.Sub, F.Sub("displayName", "ann", ["vic"], null)))!.Entries);
        Assert.Single((await client.Search(ouDn, Scope.Sub, F.Present("mail")))!.Entries);
        Assert.Equal(2, (await client.Search(ouDn, Scope.Sub, F.Or(F.Eq("cn", account), F.Eq("cn", group))))!.Entries.Count);
        Assert.Equal(3, (await client.Search(ouDn, Scope.Sub, F.Not(F.Eq("objectClass", "group"))))!.Entries.Count);
        Assert.Equal(LdapCodes.NoSuchObject, (await client.Search("OU=missing," + ouDn, Scope.Sub, F.Present("objectClass")))!.Code);
    }

    [Fact]
    public async Task Attribute_lists_typesonly_and_the_size_limit_are_honoured()
    {
        var (_, account, _, ouDn) = await Company();
        await using var client = await Bound(account);
        var cnOnly = Assert.Single((await client.Search(ouDn, Scope.Sub, F.Eq("sAMAccountName", account), ["cn", "MAIL"]))!.Entries);
        Assert.Equal(["cn", "mail"], cnOnly.Attributes.Select(a => a.Name));
        var none = Assert.Single((await client.Search(ouDn, Scope.Sub, F.Eq("sAMAccountName", account), ["1.1"]))!.Entries);
        Assert.Empty(none.Attributes);
        var types = Assert.Single((await client.Search(ouDn, Scope.Sub, F.Eq("sAMAccountName", account), typesOnly: true))!.Entries);
        Assert.All(types.Attributes, a => Assert.Empty(a.Values));
        var limited = await client.Search(ouDn, Scope.Sub, F.Present("objectClass"), sizeLimit: 2);
        Assert.Equal((LdapCodes.SizeLimitExceeded, 2), (limited!.Code, limited.Entries.Count));
    }

    [Fact]
    public async Task Filters_nest_eight_deep_and_no_deeper()
    {
        var (_, account, _, ouDn) = await Company();
        await using var client = await Bound(account);
        Action<AsnWriter> Nest(int depth) => depth == 1 ? F.Present("objectClass") : F.Not(F.Not(Nest(depth - 2)));
        Assert.Equal(LdapCodes.Success, (await client.Search(ouDn, Scope.Sub, F.Not(F.Not(F.Not(F.Not(F.Not(F.Not(F.Not(F.Present("cn"))))))))))!.Code);
        Assert.Equal(LdapCodes.AdminLimitExceeded, (await client.Search(ouDn, Scope.Sub, F.Not(F.Not(F.Not(F.Not(F.Not(F.Not(F.Not(F.Not(F.Present("cn")))))))))))!.Code);
        Assert.Equal(LdapCodes.Success, (await client.Search(ouDn, Scope.Base, Nest(7)))!.Code);
    }

    [Fact]
    public async Task Writes_are_refused_and_oversized_messages_end_the_connection()
    {
        var (_, account, _, ouDn) = await Company();
        await using var client = await Bound(account);
        var delete = new AsnWriter(AsnEncodingRules.BER);
        using (delete.PushSequence())
        {
            delete.WriteInteger(99);
            delete.WriteOctetString(Encoding.UTF8.GetBytes(ouDn), new Asn1Tag(TagClass.Application, 10));
        }

        await client.Send(delete.Encode());
        var answer = await client.Receive();
        Assert.Equal(11, answer!.Value.Op);
        Assert.Equal(LdapCodes.UnwillingToPerform, (int)answer.Value.Body.ReadEnumeratedBytes().Span[0]);

        var huge = LdapClient.SearchMessage(100, ouDn, Scope.Sub, F.Eq("description", new string('x', LdapQuery.MaxMessageBytes)));
        await client.Send(huge);
        Assert.Null(await client.Receive());
    }

    [Fact]
    public async Task At_most_sixteen_connections_are_served_at_once()
    {
        var (_, account, _, _) = await Company();
        var open = new List<LdapClient>();
        try
        {
            for (var i = 0; i < LdapQuery.MaxConnections; i++)
            {
                open.Add(await Bound(account));
            }

            await using var extra = await LdapClient.Connect(DirectoryHost.LdapPort);
            Assert.Null(await extra.Bind(account, Password));
            await open[0].DisposeAsync();
            open.RemoveAt(0);
            await Task.Delay(200, Env.Ct);
            await using var after = await Bound(account);
        }
        finally
        {
            foreach (var client in open)
            {
                await client.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task A_subtree_search_from_the_domain_returns_what_export_prints()
    {
        var (_, account, _, ouDn) = await Company();
        await using var client = await Bound(account);
        var root = await client.Search("", Scope.Base, F.Present("objectClass"));
        Assert.Equal([Names.Domain], Values(Assert.Single(root!.Entries), "namingContexts"));
        var found = await client.Search(ouDn, Scope.Sub, F.Present("objectClass"));
        var export = await host.Remote().Export(Me, Env.Ct);
        var exported = export.Value!.Ldif.Split('\n').Where(l => l.StartsWith("dn: ", StringComparison.Ordinal) && l.EndsWith(ouDn, StringComparison.Ordinal)).Select(l => l[4..]).Order();
        Assert.Equal(exported, found!.Entries.Select(e => e.Dn).Where(d => d.EndsWith(ouDn, StringComparison.Ordinal)).Order());
    }
}
