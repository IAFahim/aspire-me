using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using ModelContextProtocol.Protocol;
using Platform.Core;

namespace Platform.Mcp;

public static class McpDoor
{
    public static async Task<CallToolResult> ToTool<T>(this Task<Result<T>> result, JsonTypeInfo<T> type) => Answer(await result, type);

    public static async Task<CallToolResult> ToSurface<T>(this Task<Result<T>> result, JsonTypeInfo<T> type, Surface surface)
    {
        var done = Answer(await result, type);
        return done.IsError == true ? done : surface.Attach(done);
    }

    public static CallToolResult Answer<T>(Result<T> result, JsonTypeInfo<T> type) =>
        result.Ok ? Success(JsonSerializer.SerializeToNode(result.Value!, type)) : Failure(result.Errors);

    static CallToolResult Success(JsonNode? value) => new()
    {
        Content = [new TextContentBlock { Text = value?.ToJsonString() ?? "{}" }],
        StructuredContent = value as JsonObject is { } obj ? JsonSerializer.SerializeToElement(obj, McpJson.Default.JsonObject) : null,
    };

    static CallToolResult Failure(System.Collections.Immutable.ImmutableArray<Error> errors) => new()
    {
        IsError = true,
        Content = [.. errors.Select(e => new TextContentBlock { Text = Line(e) })],
        StructuredContent = JsonSerializer.SerializeToElement(new ToolErrors([.. errors]), McpJson.Default.ToolErrors),
    };

    static string Line(Error error) => error.Field.Length == 0 ? error.Message : error.Field + ": " + error.Message;
}

public sealed record ToolErrors(Error[] Errors);

public static class Surfaces
{
    public static CallToolResult Attach(this Surface surface, CallToolResult result)
    {
        result.Meta = new JsonObject { ["ui"] = new JsonObject { ["resourceUri"] = surface.Uri } };
        var data = result.StructuredContent is { } value ? JsonNode.Parse(value.GetRawText()) : null;
        var update = new JsonObject
        {
            ["version"] = "1.0",
            ["updateDataModel"] = new JsonObject { ["surfaceId"] = surface.Name, ["path"] = "/", ["value"] = data },
        };
        result.Content = [.. result.Content, new EmbeddedResourceBlock
        {
            Resource = new TextResourceContents { Uri = surface.Uri + "/data", MimeType = Surface.MimeType, Text = update.ToJsonString() },
        }];
        return result;
    }

    public static ResourceContents Contents(this Surface surface) =>
        new TextResourceContents { Uri = surface.Uri, MimeType = Surface.MimeType, Text = surface.Template };
}

[System.Text.Json.Serialization.JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[System.Text.Json.Serialization.JsonSerializable(typeof(JsonObject))]
[System.Text.Json.Serialization.JsonSerializable(typeof(ToolErrors))]
public sealed partial class McpJson : System.Text.Json.Serialization.JsonSerializerContext;

public static class Templates
{
    public static string Read(System.Reflection.Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException("Missing template " + name + ".");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
