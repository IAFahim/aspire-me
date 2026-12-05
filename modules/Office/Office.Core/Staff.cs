using System.Collections.Immutable;
using Platform.Core;

namespace Office.Core;

public static class Staff
{
    public const string Module = "office";
    public const string Approver = "office.approver";
    public const string Admin = "office.admin";
    public const int MaxAccount = 64;
    public const int MaxDisplayName = 100;
    public const int MaxTeam = 64;
    public const int MaxEmail = 254;
    public const int MaxNote = 200;
    public const int MaxTag = 32;
    public const int MaxLeaveDays = 366;

    public static readonly ImmutableArray<ModuleRole> Roles =
    [
        new(Approver, "Approve or decline leave."),
        new(Admin, "Add and change people and assets, assign and return assets."),
    ];
}

public static class LeaveKind
{
    public const string Holiday = "holiday";
    public const string Sick = "sick";
    public const string Other = "other";

    public static readonly ImmutableArray<string> All = [Holiday, Sick, Other];
}

public static class LeaveStatus
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Declined = "declined";

    public static readonly ImmutableArray<string> All = [Pending, Approved, Declined];
}

public static class AssetKind
{
    public const string Laptop = "laptop";
    public const string Phone = "phone";

    public static readonly ImmutableArray<string> All = [Laptop, Phone];
}
