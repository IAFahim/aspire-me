using Microsoft.AspNetCore.Diagnostics;
using Npgsql;

namespace Platform.Host;

public sealed class DatabaseHiccup(IProblemDetailsService problems) : IExceptionHandler
{
    public const string Title = "The database dropped the connection. Try again";

    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken cancellationToken)
    {
        if (!Transient(exception))
        {
            return false;
        }

        NpgsqlConnection.ClearAllPools();
        http.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        http.Response.Headers.RetryAfter = "1";
        return await problems.TryWriteAsync(new() { HttpContext = http, ProblemDetails = { Status = 503, Title = Title } });
    }

    public static bool Transient(Exception? exception) =>
        exception is NpgsqlException { IsTransient: true } || exception?.InnerException is { } inner && Transient(inner);
}
