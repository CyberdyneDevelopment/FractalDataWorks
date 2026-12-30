using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Results;

namespace Fdw.Services.Tests.Configuration;

/// <summary>The cited read states a member's tenant by asking the one provider that holds its container (FDW-8979).</summary>
public sealed class CitedConfigurationsTenantOfTests
{
    private static readonly Guid Tenant = new("11111111-0000-0000-0000-000000000003");

    private static Mock<IDomainConfigurationProvider> Provider(string container)
    {
        var provider = new Mock<IDomainConfigurationProvider>();
        provider.SetupGet(p => p.Container).Returns(container);
        return provider;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheTenantIsReadFromTheProviderOfTheContainer()
    {
        var id = Guid.CreateVersion7();
        var widgets = Provider("probe.Widget");
        widgets.Setup(p => p.TenantOf(id, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Tenant));
        var others = Provider("probe.Other");

        var result = await new CitedConfigurations([widgets.Object, others.Object]).TenantOf(Citation.Of("probe.Widget"), id, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        result.ShouldHaveSucceeded().ShouldBe(Tenant);
        others.Verify(p => p.TenantOf(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public async Task ATenantOfAContainerNoProviderHoldsIsRefusedNotGuessed()
    {
        var result = await new CitedConfigurations([Provider("probe.Other").Object]).TenantOf(Citation.Of("probe.Widget"), Guid.CreateVersion7(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldBeSameAs(ServicesResultCodes.ByName("CitedContainerNotRegistered"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public async Task ATenantOfACitationThatNamesNoContainerIsUnavailableNotGuessed()
    {
        var result = await new CitedConfigurations([]).TenantOf(Citation.Uncited("the database enforces it"), Guid.CreateVersion7(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldBeSameAs(ServicesResultCodes.ByName("CitedMemberTenantUnavailable"));
    }
}
