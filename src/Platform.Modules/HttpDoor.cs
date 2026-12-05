using System.Collections.Immutable;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Platform.Core;

namespace Platform.Modules;

public static class HttpDoor
{
    public static async Task<IResult> ToHttp<T>(this Task<Result<T>> result) => Answer(await result);

    public static async Task<IResult> ToHttpCreated<T>(this Task<Result<T>> result, Func<T, string> location)
    {
        var done = await result;
        return done.Ok ? TypedResults.Created(location(done.Value!), done.Value) : Problem(done.Errors);
    }

    public static IResult Answer<T>(Result<T> result) => result.Ok ? Success(result.Value) : Problem(result.Errors);

    public static IResult Problem(ImmutableArray<Error> errors)
    {
        var status = Status(Worst(errors));
        var problem = new ProblemDetails
        {
            Status = status,
            Title = errors[0].Message,
            Type = "https://plat.local/problems/" + errors[0].Code,
        };
        problem.Extensions["errors"] = errors.GroupBy(e => e.Field).ToDictionary(g => g.Key, g => g.Select(e => e.Message).ToArray());
        problem.Extensions["codes"] = errors.GroupBy(e => e.Field).ToDictionary(g => g.Key, g => g.Select(e => e.Code).ToArray());
        return TypedResults.Problem(problem);
    }

    public static Fault Worst(ImmutableArray<Error> errors) => errors.Max(e => e.Fault);

    public static int Status(Fault fault) => fault switch
    {
        Fault.Forbidden => StatusCodes.Status403Forbidden,
        Fault.Conflict => StatusCodes.Status409Conflict,
        Fault.NotFound => StatusCodes.Status404NotFound,
        _ => StatusCodes.Status400BadRequest,
    };

    static IResult Success<T>(T? value) => value is Done ? TypedResults.NoContent() : TypedResults.Ok(value);
}
