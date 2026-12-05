using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Formats.Asn1;
using System.Text;
using Directory.Core;

namespace Directory.Module.Ldap;

internal abstract record LdapRequest(int Id);

internal sealed record BindRequest(int Id, int Version, string Name, string? Password) : LdapRequest(Id);

internal sealed record SearchRequest(int Id, LdapSearch Search) : LdapRequest(Id);

internal sealed record UnbindRequest(int Id) : LdapRequest(Id);

internal sealed record RefusedSearch(int Id, int Code, string Message) : LdapRequest(Id);

internal sealed record OtherRequest(int Id, int Operation) : LdapRequest(Id);

internal enum ResultCode
{
    Success = LdapCodes.Success,
}

internal sealed class FilterTooDeep : Exception
{
}

internal static class LdapWire
{
    public const int BindOp = 0;
    public const int BindResponseOp = 1;
    public const int UnbindOp = 2;
    public const int SearchOp = 3;
    public const int EntryOp = 4;
    public const int DoneOp = 5;
    public const int AbandonOp = 16;
    public const int ExtendedOp = 23;
    public const int ExtendedResponseOp = 24;

    static readonly AsnEncodingRules Rules = AsnEncodingRules.BER;

    static Asn1Tag App(int op, bool constructed = true) => new(TagClass.Application, op, constructed);

    static Asn1Tag Context(int n, bool constructed = false) => new(TagClass.ContextSpecific, n, constructed);

    public static async Task<byte[]?> ReadMessage(Stream stream, CancellationToken ct)
    {
        var head = new byte[2];
        return await Fill(stream, head, ct) ? await Rest(stream, head, ct) : null;
    }

    static async Task<byte[]?> Rest(Stream stream, byte[] head, CancellationToken ct)
    {
        var lengthBytes = new byte[head[1] < 0x80 ? 0 : head[1] & 0x7f];
        var length = lengthBytes.Length == 0 ? head[1] : await Length(stream, lengthBytes, ct);
        return Fits(head[0], length) ? await Body(stream, head, lengthBytes, length, ct) : null;
    }

    static bool Fits(byte tag, int length) => tag == 0x30 && length is >= 0 and <= LdapQuery.MaxMessageBytes;

    static async Task<int> Length(Stream stream, byte[] lengthBytes, CancellationToken ct) =>
        lengthBytes.Length is >= 1 and <= 3 && await Fill(stream, lengthBytes, ct) ? lengthBytes.Aggregate(0, (n, b) => (n << 8) | b) : -1;

    static async Task<byte[]?> Body(Stream stream, byte[] head, byte[] lengthBytes, int length, CancellationToken ct)
    {
        var body = new byte[length];
        return await Fill(stream, body, ct) ? [.. head, .. lengthBytes, .. body] : null;
    }

    static async Task<bool> Fill(Stream stream, byte[] buffer, CancellationToken ct)
    {
        try
        {
            await stream.ReadExactlyAsync(buffer, ct);
            return true;
        }
        catch (EndOfStreamException)
        {
            return false;
        }
    }

    public static LdapRequest Parse(byte[] message)
    {
        var outer = new AsnReader(message, Rules).ReadSequence();
        var id = (int)outer.ReadInteger();
        var tag = outer.PeekTag();
        return tag.TagClass == TagClass.Application && Parsers.TryGetValue(tag.TagValue, out var parse)
            ? parse(id, outer)
            : new OtherRequest(id, tag.TagValue);
    }

    static readonly FrozenDictionary<int, Func<int, AsnReader, LdapRequest>> Parsers = new Dictionary<int, Func<int, AsnReader, LdapRequest>>
    {
        [BindOp] = ParseBind,
        [UnbindOp] = (id, _) => new UnbindRequest(id),
        [SearchOp] = ParseSearch,
    }.ToFrozenDictionary();

    static LdapRequest ParseBind(int id, AsnReader outer)
    {
        var bind = outer.ReadSequence(App(BindOp));
        var version = (int)bind.ReadInteger();
        var name = Text(bind.ReadOctetString());
        var simple = bind.PeekTag().HasSameClassAndValue(Context(0));
        return new BindRequest(id, version, name, simple ? Text(bind.ReadOctetString(Context(0))) : null);
    }

    static LdapRequest ParseSearch(int id, AsnReader outer)
    {
        try
        {
            return ReadSearch(id, outer);
        }
        catch (FilterTooDeep)
        {
            return new RefusedSearch(id, LdapCodes.AdminLimitExceeded, "The filter nests deeper than " + LdapQuery.MaxDepth + " levels.");
        }
    }

    static LdapRequest ReadSearch(int id, AsnReader outer)
    {
        var search = outer.ReadSequence(App(SearchOp));
        var baseDn = Text(search.ReadOctetString());
        var scope = search.ReadEnumeratedValue<Scope>();
        search.ReadEnumeratedBytes();
        var sizeLimit = (int)search.ReadInteger();
        search.ReadInteger();
        var typesOnly = search.ReadBoolean();
        var filter = ReadFilter(search, 1);
        var attributes = search.ReadSequence();
        var names = ImmutableArray.CreateBuilder<string>();
        while (attributes.HasData)
        {
            names.Add(Text(attributes.ReadOctetString()));
        }

        return new SearchRequest(id, new LdapSearch(baseDn, scope, filter, names.ToImmutable(), typesOnly, sizeLimit));
    }

    static readonly FrozenDictionary<int, Func<AsnReader, int, Filter>> Filters = new Dictionary<int, Func<AsnReader, int, Filter>>
    {
        [0] = (r, depth) => new AndFilter(ReadSet(r.ReadSetOf(Context(0, true)), depth)),
        [1] = (r, depth) => new OrFilter(ReadSet(r.ReadSetOf(Context(1, true)), depth)),
        [2] = (r, depth) => new NotFilter(ReadFilter(r.ReadSequence(Context(2, true)), depth + 1)),
        [3] = (r, _) => ReadEqual(r.ReadSequence(Context(3, true))),
        [4] = (r, _) => ReadSubstrings(r.ReadSequence(Context(4, true))),
        [7] = (r, _) => new PresentFilter(Text(r.ReadOctetString(Context(7)))),
    }.ToFrozenDictionary();

    static Filter ReadFilter(AsnReader reader, int depth)
    {
        var tag = reader.PeekTag();
        if (depth > LdapQuery.MaxDepth)
        {
            throw new FilterTooDeep();
        }

        return tag.TagClass == TagClass.ContextSpecific && Filters.TryGetValue(tag.TagValue, out var read)
            ? read(reader, depth)
            : Unsupported(reader);
    }

    static Filter Unsupported(AsnReader reader)
    {
        reader.ReadEncodedValue();
        return new NotFilter(new AndFilter([]));
    }

    static ImmutableArray<Filter> ReadSet(AsnReader set, int depth)
    {
        var parts = ImmutableArray.CreateBuilder<Filter>();
        while (set.HasData)
        {
            parts.Add(ReadFilter(set, depth + 1));
        }

        return parts.ToImmutable();
    }

    static Filter ReadEqual(AsnReader assertion) => new EqualFilter(Text(assertion.ReadOctetString()), Text(assertion.ReadOctetString()));

    static Filter ReadSubstrings(AsnReader substrings)
    {
        var attribute = Text(substrings.ReadOctetString());
        var parts = substrings.ReadSequence();
        var pieces = new List<(int Kind, string Text)>();
        while (parts.HasData)
        {
            var kind = parts.PeekTag().TagValue;
            pieces.Add((kind, Text(parts.ReadOctetString(Context(kind)))));
        }

        return new SubstringFilter(attribute, Piece(pieces, 0), [.. pieces.Where(p => p.Kind == 1).Select(p => p.Text)], Piece(pieces, 2));
    }

    static string? Piece(List<(int Kind, string Text)> pieces, int kind) => pieces.Where(p => p.Kind == kind).Select(p => p.Text).FirstOrDefault();

    static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes);

    static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    public static byte[] Result(int id, int op, int code, string message)
    {
        var writer = new AsnWriter(Rules);
        using (writer.PushSequence())
        {
            writer.WriteInteger(id);
            using (writer.PushSequence(App(op)))
            {
                writer.WriteEnumeratedValue((ResultCode)code);
                writer.WriteOctetString([]);
                writer.WriteOctetString(Bytes(message));
            }
        }

        return writer.Encode();
    }

    public static byte[] Entry(int id, Entry entry)
    {
        var writer = new AsnWriter(Rules);
        using (writer.PushSequence())
        {
            writer.WriteInteger(id);
            using (writer.PushSequence(App(EntryOp)))
            {
                writer.WriteOctetString(Bytes(entry.Dn));
                using (writer.PushSequence())
                {
                    foreach (var attribute in entry.Attributes)
                    {
                        Attribute(writer, attribute);
                    }
                }
            }
        }

        return writer.Encode();
    }

    static void Attribute(AsnWriter writer, Attr attribute)
    {
        using (writer.PushSequence())
        {
            writer.WriteOctetString(Bytes(attribute.Name));
            using (writer.PushSetOf())
            {
                foreach (var value in attribute.Values)
                {
                    writer.WriteOctetString(Bytes(value));
                }
            }
        }
    }
}
