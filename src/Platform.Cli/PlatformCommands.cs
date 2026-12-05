using System.Text.Json.Serialization;

namespace Platform.Cli;

/// <summary>Commands about the platform itself rather than one module.</summary>
public sealed class PlatformCommands(PlatApi api, CliSettings settings)
{
    /// <summary>Show which platform this CLI talks to, whether the key works, and which modules it runs.</summary>
    public async Task Status(CancellationToken cancellationToken = default)
    {
        var platform = await api.GetAsync("/api/platform", CliJson.Default.PlatformStatus, cancellationToken);
        Output.Fields(
            ("platform", settings.ApiUrl.ToString()),
            ("environment", platform.Environment),
            ("modules", string.Join(", ", platform.Modules)));
    }
}

public sealed record PlatformStatus(IReadOnlyList<string> Modules, string Environment);

[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(PlatformStatus))]
internal sealed partial class CliJson : JsonSerializerContext;
