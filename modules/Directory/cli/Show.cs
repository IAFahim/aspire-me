using System.Collections.Immutable;
using Directory.Core;
using Platform.Cli;

namespace Directory.Cli;

internal static class Show
{
    public static string State(User user) => user.Enabled ? user.LockedUntil > DateTimeOffset.UtcNow ? "locked until " + Output.When(user.LockedUntil) : "enabled" : "disabled";

    public static void User(UserDetail detail) => Output.Fields(
        ("account", detail.User.Account), ("name", detail.User.DisplayName), ("mail", detail.User.Mail), ("dn", detail.User.Dn), ("state", State(detail.User)),
        ("member of", Join(detail.MemberOf)), ("all groups", Join(detail.Groups)), ("roles", Join(detail.Roles)));

    public static void Group(GroupDetail detail)
    {
        Output.Fields(("group", detail.Group.Name), ("dn", detail.Group.Dn), ("description", detail.Group.Description), ("roles", Join(detail.Roles)));
        Output.Table(["kind", "member", "dn"], detail.Members.Select(m => (IReadOnlyList<string?>)[m.Kind, m.Name, m.Dn]), "No members.");
    }

    public static string Settings(PolicySettings s) => Join([.. Parts(s).Where(p => p is not null).Select(p => p!)]);

    public static void Effective(Effective e)
    {
        Console.WriteLine(e.Kind + " " + e.Name + " in " + Paths.Label(e.Ou));
        Output.Table(["setting", "value", "from"],
        [
            Row("minPasswordLength", e.MinPasswordLength, v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            Row("screenLockMinutes", e.ScreenLockMinutes, v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            Row("usbStorage", e.UsbStorage, v => v ? "allow" : "deny"),
            Row("wallpaper", e.Wallpaper, v => v),
            Row("apps", e.Apps, Join),
        ], "");
    }

    public static void Desk(Desk desk)
    {
        Console.WriteLine(desk.Computer + " / " + desk.User);
        Output.Table(["step", "allows", "leaves", "from"], desk.Steps.Select(s => (IReadOnlyList<string?>)[s.Stage, Join(s.Allowed), s.Shown, s.Source]), "");
        Console.WriteLine("usable: " + (desk.Usable.IsEmpty ? "(none)" : Join(desk.Usable)));
    }

    public static void Logon(Logon logon)
    {
        Output.Fields(("logon", logon.Account + " at " + logon.Computer), ("dn", logon.Dn), ("groups", Join(logon.Groups)), ("roles", Join(logon.Roles)),
            ("apps", Join(logon.Apps)), ("screen lock", Minutes(logon.ComputerPolicy.ScreenLockMinutes)), ("usb storage", Usb(logon.ComputerPolicy.UsbStorage)),
            ("wallpaper", logon.UserPolicy.Wallpaper?.Value));
    }

    static string Minutes(Sourced<int>? minutes) => minutes is null ? "(not set)" : minutes.Value + " min";

    static string Usb(Sourced<bool>? usb) => usb is null ? "(not set)" : usb.Value ? "allow" : "deny";

    static IReadOnlyList<string?> Row<T>(string name, Sourced<T>? setting, Func<T, string> show) =>
        setting is null ? [name, "(not set)", ""] : [name, show(setting.Value), Policies.Source(setting)];

    static IEnumerable<string?> Parts(PolicySettings s) =>
    [
        s.MinPasswordLength is { } min ? "minPasswordLength=" + min : null,
        s.ScreenLockMinutes is { } screen ? "screenLockMinutes=" + screen : null,
        s.UsbStorage is { } usb ? "usbStorage=" + usb.ToString().ToLowerInvariant() : null,
        s.Wallpaper is { } wall ? "wallpaper=" + wall : null,
        s.Apps is { } apps ? "apps=" + string.Join(",", apps) : null,
    ];

    static string Join(ImmutableArray<string> items) => items.IsEmpty ? "-" : string.Join(", ", items);
}

internal static class Prompt
{
    public static string Read(string what)
    {
        Console.Error.Write(what + ": ");
        return Secret.ReadLine();
    }

    public static bool? Allow(Usb usb) => usb == Usb.Unset ? null : usb == Usb.Allow;

    public static NewMember Member(string name, bool isGroup) => new(isGroup ? Names.GroupKind : Names.UserKind, name);

    public static ImmutableArray<string>? List(string? items) =>
        items is null ? null : [.. items.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
}

public enum Usb
{
    Unset,
    Allow,
    Deny,
}
