namespace Platform.Core;

public sealed record Surface(string Module, string Name, string Template)
{
    public const string MimeType = "application/a2ui+json";

    public string Uri => "a2ui://" + Module + "/" + Name;
}
