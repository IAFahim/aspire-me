using System.Collections.Immutable;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json.Serialization;
using ConsoleAppFramework;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Platform.Core;
using Platform.Mcp;

namespace Platform.Cli;

public sealed class PlatformCommands(CliServices services)
{
    /// <summary>Show who you are, which modules you see and why the others are hidden.</summary>
    /// <param name="json">Print JSON instead of text.</param>
    public async Task<int> Status(bool json = false, CancellationToken cancellationToken = default)
    {
        var settings = services.Settings;
        if (settings.IsLocal)
        {
            Output.Fields(("platform", settings.Url.ToString()), ("binding", "local: every module runs inside plat, as operator"));
            return 0;
        }

        var view = await services.Get<PlatHttp>().Get("/api/platform", CliJson.Default.PlatformView, cancellationToken);
        return Output.Show(view, json, CliJson.Default.PlatformView, v => Board(v, settings));
    }

    /// <summary>Sign in with a directory account. Stores a session token in ~/.config/plat/session.</summary>
    /// <param name="account">Account name.</param>
    public async Task<int> Login([Argument] string account, CancellationToken cancellationToken = default)
    {
        Console.Error.Write("password for " + account + ": ");
        var password = Secret.ReadLine();
        var http = services.Get<PlatHttp>();
        var signedIn = await http.Post("/api/session", new SignInRequest(null, account, password, false),
            CliJson.Default.SignInRequest, CliJson.Default.SignedIn, cancellationToken);
        return Output.Show(signedIn, false, CliJson.Default.SignedIn, s => Save(s));
    }

    /// <summary>Forget the stored session token.</summary>
    public int Logout()
    {
        Console.WriteLine(SessionFile.Delete() ? "signed out" : "no stored session");
        return 0;
    }

    /// <summary>Issue a token for an agent (MCP client). It acts as you, with your roles. Shown once.</summary>
    /// <param name="label">A name for the token, to revoke it later.</param>
    /// <param name="days">Days until it expires, 1 to 90.</param>
    [Command("token new")]
    public async Task<int> TokenNew([Argument] string label, int days = 30, CancellationToken cancellationToken = default)
    {
        var issued = await services.Get<PlatHttp>().Post("/api/tokens", new TokenRequest(label, days),
            CliJson.Default.TokenRequest, CliJson.Default.IssuedToken, cancellationToken);
        return Output.Show(issued, false, CliJson.Default.IssuedToken, t => Output.Fields(("account", t.Account), ("label", t.Label), ("expires", Output.When(t.Expires)), ("token", t.Token)));
    }

    /// <summary>Revoke one of your agent tokens.</summary>
    /// <param name="label">The token's label.</param>
    [Command("token revoke")]
    public async Task<int> TokenRevoke([Argument] string label, CancellationToken cancellationToken = default)
    {
        var done = await services.Get<PlatHttp>().Delete("/api/tokens/" + PlatHttp.Segment(label), cancellationToken);
        return Output.Show(done, false, PlatformJson.Default.Done, _ => Console.WriteLine("revoked " + label));
    }

    /// <summary>Print change events as they happen, one line each. Ctrl+C stops.</summary>
    public async Task<int> Events(CancellationToken cancellationToken = default)
    {
        using var response = await services.Get<PlatHttp>().Client.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return Output.Fail(await PlatHttp.Problem(response, cancellationToken));
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        await foreach (var item in SseParser.Create(stream).EnumerateAsync(cancellationToken))
        {
            Console.WriteLine(DateTimeOffset.Now.ToString("HH:mm:ss") + "  " + item.EventType.PadRight(6) + "  " + item.Data);
        }

        return 0;
    }

    /// <summary>Serve every module's tools to an agent over MCP on stdin and stdout.</summary>
    public async Task<int> Mcp(CancellationToken cancellationToken = default)
    {
        var remote = await RemoteCaller(cancellationToken);
        if (remote is { Caller.IsOperator: true })
        {
            Console.Error.WriteLine("error: plat mcp takes a user or agent token (plat login, plat token new), never the operator key.");
            return Output.NotAllowed;
        }

        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Services.AddSingleton(services.Get<ICallerSource>());
        var mcp = builder.Services.AddMcpServer(o => o.ServerInfo = new() { Name = "plat", Version = "1.0" }).WithStdioServerTransport();
        var sight = remote ?? Sight.Everything(services.Get<ICallerSource>().Current);
        mcp.HideTools((_, _) => ValueTask.FromResult(sight));
        services.Tools.ForEach(add => add(mcp, services));
        await builder.Build().RunAsync(cancellationToken);
        return 0;
    }

    async Task<Sight?> RemoteCaller(CancellationToken ct)
    {
        if (services.Settings.IsLocal)
        {
            return null;
        }

        var view = await services.Get<PlatHttp>().Get("/api/platform", CliJson.Default.PlatformView, ct);
        return view.Ok ? new Sight(new Caller(view.Value!.Me.Account, view.Value.Me.Roles, view.Value.Me.Operator), view.Value.Modules) : null;
    }

    static void Save(SignedIn signedIn)
    {
        SessionFile.Write(signedIn.Token!);
        Console.WriteLine("signed in as " + signedIn.Account);
    }

    static void Board(PlatformView view, CliSettings settings)
    {
        Output.Fields(("platform", settings.Url.ToString()), ("you", Who(view.Me)), ("environment", view.Environment));
        Console.WriteLine();
        foreach (var module in view.Modules)
        {
            Console.WriteLine("  ● " + module);
        }

        foreach (var hidden in view.Hidden)
        {
            Console.WriteLine("  ○ " + hidden.Module.PadRight(10) + " " + hidden.Reason + " (" + hidden.Source + ")");
        }
    }

    static string Who(Me me) => me.Operator
        ? "operator (break-glass key: you see every module)"
        : me.Account + " [" + string.Join(", ", me.Roles) + "]";
}

static class Secret
{
    public static string ReadLine()
    {
        if (Console.IsInputRedirected)
        {
            return Console.ReadLine() ?? "";
        }

        var text = new System.Text.StringBuilder();
        for (var key = Console.ReadKey(true); key.Key != ConsoleKey.Enter; key = Console.ReadKey(true))
        {
            Edit(text, key);
        }

        Console.Error.WriteLine();
        return text.ToString();
    }

    static void Edit(System.Text.StringBuilder text, ConsoleKeyInfo key)
    {
        if (key.Key == ConsoleKey.Backspace)
        {
            text.Length = Math.Max(0, text.Length - 1);
            return;
        }

        text.Append(key.KeyChar);
    }
}

public sealed record Me(string Account, bool Operator, string Kind, ImmutableArray<string> Roles);

public sealed record Hidden(string Module, string Reason, string Source);

public sealed record PlatformView(Me Me, ImmutableArray<string> Modules, ImmutableArray<Hidden> Hidden, bool Directory, string Environment);

public sealed record SignInRequest(string? Key, string? Account, string? Password, bool Cookie);

public sealed record SignedIn(string Account, bool Operator, string? Token);

public sealed record TokenRequest(string Label, int Days);

public sealed record IssuedToken(string Account, string Label, DateTimeOffset Expires, string Token);

[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(PlatformView))]
[JsonSerializable(typeof(SignInRequest))]
[JsonSerializable(typeof(SignedIn))]
[JsonSerializable(typeof(TokenRequest))]
[JsonSerializable(typeof(IssuedToken))]
public sealed partial class CliJson : JsonSerializerContext;
