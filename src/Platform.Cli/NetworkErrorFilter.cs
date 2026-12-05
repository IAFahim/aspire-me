using ConsoleAppFramework;

namespace Platform.Cli;

internal sealed class NetworkErrorFilter(ConsoleAppFilter next) : ConsoleAppFilter(next)
{
    public override async Task InvokeAsync(ConsoleAppContext context, CancellationToken cancellationToken)
    {
        try
        {
            await Next.InvokeAsync(context, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            Fail("could not reach the platform at " + Url() + " (" + ex.Message + "). Set " + CliSettings.UrlVariable + ".");
        }
        catch (Npgsql.NpgsqlException ex)
        {
            Fail("could not reach the database at " + Url() + " (" + ex.Message + ").");
        }
        catch (InvalidOperationException ex)
        {
            Fail(ex.Message);
        }
    }

    static string? Url() => (ConsoleApp.ServiceProvider?.GetService(typeof(CliSettings)) as CliSettings)?.Url.ToString();

    static void Fail(string message)
    {
        ConsoleApp.LogError("error: " + message);
        Environment.ExitCode = Output.Failed;
    }
}
