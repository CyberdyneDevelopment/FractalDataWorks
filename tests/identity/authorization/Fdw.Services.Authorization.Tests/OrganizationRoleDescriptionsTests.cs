using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authorization.Tests;

/// <summary>
/// A organization role's description lives in the descriptions table and not in a column (FDW-6208): the provider describes the organization role in the unit of its save and removes it with
/// the organization role; the domain provider's base reads the text with the role's row (FDW-8147). The writer and the query parts are strict stand-ins;
/// <c>DescriptionServiceTests</c> covers what they do.
/// </summary>
[Trait("Category", "Descriptions")]
public sealed class OrganizationRoleDescriptionsTests
{
    private static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-0000000000e1");
    private static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-0000000000e2");

    private readonly Mock<IDescriptionWriter> _writer = new(MockBehavior.Strict);
    private readonly Mock<IDescriptionQueries> _queries = new(MockBehavior.Strict);

    private OrganizationRoleConfigurationProvider Provider()
        => new(
            NullLogger<OrganizationRoleConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object, "PlatformConfiguration", "tenant", "OrganizationRole",
            _writer.Object, _queries.Object);

    [Fact]
    [Trait("Priority", "P0")]
    public void TheProviderDeclaresTheWriteObserverTheOwnTextAndTheRemovalSoEveryPathOfTheBaseCallsThem()
    {
        var provider = Provider();

        provider.ShouldBeAssignableTo<IConfigurationWriteObserver<IOrganizationRoleImplementationConfiguration>>();
        provider.ShouldBeAssignableTo<IConfigurationOwnText<IOrganizationRoleImplementationConfiguration>>();
        provider.ShouldNotBeAssignableTo<IConfigurationReadObserver<IOrganizationRoleImplementationConfiguration>>();
        provider.ShouldBeAssignableTo<IReferencedConfigurationProvider<IOrganizationRoleImplementationConfiguration>>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TheProviderReadsItsOwnTextWithItsRowAndItsListSearchesTheNameAndThatText()
    {
        var provider = Provider();
        var record = new OrganizationRoleImplementationConfiguration { Id = Guid.NewGuid(), Name = "described" };

        provider.SetOwnText(record, "The text the row read");

        record.Description.ShouldBe("The text the row read");
        provider.DescriptionType.ShouldBe("OrganizationRole");
        provider.SearchedFields.ShouldBe(["Name"]);
        provider.ContainedDescriptionTypes.ShouldBeEmpty();
        provider.Descriptions.ShouldBeSameAs(_queries.Object);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TheRecordsMapperHasNoDescriptionSoNoReadSelectsTheColumnAndNoSaveWritesIt()
    {
        new OrganizationRoleImplementationConfigurationPocoMapper().GetPropertyNames().ShouldNotContain("Description");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("What the organization role is for.")]
    [InlineData(null)]
    [InlineData("")]
    public async Task ASavedOrganizationRoleIsDescribedUnderItsTypeWithTheTextItCarriesOrNone(string? text)
    {
        _writer
            .Setup(w => w.Describe("OrganizationRole", "Text", First, "first", text, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());

        var written = await Provider().Written(new OrganizationRoleImplementationConfiguration { Id = First, Name = "first", Description = text }, null!, TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue();
        _writer.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedDescriptionFailsTheSaveSoItsUnitRollsBack()
    {
        _writer
            .Setup(w => w.Describe("OrganizationRole", "Text", First, "first", "Text", It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(new Fdw.Messages.GenericMessage("language not stated")));

        var written = await Provider().Written(new OrganizationRoleImplementationConfiguration { Id = First, Name = "first", Description = "Text" }, null!, TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
        written.CurrentMessage.ShouldNotBeNull().ShouldContain("language not stated");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task EachWritePassesTheCallersToken()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        _writer.Setup(w => w.Describe("OrganizationRole", "Text", First, "first", "Text", It.IsAny<ConfigurationWriteScope>(), cancelled.Token)).ReturnsAsync(GenericResult.Success());
        _writer.Setup(w => w.DeleteAbout("OrganizationRole", First, It.IsAny<ConfigurationWriteScope>(), cancelled.Token)).ReturnsAsync(GenericResult.Success());

        await Provider().Written(new OrganizationRoleImplementationConfiguration { Id = First, Name = "first", Description = "Text" }, null!, cancelled.Token);
        await Provider().RemoveReferences(First, null!, cancelled.Token);

        _writer.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task DeletingOrganizationRoleRemovesItsDescriptionsInEveryLanguage()
    {
        _writer.Setup(w => w.DeleteAbout("OrganizationRole", First, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

        (await Provider().RemoveReferences(First, null!, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _writer.VerifyAll();
    }
}
