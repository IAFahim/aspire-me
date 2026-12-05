namespace PingPong.Cli;

public sealed record CliSettings(Uri ApiUrl, string? AdminKey)
{
    public const string ApiUrlVariable = "PINGPONG_API_URL";
    public const string AdminKeyVariable = "PINGPONG_ADMIN_KEY";
    public static readonly Uri DefaultApiUrl = new("http://localhost:5103");

    public static CliSettings FromEnvironment()
    {
        var url = Environment.GetEnvironmentVariable(ApiUrlVariable);
        var apiUrl = string.IsNullOrWhiteSpace(url) ? DefaultApiUrl : new Uri(url, UriKind.Absolute);
        var adminKey = Environment.GetEnvironmentVariable(AdminKeyVariable);
        return new CliSettings(apiUrl, string.IsNullOrWhiteSpace(adminKey) ? null : adminKey);
    }
}

/// <summary>
/// The CLI's whole dependency graph: one API client. ConsoleAppFramework resolves command
/// constructors from ConsoleApp.ServiceProvider, so no DI container package is needed.
/// </summary>
internal sealed class CliServices(CliSettings settings) : IServiceProvider
{
    private readonly Lazy<Api.PingPongApiClient> client = new(() =>
        new Api.PingPongApiClient(new HttpClient { BaseAddress = settings.ApiUrl, Timeout = TimeSpan.FromSeconds(30) }, settings.AdminKey));

    public object? GetService(Type serviceType) =>
        serviceType == typeof(Api.PingPongApiClient) ? client.Value
        : serviceType == typeof(CliSettings) ? settings
        : null;
}
