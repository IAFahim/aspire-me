using System.Text.Json;
using System.Text.Json.Serialization;

namespace PingPong.Contracts;

/// <summary>
/// Source-generated JSON metadata for every request and response type. Used by the CLI (which publishes as
/// Native AOT, where reflection-based JSON is trimmed away) and by the host, so both sides serialize the same way
/// without reflection. Add every new DTO here; the CLI's AOT publish fails in CI if one is missing.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(PingRequest))]
[JsonSerializable(typeof(PongResponse))]
[JsonSerializable(typeof(RallyRequest))]
[JsonSerializable(typeof(RallyResponse))]
[JsonSerializable(typeof(PlayerResponse))]
[JsonSerializable(typeof(LeaderboardResponse))]
[JsonSerializable(typeof(ServerInfoResponse))]
[JsonSerializable(typeof(ResetAllResponse))]
public sealed partial class ContractsJson : JsonSerializerContext;
