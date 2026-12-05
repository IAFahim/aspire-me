namespace Platform.Cli;

/// <summary>A tiny service provider for command constructors: one shared HttpClient. No DI package needed.</summary>
internal sealed class CliServices(string baseUrl) : IServiceProvider
{
    private readonly HttpClient _http = new() { BaseAddress = new Uri(baseUrl) };

    public object? GetService(Type serviceType) => serviceType == typeof(HttpClient) ? _http : null;
}
