using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Web.Localization;

namespace OmniPort.Tests;

public sealed class NavigationTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/transform")]
    [InlineData("/transform/samples")]
    [InlineData("/transform/quick")]
    [InlineData("/templates/{TemplateId:int}/versions")]
    [InlineData("/templates")]
    [InlineData("/join-templates")]
    [InlineData("/automations")]
    [InlineData("/history")]
    public void Workspace_route_requires_sign_in(string route)
    {
        var page = Assert.Single(typeof(AppLocalizer).Assembly.GetTypes(),
            type => type.GetCustomAttributes(typeof(RouteAttribute), false)
                .Cast<RouteAttribute>().Any(attribute => attribute.Template == route));
        Assert.NotEmpty(page.GetCustomAttributes(typeof(AuthorizeAttribute), true));
        Assert.Empty(page.GetCustomAttributes(typeof(AllowAnonymousAttribute), true));
    }
}
