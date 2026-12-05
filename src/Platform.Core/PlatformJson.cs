using System.Text.Json;
using System.Text.Json.Serialization;

namespace Platform.Core;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(Done))]
[JsonSerializable(typeof(Error))]
public sealed partial class PlatformJson : JsonSerializerContext;
