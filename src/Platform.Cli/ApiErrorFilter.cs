using System.Net;
using ConsoleAppFramework;

namespace Platform.Cli;

/// <summary>
/// Exit codes, the same for every module: 0 ok, 1 error, 2 not found, 3 rejected (validation or conflict),
/// 4 not signed in. API and network failures become one line on stderr, never a stack trace.
/// </summary>
internal sealed class ApiErrorFilter(ConsoleAppFilter next) : ConsoleAppFilter(next)
{
    public const int Failed = 1, NotFound = 2, Rejected = 3, NotSignedIn = 4;

    public override async Task InvokeAsync(ConsoleAppContext context, CancellationToken cancellationToken)
    {
        try
        {
            await Next.InvokeAsync(context, cancellationToken);
        }
        catch (ApiException ex)
        {
            ConsoleApp.LogError($"error: {ex.Message}");
            Environment.ExitCode = ex.StatusCode switch
            {
                HttpStatusCode.NotFound => NotFound,
                HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity => Rejected,
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => NotSignedIn,
                _ => Failed,
            };
        }
        catch (HttpRequestException ex)
        {
            var url = (ConsoleApp.ServiceProvider?.GetService(typeof(CliSettings)) as CliSettings)?.ApiUrl;
            ConsoleApp.LogError($"error: could not reach the platform at {url} ({ex.Message}). Set {CliSettings.UrlVariable}.");
            Environment.ExitCode = Failed;
        }
    }
}
