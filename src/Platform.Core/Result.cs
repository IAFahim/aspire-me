using System;
using System.Collections.Immutable;

namespace Platform.Core;

public enum Fault { Invalid, NotFound, Conflict, Forbidden }

public sealed record Error(Fault Fault, string Field, string Code, string Message);

public readonly record struct Result<T>(T? Value, ImmutableArray<Error> Errors)
{
    public bool Ok => Errors.IsDefaultOrEmpty;

    public static implicit operator Result<T>(T value) => new(value, ImmutableArray<Error>.Empty);

    public static implicit operator Result<T>(ImmutableArray<Error> errors) => new(default, errors);

    public static implicit operator Result<T>(Error error) => new(default, [error]);
}

public readonly record struct Done;

public static class Errors
{
    public static Error Invalid(string field, string code, string message) => new(Fault.Invalid, field, code, message);

    public static Error NotFound(string field, string message) => new(Fault.NotFound, field, "not_found", message);

    public static Error Conflict(string field, string code, string message) => new(Fault.Conflict, field, code, message);

    public static Error Forbidden(string role) => new(Fault.Forbidden, "", "forbidden", "This needs the role " + role + ".");

    public static ImmutableArray<Error> Check(params ReadOnlySpan<Error?> checks)
    {
        var builder = ImmutableArray.CreateBuilder<Error>();
        foreach (var error in checks)
        {
            Add(builder, error);
        }

        return builder.ToImmutable();
    }

    static void Add(ImmutableArray<Error>.Builder builder, Error? error)
    {
        if (error is not null)
        {
            builder.Add(error);
        }
    }
}
