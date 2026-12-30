using System;
using Fdw.Messages;
using Fdw.Services.Apps.Endpoints.Logging;
using Fdw.Services.Apps.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Apps.Tests;

/// <summary>FDW-11165: a refusal about an app tells the caller the reason.</summary>
public class AppRefusalClientMessageTests
{
    private const string App = "Ledger";

    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Organization = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly NullLogger<AppRefusalClientMessageTests> Log = NullLogger<AppRefusalClientMessageTests>.Instance;

    [Fact]
    public void A_tenant_without_the_app_is_told_what_to_do_first()
    {
        var thing = Text(AppAccessLog<AppRefusalClientMessageTests>.TenantLacksAppForThing(Log, App, Tenant));
        thing.ShouldContain("does not have the app");
        thing.ShouldContain("first");

        var organization = Text(AppAccessLog<AppRefusalClientMessageTests>.TenantLacksApp(Log, App, Organization, Tenant));
        organization.ShouldContain("does not have the app");
        organization.ShouldContain("first");
    }

    [Fact]
    public void Each_access_refusal_tells_its_reason_without_an_id()
    {
        Text(AppAccessLog<AppRefusalClientMessageTests>.AppNotFound(Log, App)).ShouldContain(App);
        Text(AppAccessLog<AppRefusalClientMessageTests>.CallerRequired(Log)).ShouldContain("Sign in to a tenant");
        Text(AppAccessLog<AppRefusalClientMessageTests>.TenantRequired(Log)).ShouldContain("Sign in to a tenant");
    }

    [Fact]
    public void Each_refused_write_tells_its_reason()
    {
        Text(AppLog<AppRefusalClientMessageTests>.SlugTaken(Log, App, "ledger", "Books")).ShouldContain("Books");
        Text(AppLog<AppRefusalClientMessageTests>.NameOrSlugFindsAnother(Log, App, "ledger", "Books")).ShouldContain("Books");
    }

    [Fact]
    public void Each_endpoint_refusal_tells_its_reason()
    {
        Text(AppEndpointLog<AppRefusalClientMessageTests>.AppTypeUnknown(Log, App, "Other")).ShouldContain("GET /app-types");
        Text(AppEndpointLog<AppRefusalClientMessageTests>.EnabledRequired(Log, App)).ShouldContain("'enabled'");
        Text(AppEndpointLog<AppRefusalClientMessageTests>.MemberEnabledRequired(Log, "connection", "Sales", App)).ShouldContain("'enabled'");
        Text(AppEndpointLog<AppRefusalClientMessageTests>.MemberNotFound(Log, "connection", "Sales")).ShouldContain("Sales");
        Text(AppEndpointLog<AppRefusalClientMessageTests>.AppNotFound(Log, App)).ShouldContain(App);

        var audit = Text(AppEndpointLog<AppRefusalClientMessageTests>.SwitchNotAudited(Log, App, Tenant.ToString(), "the audit store"));
        audit.ShouldContain("audit");
        audit.ShouldNotContain("the audit store");
    }

    private static string Text(IGenericMessage message)
    {
        var text = message.ShouldBeAssignableTo<IClientMessage>()!.ClientText;
        text.ShouldNotBeNullOrWhiteSpace();
        text.ShouldNotContain(Tenant.ToString());
        text.ShouldNotContain(Organization.ToString());
        return text!;
    }
}
