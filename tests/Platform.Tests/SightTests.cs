using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Platform.Core;
using Platform.Mcp;
using Xunit;

namespace Platform.Tests;

public sealed class SightTests
{
    static readonly Caller Carol = new("carol", ["telesales.agent"], false);

    static Tool Tool(string name, string? role = null) =>
        new() { Name = name, Meta = role is null ? null : new JsonObject { [ToolRoles.Key] = role } };

    [Theory]
    [InlineData("office_people", "office")]
    [InlineData("telesales_lead_next", "telesales")]
    [InlineData("pingpong", "pingpong")]
    public void A_tool_belongs_to_the_module_its_name_starts_with(string name, string module) =>
        Assert.Equal(module, ToolRoles.Module(Tool(name)));

    [Fact]
    public void A_tool_of_a_module_outside_your_apps_is_not_shown() =>
        Assert.False(new Sight(Carol, ["telesales", "pingpong"]).Shows(Tool("office_people")));

    [Fact]
    public void A_tool_in_your_apps_still_needs_its_role()
    {
        var sight = new Sight(Carol, ["telesales"]);
        Assert.True(sight.Shows(Tool("telesales_lead_next", "telesales.agent")));
        Assert.False(sight.Shows(Tool("telesales_campaign_add", "telesales.manager")));
    }

    [Fact]
    public void Everything_means_every_module_but_roles_still_count()
    {
        var sight = Sight.Everything(Carol);
        Assert.True(sight.Shows(Tool("office_people")));
        Assert.False(sight.Shows(Tool("office_leave_approve", "office.approver")));
    }
}
