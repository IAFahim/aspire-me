using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Http;
using Platform.Core;

namespace Platform.Modules;

public static class Agent
{
    public static IResult Payload<T>(Surface surface, Result<T> result, JsonTypeInfo<T> type)
    {
        if (!result.Ok)
        {
            return HttpDoor.Problem(result.Errors);
        }

        var messages = JsonNode.Parse(surface.Template)!.AsArray();
        messages.Add((JsonNode)new JsonObject
        {
            ["version"] = "1.0",
            ["updateDataModel"] = new JsonObject
            {
                ["surfaceId"] = surface.Name,
                ["path"] = "/",
                ["value"] = JsonSerializer.SerializeToNode(result.Value!, type),
            },
        });
        return TypedResults.Text(messages.ToJsonString(), "application/json");
    }
}
