using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Fdw.Services.Authentication.Abstractions.Context;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Binding;
using Fdw.Services.Authentication.Steps;
using Fdw.Services.ExternalIdentityProviders.Binding;
using Fdw.Services.Users;
using Fdw.Services.Users.Abstractions;
using Fdw.Services.Users.Configuration;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Flow;

/// <summary>
/// Covers the FDW-owned classes a step's pre-authentication phase reads under system context:
/// <see cref="UserAccountEligibility"/>, <see cref="UserTenantResolver"/>, and
/// <see cref="ExternalIdentityBinding"/>. The two tests that exercised BakePermissionsStepType
/// directly moved with it to reference-servicetypes (FDW-848); these three classes stayed in FDW
/// because more than one step in more than one package reads them.
/// </summary>
public sealed class PreAuthenticationReadContextTests
{
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public async Task AccountEligibilityReadsAsSystemWithoutBypassingAccountRules(bool active, bool notAMember, bool permitted)
    {
        var tenantId = Guid.NewGuid();
        var principal = new Principal { Id = Guid.NewGuid(), TenantId = tenantId };
        var previous = Mock.Of<IAuthenticationContext>();
        var accessor = new AuthenticationContextAccessor { Current = previous };
        var users = new Mock<IUserConfigurationProvider>();
        users.Setup(p => p.Get(principal.Id, It.IsAny<CancellationToken>())).Returns(async (Guid _, CancellationToken _) =>
        {
            await Task.Yield();
            accessor.Current.ShouldNotBeNull().IsSystemContext.ShouldBeTrue();

            // The account's home tenant is deliberately a different one: a user may act in any tenant
            // they are a member of, so the home tenant is not what eligibility checks (FDW-825).
            return Result<IUserImplementationConfiguration>.Succeeded(new UserImplementationConfiguration
            {
                Id = principal.Id, TenantId = Guid.NewGuid(), IsActive = active,
            });
        });
        var tenants = new Mock<ITenantAccess>();
        tenants.Setup(p => p.ValidateTenantAccess(tenantId, principal.Id.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Succeeded(!notAMember));

        var result = await new UserAccountEligibility(users.Object, accessor).MayBeIssued(principal, tenants.Object, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Permitted.ShouldBe(permitted);
        accessor.Current.ShouldBeSameAs(previous);
    }

    [Fact]
    public async Task TenantLookupRestoresAnonymousContext()
    {
        var userId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var accessor = new AuthenticationContextAccessor();
        var memberships = new Mock<IUserTenantsHeld>();
        memberships.Setup(p => p.Get(userId, It.IsAny<CancellationToken>()))
            .Returns((Guid _, CancellationToken _) =>
            {
                accessor.Current.ShouldNotBeNull().IsSystemContext.ShouldBeTrue();

                // The login lands in the DEFAULT membership, not the first one or the home tenant.
                IReadOnlyList<HeldTenant> rows = [new HeldTenant(Guid.NewGuid(), false, null), new HeldTenant(tenantId, true, null)];
                return Task.FromResult(Result<IReadOnlyList<HeldTenant>>.Succeeded(rows));
            });

        var result = await new UserTenantResolver(memberships.Object, accessor).TenantFor(userId, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe(tenantId);
        accessor.Current.ShouldBeNull();
    }

    [Fact]
    public async Task ASignInLandsInTheDepartmentThePersonMarkedAsDefaultInTheirDefaultTenant()
    {
        var userId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var finance = Guid.NewGuid();
        var memberships = new Mock<IUserTenantsHeld>();
        IReadOnlyList<HeldTenant> rows = [new HeldTenant(Guid.NewGuid(), false, Guid.NewGuid()), new HeldTenant(tenantId, true, finance)];
        memberships.Setup(p => p.Get(userId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IReadOnlyList<HeldTenant>>.Succeeded(rows));

        var landing = await new UserTenantResolver(memberships.Object, new AuthenticationContextAccessor()).LandingFor(userId, TestContext.Current.CancellationToken);

        landing.HasSucceeded(out var landingValue).ShouldBeTrue();
        landingValue.ShouldBe(new Landing(tenantId, finance));
    }

    [Fact]
    public async Task ASignInWithNoDepartmentMarkedLandsInTheTenantWithNone()
    {
        var userId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var memberships = new Mock<IUserTenantsHeld>();
        IReadOnlyList<HeldTenant> rows = [new HeldTenant(tenantId, true, null)];
        memberships.Setup(p => p.Get(userId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IReadOnlyList<HeldTenant>>.Succeeded(rows));

        var landing = await new UserTenantResolver(memberships.Object, new AuthenticationContextAccessor()).LandingFor(userId, TestContext.Current.CancellationToken);

        landing.ShouldHaveSucceeded().ShouldBe(new Landing(tenantId, null));
    }

    [Theory]
    [InlineData("trusted-issuer", "known-subject", true)]
    [InlineData("other-issuer", "known-subject", false)]
    [InlineData("trusted-issuer", "other-subject", false)]
    public async Task ExternalBindingRequiresExactIssuerAndSubjectUnderSystemContext(string issuer, string subject, bool bound)
    {
        var userId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var accessor = new AuthenticationContextAccessor();
        var identities = new Mock<IExternalIdentityConfigurationProvider>();
        identities.Setup(p => p.Get(It.IsAny<CancellationToken>())).Returns(() =>
        {
            accessor.Current.ShouldNotBeNull().IsSystemContext.ShouldBeTrue();
            return Task.FromResult(Result<IReadOnlyList<IExternalIdentityImplementationConfiguration>>.Succeeded([new ExternalIdentityConfiguration { UserId = userId, Issuer = "trusted-issuer", ExternalSubject = "known-subject", IsActive = true }]));
        });
        // The binding stamps a resolved row's first use, and that write runs under the same system
        // context the read does.
        identities.Setup(p => p.Update(
                It.IsAny<IExternalIdentityImplementationConfiguration>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                accessor.Current.ShouldNotBeNull().IsSystemContext.ShouldBeTrue();
                return Task.FromResult(Result.Succeeded());
            });

        var tenants = new Mock<ITenantResolver>();
        tenants.Setup(p => p.LandingFor(userId, It.IsAny<CancellationToken>())).Returns(() =>
        {
            accessor.Current.ShouldNotBeNull().IsSystemContext.ShouldBeTrue();
            return Task.FromResult(Result<Landing>.Succeeded(new Landing(tenantId, null)));
        });

        var result = await new ExternalIdentityBinding(identities.Object, tenants.Object, accessor)
            .Resolve(issuer, subject, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        (resultValue is not null).ShouldBe(bound);
        accessor.Current.ShouldBeNull();
        tenants.Verify(p => p.LandingFor(userId, It.IsAny<CancellationToken>()), bound ? Times.Once() : Times.Never());
        identities.Verify(
            p => p.Update(It.IsAny<IExternalIdentityImplementationConfiguration>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            bound ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task TenantLookupRestoresCallerAfterCancellation()
    {
        var previous = Mock.Of<IAuthenticationContext>();
        var accessor = new AuthenticationContextAccessor { Current = previous };
        var memberships = new Mock<IUserTenantsHeld>();
        memberships.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(async (Guid _, CancellationToken _) =>
            {
                await Task.Yield();
                accessor.Current.ShouldNotBeNull().IsSystemContext.ShouldBeTrue();
                throw new OperationCanceledException();
            });

        await Should.ThrowAsync<OperationCanceledException>(() => new UserTenantResolver(memberships.Object, accessor)
            .TenantFor(Guid.NewGuid(), TestContext.Current.CancellationToken));

        accessor.Current.ShouldBeSameAs(previous);
    }
}
