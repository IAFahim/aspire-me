using System.Text.Json;
using System.Text.Json.Serialization;

namespace Directory.Core;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(OrgUnit))]
[JsonSerializable(typeof(OuList))]
[JsonSerializable(typeof(User))]
[JsonSerializable(typeof(UserDetail))]
[JsonSerializable(typeof(UserList))]
[JsonSerializable(typeof(Group))]
[JsonSerializable(typeof(GroupDetail))]
[JsonSerializable(typeof(GroupList))]
[JsonSerializable(typeof(Computer))]
[JsonSerializable(typeof(ComputerList))]
[JsonSerializable(typeof(Joined))]
[JsonSerializable(typeof(Policy))]
[JsonSerializable(typeof(PolicyList))]
[JsonSerializable(typeof(PolicySettings))]
[JsonSerializable(typeof(Effective))]
[JsonSerializable(typeof(Desk))]
[JsonSerializable(typeof(Logon))]
[JsonSerializable(typeof(AuditLog))]
[JsonSerializable(typeof(Export))]
[JsonSerializable(typeof(NewOu))]
[JsonSerializable(typeof(NewUser))]
[JsonSerializable(typeof(NewPassword))]
[JsonSerializable(typeof(NewGroup))]
[JsonSerializable(typeof(NewMember))]
[JsonSerializable(typeof(NewComputer))]
[JsonSerializable(typeof(LogonRequest))]
public sealed partial class DirectoryJson : JsonSerializerContext;
