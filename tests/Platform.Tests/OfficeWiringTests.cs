using Directory.Core;
using Platform.Host.Wiring;

namespace Platform.Tests;

public sealed class OfficeWiringTests
{
    static User Make(string account, string ou, bool enabled = true, string? mail = "x@example.org") =>
        new(Guid.CreateVersion7(), account, account.ToUpperInvariant(), mail, ou, "CN=" + account, enabled, null, DateTimeOffset.UnixEpoch);

    [Theory]
    [InlineData("corp", "corp")]
    [InlineData("corp/sales", "sales")]
    [InlineData("corp/sales/eu", "eu")]
    public void A_team_is_the_nearest_organisational_unit(string ou, string team) => Assert.Equal(team, Translate.Team(ou));

    [Fact]
    public void A_disabled_account_is_nobody_to_the_office() => Assert.Null(Translate.Person(Make("erin", "corp", enabled: false)));

    [Fact]
    public void An_account_without_mail_is_nobody_to_the_office() => Assert.Null(Translate.Person(Make("dave", "corp", mail: null)));

    [Fact]
    public void A_directory_user_keeps_account_name_id_and_mail()
    {
        var user = Make("carol", "corp/sales");
        var person = Translate.Person(user)!;
        Assert.Equal((user.Id, "carol", "CAROL", "sales", "x@example.org"), (person.Id, person.Account, person.DisplayName, person.Team, person.Email));
    }

    [Fact]
    public void A_team_filter_keeps_only_that_team_and_drops_disabled_accounts()
    {
        var people = Translate.People([Make("a", "corp/sales"), Make("b", "corp/ops"), Make("c", "corp/sales", enabled: false)], "sales");
        Assert.Equal(["a"], people.Select(p => p.Account));
    }
}
