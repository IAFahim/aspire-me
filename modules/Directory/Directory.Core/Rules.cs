using System;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using Platform.Core;

namespace Directory.Core;

public static class Patterns
{
    public static readonly Regex Account = new("^[a-z0-9][a-z0-9._-]{0,19}$", RegexOptions.CultureInvariant);
    public static readonly Regex Name = new("^[a-z0-9][a-z0-9._-]{0,63}$", RegexOptions.CultureInvariant);
    public static readonly Regex Computer = new("^[A-Z0-9][A-Z0-9-]{0,14}$", RegexOptions.CultureInvariant);
    public static readonly Regex Role = new("^[a-z][a-z0-9]{0,30}\\.[a-z][a-z0-9-]{0,30}$", RegexOptions.CultureInvariant);
    public static readonly Regex Module = new("^[a-z][a-z0-9]{0,39}$", RegexOptions.CultureInvariant);
    public static readonly Regex Mail = new("^[^@\\s]{1,64}@[^@\\s]{1,189}$", RegexOptions.CultureInvariant);
}

public static class Rules
{
    public const int MaxDisplayName = 128;
    public const int MaxDescription = 200;
    public const int MaxOs = 64;
    public const int MaxDepth = 16;
    public const int MaxPassword = 256;
    public const int MaxSignInPassword = 1024;
    public const int MaxApps = 32;
    public const int MaxWallpaper = 2048;
    public const int MaxLabel = 64;
    public const int DefaultMinPasswordLength = 8;
    public const int MaxAudit = 1000;

    public static Error? Admin(Caller caller) => caller.Holds(Names.Admin) ? null : Errors.Forbidden(Names.Admin);

    public static Error? Account(string account) =>
        Patterns.Account.IsMatch(account) ? null : Errors.Invalid("account", "name", "An account name is 1 to 20 characters: a to z, 0 to 9, '.', '_' or '-', starting with a letter or digit.");

    public static Error? GroupName(string name, string field = "name") =>
        Patterns.Name.IsMatch(name) ? null : Errors.Invalid(field, "name", "A group name is 1 to 64 characters: a to z, 0 to 9, '.', '_' or '-'.");

    public static Error? PolicyName(string name) =>
        Patterns.Name.IsMatch(name) ? null : Errors.Invalid("policy", "name", "A policy name is 1 to 64 characters: a to z, 0 to 9, '.', '_' or '-'.");

    public static Error? ComputerName(string name) =>
        Patterns.Computer.IsMatch(name) ? null : Errors.Invalid("computer", "name", "A computer name is 1 to 15 characters: A to Z, 0 to 9 or '-'.");

    public static Error? Role(string role) =>
        Patterns.Role.IsMatch(role) ? null : Errors.Invalid("role", "name", "A role is '<module>.<name>' in lower case, for example directory.admin.");

    public static Error? Ou(string path, string field = "ou") =>
        path.Length == 0 || ValidPath(path) ? null : Errors.Invalid(field, "path", "An OU path is up to 16 names joined by '/', each 1 to 64 characters: a to z, 0 to 9, '.', '_' or '-'.");

    public static Error? NewOuPath(string path) =>
        path.Length > 0 && ValidPath(path) ? null : Errors.Invalid("path", "path", "An OU path is 1 to 16 names joined by '/', each 1 to 64 characters: a to z, 0 to 9, '.', '_' or '-'.");

    public static Error? DisplayName(string name) =>
        name.Length is > 0 and <= MaxDisplayName && !name.Any(char.IsControl) ? null : Errors.Invalid("displayName", "length", "A display name is 1 to 128 characters.");

    public static Error? Mail(string? mail) =>
        mail is null || Patterns.Mail.IsMatch(mail) ? null : Errors.Invalid("mail", "format", "A mail address looks like name@example.com.");

    public static Error? Description(string? text) =>
        Text.Fits(text, MaxDescription) ? null : Errors.Invalid("description", "length", "A description is at most 200 characters.");

    public static Error? Os(string os) =>
        os.Length is > 0 and <= MaxOs ? null : Errors.Invalid("os", "length", "An operating system name is 1 to 64 characters.");

    public static Error? Kind(string kind) =>
        kind is Names.UserKind or Names.GroupKind ? null : Errors.Invalid("kind", "kind", "A member is a user or a group.");

    public static Error? Password(string password, int min) =>
        password.Length >= min && password.Length <= MaxPassword ? null : Errors.Invalid("password", "length", "A password here is " + min + " to 256 characters.");

    public static Error? Limit(int limit) =>
        limit is >= 1 and <= MaxAudit ? null : Errors.Invalid("limit", "range", "Limit must be between 1 and 1000.");

    public static bool CanTry(string account, string password) =>
        Patterns.Account.IsMatch(account) && password.Length is > 0 and <= MaxSignInPassword;

    public static ImmutableArray<Error> CreateOu(Caller caller, NewOu ou) =>
        Errors.Check(Admin(caller), NewOuPath(ou.Path), Description(ou.Description));

    public static ImmutableArray<Error> RemoveOu(Caller caller, string path) => Errors.Check(Admin(caller), NewOuPath(path));

    public static ImmutableArray<Error> CreateUser(Caller caller, NewUser user) =>
        Errors.Check(Admin(caller), Account(user.Account), DisplayName(user.DisplayName), Mail(user.Mail), Ou(user.Ou ?? ""), Password(user.Password, 1));

    public static ImmutableArray<Error> ChangeUser(Caller caller, string account) => Errors.Check(Admin(caller), Account(account));

    public static ImmutableArray<Error> CreateGroup(Caller caller, NewGroup group) =>
        Errors.Check(Admin(caller), GroupName(group.Name), Ou(group.Ou ?? ""), Description(group.Description));

    public static ImmutableArray<Error> ChangeMember(Caller caller, string group, NewMember member) =>
        Errors.Check(Admin(caller), GroupName(group, "group"), Kind(member.Kind), MemberName(member));

    public static ImmutableArray<Error> ChangeGrant(Caller caller, string group, string role) =>
        Errors.Check(Admin(caller), GroupName(group, "group"), Role(role));

    public static ImmutableArray<Error> Join(Caller caller, NewComputer computer) =>
        Errors.Check(Admin(caller), ComputerName(computer.Name), Os(computer.Os ?? ""), Ou(computer.Ou ?? ""));

    public static ImmutableArray<Error> PutPolicy(Caller caller, string name, PolicySettings settings) =>
        Errors.Check([Admin(caller), PolicyName(name), .. Settings(settings)]);

    public static ImmutableArray<Error> ChangeLink(Caller caller, string policy, string ou) =>
        Errors.Check(Admin(caller), PolicyName(policy), Ou(ou));

    public static ImmutableArray<Error> Settings(PolicySettings settings) =>
        Errors.Check(MinLength(settings.MinPasswordLength), ScreenLock(settings.ScreenLockMinutes), Wallpaper(settings.Wallpaper), Apps(settings.Apps));

    public static Error? MinLength(int? value) =>
        value is null or (>= 1 and <= 128) ? null : Errors.Invalid("minPasswordLength", "range", "Minimum password length is 1 to 128.");

    public static Error? ScreenLock(int? value) =>
        value is null or (>= 0 and <= 1440) ? null : Errors.Invalid("screenLockMinutes", "range", "Screen lock is 0 to 1440 minutes.");

    public static Error? Wallpaper(string? url) =>
        url is null || IsHttps(url) ? null : Errors.Invalid("wallpaper", "https", "A wallpaper is an https:// address of at most 2048 characters.");

    public static Error? Apps(ImmutableArray<string>? apps) =>
        apps is not { } list || ValidApps(list) ? null : Errors.Invalid("apps", "apps", "Apps is '*' alone, or 1 to 32 different module names in lower case.");

    static Error? MemberName(NewMember member) =>
        member.Kind == Names.GroupKind ? GroupName(member.Name, "member") : Account(member.Name) is null ? null : Errors.Invalid("member", "name", "No such account name.");

    static bool ValidPath(string path) =>
        Paths.Depth(path) <= MaxDepth && Paths.Segments(path).All(Patterns.Name.IsMatch);

    static bool IsHttps(string url) =>
        url.Length <= MaxWallpaper && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https";

    static bool ValidApps(ImmutableArray<string> apps) => apps is ["*"] || ValidList(apps);

    static bool ValidList(ImmutableArray<string> apps) => apps.Length is > 0 and <= MaxApps && AllModules(apps);

    static bool AllModules(ImmutableArray<string> apps) => apps.All(Patterns.Module.IsMatch) && apps.Distinct().Count() == apps.Length;
}

public static class Normal
{
    public static NewOu Ou(NewOu ou) => new(Names.Path(ou.Path), Names.Optional(ou.Description));

    public static NewUser User(NewUser user) =>
        new(Names.Account(user.Account), Names.Clean(user.DisplayName), user.Password ?? "", Names.Optional(user.Mail), Names.Path(user.Ou));

    public static NewGroup Group(NewGroup group) => new(Names.Account(group.Name), Names.Path(group.Ou), Names.Optional(group.Description));

    public static NewMember Member(NewMember member) => new(Names.Kind(member.Kind), Names.Account(member.Name));

    public static NewComputer Computer(NewComputer computer) =>
        new(Names.Computer(computer.Name), Names.Optional(computer.Os) ?? "Windows 11", Names.Path(computer.Ou));

    public static LogonRequest Logon(LogonRequest request) =>
        new(Names.Computer(request.Computer), request.Secret ?? "", Names.Account(request.Account), request.Password ?? "");

    public static PolicySettings Settings(PolicySettings settings) =>
        settings with { Wallpaper = Names.Optional(settings.Wallpaper), Apps = Apps(settings.Apps) };

    static ImmutableArray<string>? Apps(ImmutableArray<string>? apps) =>
        apps is { } list ? [.. list.Select(Names.Account)] : null;
}
