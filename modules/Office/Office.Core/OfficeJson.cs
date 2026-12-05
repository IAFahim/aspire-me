using System.Text.Json;
using System.Text.Json.Serialization;

namespace Office.Core;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(Person))]
[JsonSerializable(typeof(NewPerson))]
[JsonSerializable(typeof(PersonChange))]
[JsonSerializable(typeof(People))]
[JsonSerializable(typeof(Leave))]
[JsonSerializable(typeof(NewLeave))]
[JsonSerializable(typeof(Leaves))]
[JsonSerializable(typeof(OutThisWeek))]
[JsonSerializable(typeof(Asset))]
[JsonSerializable(typeof(NewAsset))]
[JsonSerializable(typeof(Assets))]
[JsonSerializable(typeof(AssetHistory))]
public sealed partial class OfficeJson : JsonSerializerContext;
