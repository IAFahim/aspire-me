using System;

namespace Directory.Core;

public static class Lockout
{
    public const int Threshold = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan Duration = TimeSpan.FromMinutes(15);

    public static bool IsLocked(LockState state, DateTimeOffset now) => state.LockedUntil > now;

    public static LockState Next(LockState state, bool ok, DateTimeOffset now) =>
        IsLocked(state, now) ? state : ok ? LockState.Clear : Failed(state, now);

    public static bool Allows(Credential? credential, bool verified, Attempt? attempt) =>
        credential is { Enabled: true } && verified && attempt is { Counted: true };

    static LockState Failed(LockState state, DateTimeOffset now)
    {
        var inWindow = state.FirstFailure > now - Window;
        var failures = inWindow ? state.Failures + 1 : 1;
        return new LockState(failures, inWindow ? state.FirstFailure : now, failures >= Threshold ? now + Duration : state.LockedUntil);
    }
}
