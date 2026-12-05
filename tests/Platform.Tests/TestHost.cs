using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Platform.Tests;

/// <summary>The real host, every module in Development mode (in-memory Orleans), on ports no other test uses.</summary>
public class TestHost : WebApplicationFactory<Program>
{
    public const string Key = "platform-test-key-0123";

    protected virtual string? Modules => null;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Platform:ApiKey", Key);
        builder.UseSetting("Platform:Orleans:SiloPort", "21112");
        builder.UseSetting("Platform:Orleans:GatewayPort", "40001");
        if (Modules is not null)
        {
            builder.UseSetting("Platform:Modules", Modules);
        }
    }

    public HttpClient SignedIn()
    {
        var http = CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", Key);
        return http;
    }
}

/// <summary>A process that runs no ping pong: what a PC with only Office installed would run.</summary>
public sealed class HostWithoutPingPong : TestHost
{
    protected override string Modules => "none";
}

public sealed class HostWithUnknownModule : TestHost
{
    protected override string Modules => "ofice";
}
