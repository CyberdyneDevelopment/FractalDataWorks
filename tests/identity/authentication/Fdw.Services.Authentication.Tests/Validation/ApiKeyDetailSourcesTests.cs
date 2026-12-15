using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Methods;
using Fdw.Services.Authentication.Authorization;
using Fdw.Services.Authentication.Tests.Steps;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Validation;

/// <summary>
/// What the sources of authorization details a host registers change about the details an API key may carry (FDW-9715).
/// </summary>
public class ApiKeyDetailSourcesTests
{
    private const int DetailSourceFailed = 51335;
    private const string AgentKey = PresentedKeyScenario.AgentKeyFormat + "abc123";

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task NoSourceRegisteredLeavesTheOwnersTenantAsTheOnlyGrant()
    {
        var scenario = new PresentedKeyScenario { Audience = Guid.CreateVersion7() };

        await scenario.Present(AgentKey, CancellationToken.None);

        scenario.Result.ShouldNotBeNull().Succeeded.ShouldBeTrue();
        scenario.Carried("authorization_details").Count.ShouldBe(1);
        scenario.Served().ShouldBe(scenario.Audience);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AKeyStatingADetailASourceGrantsCarriesExactlyIt()
    {
        var scenario = new PresentedKeyScenario { StatesDetails = true };
        scenario.StoredTenants.Add("granted");
        scenario.Sources.Add(Source(scenario.UserId, Tenant(scenario, "granted"), Tenant(scenario, "other")));

        await scenario.Present(AgentKey, CancellationToken.None);

        scenario.Result.ShouldNotBeNull().Succeeded.ShouldBeTrue();
        scenario.Served().ShouldBe(scenario.Tenant("granted"));
        scenario.Carried("authorization_details").Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AKeyStatingNoneCarriesTheTenantAndEverythingTheSourcesGrant()
    {
        var scenario = new PresentedKeyScenario { Audience = Guid.CreateVersion7() };
        scenario.Sources.Add(Source(scenario.UserId, Tenant(scenario, "granted"), Tenant(scenario, "other")));

        await scenario.Present(AgentKey, CancellationToken.None);

        scenario.Result.ShouldNotBeNull().Succeeded.ShouldBeTrue();
        scenario.Carried("authorization_details").Count.ShouldBe(3);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AKeyStatingADetailNoSourceGrantsIsRefused()
    {
        var scenario = new PresentedKeyScenario { StatesDetails = true };
        scenario.StoredTenants.Add("revoked");
        scenario.Sources.Add(Source(scenario.UserId, Tenant(scenario, "granted")));

        await scenario.Present(AgentKey, CancellationToken.None);

        scenario.Result.ShouldNotBeNull().Succeeded.ShouldBeFalse();
        scenario.Status.ShouldBe(401);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task ASourceThatFailsRefusesTheKeyEvenWhenAnotherSourceGrantsItsDetail()
    {
        var scenario = new PresentedKeyScenario { StatesDetails = true };
        scenario.StoredTenants.Add("granted");
        var failing = new Mock<IAuthorizationDetailSource>();
        failing.Setup(s => s.Granted(scenario.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<AuthorizationDetail>>.Failure(new GenericMessage("the source did not answer")));
        scenario.Sources.Add(Source(scenario.UserId, Tenant(scenario, "granted")));
        scenario.Sources.Add(failing.Object);

        await scenario.Present(AgentKey, CancellationToken.None);

        scenario.Result.ShouldNotBeNull().Succeeded.ShouldBeFalse();
        scenario.Status.ShouldBe(401);
        scenario.Logged.Numbers.ShouldContain(DetailSourceFailed);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task SeveralSourcesGrantTogetherAndAKeyMayStateADetailOfEach()
    {
        var scenario = new PresentedKeyScenario { StatesDetails = true };
        scenario.StoredTenants.Add("first");
        scenario.StoredTenants.Add("second");
        scenario.Sources.Add(Source(scenario.UserId, Tenant(scenario, "first")));
        scenario.Sources.Add(Source(scenario.UserId, Tenant(scenario, "second")));

        await scenario.Present(AgentKey, CancellationToken.None);

        scenario.Result.ShouldNotBeNull().Succeeded.ShouldBeTrue();
        scenario.Carried("authorization_details").Count.ShouldBe(2);
    }

    private static AuthorizationDetail Tenant(PresentedKeyScenario scenario, string name) => ServedTenant.Detail(scenario.Tenant(name));

    private static IAuthorizationDetailSource Source(Guid userId, params AuthorizationDetail[] granted)
    {
        var source = new Mock<IAuthorizationDetailSource>();
        source.Setup(s => s.Granted(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<AuthorizationDetail>>.Success(granted.ToList()));
        return source.Object;
    }
}
