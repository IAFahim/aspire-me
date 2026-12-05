using System.Text.Json;
using System.Text.Json.Serialization;

namespace PingPong.Core;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(RallyRequest))]
[JsonSerializable(typeof(Pong))]
[JsonSerializable(typeof(RallyScore))]
[JsonSerializable(typeof(Player))]
[JsonSerializable(typeof(Leaderboard))]
[JsonSerializable(typeof(NodeInfo))]
[JsonSerializable(typeof(Cleared))]
public sealed partial class PingPongJson : JsonSerializerContext;
