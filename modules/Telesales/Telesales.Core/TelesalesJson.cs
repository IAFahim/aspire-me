using System.Text.Json;
using System.Text.Json.Serialization;

namespace Telesales.Core;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(Campaign))]
[JsonSerializable(typeof(CampaignList))]
[JsonSerializable(typeof(CampaignRequest))]
[JsonSerializable(typeof(Lead))]
[JsonSerializable(typeof(LeadList))]
[JsonSerializable(typeof(LeadRequest))]
[JsonSerializable(typeof(LeadEdit))]
[JsonSerializable(typeof(CallRequest))]
[JsonSerializable(typeof(CallLogged))]
[JsonSerializable(typeof(CallList))]
[JsonSerializable(typeof(LeadCard))]
[JsonSerializable(typeof(Panel))]
[JsonSerializable(typeof(AuditList))]
public sealed partial class TelesalesJson : JsonSerializerContext;
