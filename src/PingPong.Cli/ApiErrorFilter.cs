using ConsoleAppFramework;
using PingPong.Cli.Api;

namespace PingPong.Cli;

/// <summary>Turns API and network failures into one readable line and exit code 1, not a stack trace.</summary>
internal sealed class ApiErrorFilter(ConsoleAppFilter next) : ConsoleAppFilter(next)
{
    public override async Task InvokeAsync(ConsoleAppContext context, CancellationToken cancellationToken)
    {
        try
        {
            await Next.InvokeAsync(context, cancellationToken);
        }
        catch (ApiException ex)
        {
            ConsoleApp.LogError($"error: {ex.Message}");
            Environment.ExitCode = 1;
        }
        catch (HttpRequestException ex)
        {
            var url = (ConsoleApp.ServiceProvider?.GetService(typeof(CliSettings)) as CliSettings)?.ApiUrl;
            ConsoleApp.LogError($"error: could not reach the API at {url} ({ex.Message}). Set {CliSettings.ApiUrlVariable}.");
            Environment.ExitCode = 1;
        }
    }
}
