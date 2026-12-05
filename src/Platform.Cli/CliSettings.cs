namespace Platform.Cli;

public sealed record CliSettings(Uri ApiUrl, string? Key)
{
    public const string UrlVariable = "PLAT_URL";
    public const string KeyVariable = "PLAT_KEY";
    public static readonly Uri DefaultApiUrl = new("http://localhost:5100");

    public static CliSettings FromEnvironment()
    {
        var url = Environment.GetEnvironmentVariable(UrlVariable);
        var key = Environment.GetEnvironmentVariable(KeyVariable);
        return new CliSettings(
            string.IsNullOrWhiteSpace(url) ? DefaultApiUrl : new Uri(url, UriKind.Absolute),
            string.IsNullOrWhiteSpace(key) ? null : key.Trim());
    }
}

/// <summary>
/// The CLI's whole dependency graph: one API client. ConsoleAppFramework resolves command constructors from
/// ConsoleApp.ServiceProvider, so no DI container package is needed.
/// </summary>
internal sealed class CliServices(CliSettings settings) : IServiceProvider
{
    private readonly Lazy<PlatApi> _api = new(() =>
    {
        var http = new HttpClient { BaseAddress = settings.ApiUrl, Timeout = TimeSpan.FromSeconds(30) };
        if (settings.Key is not null)
        {
            http.DefaultRequestHeaders.Authorization = new("Bearer", settings.Key);
        }

        return new PlatApi(http);
    });

    public object? GetService(Type serviceType) =>
        serviceType == typeof(PlatApi) ? _api.Value
        : serviceType == typeof(CliSettings) ? settings
        : null;
}
