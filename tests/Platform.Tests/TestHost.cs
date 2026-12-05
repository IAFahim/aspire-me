using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Platform.Tests;

public class TestHost : WebApplicationFactory<Program>
{
    public const string Key = "platform-test-key-0123";

    protected virtual string? Modules => "pingpong";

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

public sealed class HostWithoutPingPong : TestHost
{
    protected override string Modules => "none";
}

public sealed class HostWithUnknownModule : TestHost
{
    protected override string Modules => "ofice";
}
