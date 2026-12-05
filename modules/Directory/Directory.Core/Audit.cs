using System;
using Platform.Core;

namespace Directory.Core;

public static class Audit
{
    public const string SignIn = "sign-in";
    public const string Logon = "logon";

    public static AuditEntry Of(Guid id, DateTimeOffset at, Caller caller, string action, string subject) =>
        new(id, at, caller.Account, action, subject, true);

    public const int MaxActor = 64;
    public const int MaxSubject = 200;

    public static AuditEntry Attempt(Guid id, DateTimeOffset at, string action, string account, string subject, bool ok) =>
        new(id, at, Clip(account, MaxActor), action, Clip(subject, MaxSubject), ok);

    public static string Clip(string text, int max) => text.Length <= max ? text : text[..max];
}
